"""
Packages GMod Lua addons for the gmod_compat s&box addon: translates every .lua file of a
Workshop addon to C# script and writes it, with a manifest, where the game's loader reads it.

    python gmod_addons.py list                  Workshop addons that contain Lua
    python gmod_addons.py add 123456 [...]      translate and enable these Workshop ids
    python gmod_addons.py remove 123456 [...]   delete them again
    python gmod_addons.py status                what is installed

Output goes to <s&box>/data/facepunch/sandbox/gmodcompat/ (Sandbox's own data folder):
    addons.json                     the manifest the in-game Loader reads
    addons/<id>/<lua path>.csx      one file per Lua file (.server.csx for server-only code)
Nothing is written to the Workshop or Garry's Mod folders.
"""

import argparse
import hashlib
import json
import os
import re
import shutil
import sys
import time

from gmod_common import (addon_info, find_paths, iter_gma_files, new_file, sandbox_data_dir)
from gmod_mdl import events_text, has_all_sequences, sequence_acts, sequence_sounds
from gmodcompat_translator import __version__ as TRANSLATOR_VERSION
from gmodcompat_translator.lexer import LuaSyntaxError
from gmodcompat_translator.translate import translate_source

MANIFEST_VERSION = 1
MAX_LUA_FILE = 8 << 20          # generated data dumps bigger than this are skipped
SUBFOLDER = "gmodcompat"

# Lua features the runtime can't provide (yet): shown as a warning, the addon is still translated.
UNSUPPORTED = [
    (re.compile(rb"\bcoroutine\s*\."), "coroutines"),
    (re.compile(rb"\b(loadstring|CompileString|RunString|CompileFile)\s*\("), "runtime code loading"),
    (re.compile(rb"\b(setfenv|getfenv)\s*\("), "setfenv/getfenv"),
    (re.compile(rb"\brequire\s*\(\s*[\"'](?!gmsv|gmcl)"), "require()"),
    (re.compile(rb"\brequire\s*\(\s*[\"'](gmsv|gmcl)_"), "binary modules"),
    (re.compile(rb"\bffi\s*\."), "ffi"),
    (re.compile(rb"\bsql\s*\."), "sql"),
    (re.compile(rb"\bhttp\s*\.\s*Fetch|\bHTTP\s*\("), "http"),
]


# ---------------------------------------------------------------------------
# What a Lua file is for
# ---------------------------------------------------------------------------

def classify(path):
    """path is the addon path, lower case, e.g. 'lua/weapons/foo/init.lua'.
    Returns (realm, run, order, kind):
      realm  'shared' | 'server' | 'client'
      run    True if GMod itself would run this file when the game starts
      order  rough GMod load order (autorun, then weapons, entities, tools)
      kind   'autorun' | 'weapon' | 'entity' | 'effect' | 'stool' | 'library'"""
    parts = path.split("/")                       # ['lua', 'weapons', 'foo', 'init.lua']
    name = parts[-1]
    realm = "shared"
    if name.startswith("sv_") or name == "init.lua":
        realm = "server"
    elif name.startswith("cl_"):
        realm = "client"

    if len(parts) >= 3 and parts[1] == "autorun":
        # GMod runs autorun/, autorun/server/ and autorun/client/ and no other folder (its server.dll names only
        # these): files in autorun/shared/ and the like run only when something includes them.
        if len(parts) == 4 and parts[2] == "server":
            return "server", True, 10, "autorun"
        if len(parts) == 4 and parts[2] == "client":
            return "client", True, 10, "autorun"
        if len(parts) >= 4:
            return realm, False, 90, "library"
        return realm if name[:3] in ("sv_", "cl_") else "shared", True, 5, "autorun"

    if len(parts) >= 3 and parts[1] in ("weapons", "entities", "effects"):
        kind = {"weapons": "weapon", "entities": "entity", "effects": "effect"}[parts[1]]
        order = {"weapon": 20, "entity": 30, "effect": 40}[kind]
        if len(parts) == 3:                        # lua/weapons/foo.lua: one shared file
            return "shared", True, order, kind
        if parts[1] == "effects" and len(parts) == 4:   # effects only exist on the client
            return "client", True, order, kind
        if len(parts) >= 5 and parts[1] == "weapons" and parts[2] == "gmod_tool" and parts[3] == "stools":
            return "shared", True, 50, "stool"
        if len(parts) == 4:                        # lua/weapons/foo/<file>.lua
            if name == "init.lua":
                return "server", True, order, kind
            if name == "cl_init.lua":
                return "client", True, order, kind
            if name == "shared.lua":
                return "shared", False, order, kind  # included by init.lua / cl_init.lua
        return realm, False, order, kind
    return realm, False, 90, "library"


def is_view_model(name):
    """First-person weapon models (v_*.mdl, c_*.mdl) whose sound events we extract."""
    if not (name.startswith("models/") and name.endswith(".mdl")):
        return False
    base = name.rsplit("/", 1)[-1]
    return base.startswith(("v_", "c_"))


VIEW_MODEL = re.compile(rb'\bViewModel\s*=\s*["\']([^"\'\r\n]+\.mdl)["\']', re.I)


def view_models_named(data):
    """The view models a weapon's Lua names: not every pack calls them v_ or c_."""
    return {m.decode("latin-1").replace("\\\\", "/").replace("\\", "/").lower() for m in VIEW_MODEL.findall(data)}


def addon_has_lua(info):
    return any(e.name.startswith("lua/") and e.name.endswith(".lua") for e in info.entries)


def safe_rel(path):
    """GMA paths are lower case with forward slashes; None for anything that could leave the addon's folder
    or isn't a plain file name. Punctuation is fine: "!first.lua" and "m9k_pistols+.lua" are common."""
    if ".." in path.split("/") or path.startswith("/") or re.search(r"[^a-z0-9_./ \-!+()\[\]'&,@#=~]", path):
        return None
    return path


def csx_name(rel):
    """The translated file's name without its extension: punctuation becomes its hex code, so the game's file
    system never sees it. Only this name changes; Lua still knows the file by its own."""
    return re.sub(r"[^a-z0-9_./ \-]", lambda m: f"_x{ord(m.group()):02x}", rel[:-4])


# ---------------------------------------------------------------------------
# Finding addons
# ---------------------------------------------------------------------------

def workshop_files(workshop_dirs):
    """Yields (workshop id, path of its .gma / legacy .bin), each id once: the newest download in any of
    the folders; if two are equally new, the earlier folder's. Two Steam libraries can hold the same addon after
    GMod was moved."""
    found = {}                                         # id -> (modified, path)
    for wdir in workshop_dirs:
        try:
            items = sorted(os.listdir(wdir))
        except OSError:
            continue
        for item in items:
            folder = os.path.join(wdir, item)
            if not (item.isdigit() and os.path.isdir(folder)):
                continue
            try:
                cands = [os.path.join(folder, f) for f in os.listdir(folder) if f.endswith((".gma", ".bin"))]
                times = [(os.path.getmtime(c), c) for c in cands]
            except OSError:
                continue                               # unreadable, or Steam is replacing it right now
            if times:
                newest = max(times, key=lambda t: t[0])
                if item not in found or newest[0] > found[item][0]:
                    found[item] = newest
    for item, (_, path) in found.items():
        yield item, path


def scan_workshop(workshop_dirs, progress=None):
    """Workshop addons that contain Lua: [{'id', 'title', 'path', 'lua', 'size'}]."""
    out = []
    for n, (wid, path) in enumerate(workshop_files(workshop_dirs)):
        if progress:
            progress(n, wid)
        try:
            info = addon_info(path)
        except Exception:
            continue                                   # dupes, saves, damaged downloads
        lua = [e for e in info.entries if e.name.startswith("lua/") and e.name.endswith(".lua")]
        if lua:
            out.append({"id": wid, "title": info.title or wid, "path": path, "lua": len(lua),
                        "size": sum(e.size for e in lua)})
    return out


# ---------------------------------------------------------------------------
# Manifest
# ---------------------------------------------------------------------------

def root_dir(data_dir=None):
    return os.path.join(data_dir or sandbox_data_dir(), SUBFOLDER)


def load_manifest(data_dir=None):
    path = os.path.join(root_dir(data_dir), "addons.json")
    try:
        with open(path, encoding="utf-8") as f:
            m = json.load(f)
        if m.get("version") == MANIFEST_VERSION:
            return m
    except (OSError, ValueError):
        pass
    return {"version": MANIFEST_VERSION, "translator": TRANSLATOR_VERSION, "addons": []}


def save_manifest(manifest, data_dir=None):
    root = root_dir(data_dir)
    os.makedirs(root, exist_ok=True)
    manifest["translator"] = TRANSLATOR_VERSION
    manifest["addons"].sort(key=lambda a: int(a["id"]) if a["id"].isdigit() else 0)
    path = os.path.join(root, "addons.json")
    with new_file(path) as tmp, open(tmp, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=1)
    with new_file(os.path.join(root, "index.txt")) as tmp, open(tmp, "w", encoding="utf-8", newline="\n") as f:
        f.write(make_index(manifest))


def make_index(manifest):
    """What the in-game Loader reads: tab-separated lines, no JSON needed in the game's scripts.
        A <id> <enabled 0/1> <title>
        F <id> <csx path> <chunk> <realm> <run 0/1> <order> <kind> <lua path>"""
    def clean(s):
        return re.sub(r"[\t\r\n]+", " ", s)
    lines = ["GMC1"]
    for a in manifest["addons"]:
        lines.append(f"A\t{a['id']}\t{int(a['enabled'])}\t{clean(a['title'])}")
        for f in a["files"]:
            lines.append(f"F\t{a['id']}\t{f['csx']}\t{f['chunk']}\t{f['realm']}\t{int(f['run'])}\t{f['order']}\t{f['kind']}\t{f['lua']}")
    return "\n".join(lines) + "\n"


# ---------------------------------------------------------------------------
# Translating one addon
# ---------------------------------------------------------------------------

SPAWN_ICON = re.compile(r"materials/(?:vgui/)?entities/([^/]+)\.vmt")
BASE_TEXTURE = re.compile(rb'^\s*"?\$basetexture"?\s+(?:"([^"\r\n]+)"|([^\s"]+))', re.I | re.M)


def spawn_icon(name, data):
    """(class, texture path) for a spawn-menu icon material, or None. GMod shows vgui/entities/<class>.vmt,
    whose texture often has another name (M9K, CS:GO knives); the s&box mount only offers the textures."""
    m = SPAWN_ICON.fullmatch(name.lower())
    t = BASE_TEXTURE.search(data) if m else None
    if not t:
        return None
    tex = (t.group(1) or t.group(2)).decode("latin-1").strip().replace("\\", "/").strip("/").lower()
    tex = tex.removeprefix("materials/").removesuffix(".vtf")
    if not tex or re.search(r"[\t\r\n]", tex):
        return None
    return m.group(1), f"materials/{tex}.vtf"


def icons_text(icons):
    """The icons.txt the game reads: '<class> TAB <texture path>' per line."""
    return "".join(f"{cls}\t{tex}\n" for cls, tex in sorted(icons.items()))


HUD_MATERIAL = re.compile(r"materials/(?!models/)(.+)\.vmt")


def hud_material(name, data):
    """(material, texture path, flags) for a material Lua may draw on the HUD (scopes, crosshairs), or None. The
    mount only offers the textures. Flags: v = takes the draw colour ($vertexcolor), a = additive."""
    m = HUD_MATERIAL.fullmatch(name.lower())
    t = BASE_TEXTURE.search(data) if m else None
    if not t:
        return None
    tex = (t.group(1) or t.group(2)).decode("latin-1").strip().replace("\\", "/").strip("/").lower()
    tex = tex.removeprefix("materials/").removesuffix(".vtf")
    if not tex or re.search(r"[\t\r\n]", tex + m.group(1)):
        return None
    flags = "".join(flag for flag, key in (("v", b"vertexcolor"), ("a", b"additive"))
                    if re.search(rb'^\s*"?\$' + key + rb'"?\s+"?1', data, re.I | re.M))
    return m.group(1), f"materials/{tex}.vtf", flags


GLASS_MATERIAL = re.compile(r"materials/(models/.+)\.vmt")


def glass_material(name, data):
    """(material, texture path, "g") for a model's see-through material that the mount draws solid, or None: one that
    is $translucent and also uses its texture's alpha for its reflections. The game clears those that are nearly
    invisible in GMod (the glass of a sight)."""
    m = GLASS_MATERIAL.fullmatch(name.lower())
    data = re.sub(rb"//[^\r\n]*", b"", data) if m else b""
    t = BASE_TEXTURE.search(data)
    if not t or not all(re.search(rb'^\s*"?\$' + key + rb'"?\s+"?1', data, re.I | re.M)
                        for key in (b"translucent", b"base(?:map)?alphaenvmapmask")):
        return None
    tex = (t.group(1) or t.group(2)).decode("latin-1").strip().replace("\\", "/").strip("/").lower()
    tex = tex.removeprefix("materials/").removesuffix(".vtf")
    if not tex or re.search(r"[\t\r\n]", tex + m.group(1)):
        return None
    return m.group(1), f"materials/{tex}.vtf", "g"


def materials_text(materials):
    """The materials.txt the game reads: '<material> TAB <texture path> TAB <flags>' per line."""
    return "".join(f"{name}\t{tex}\t{flags}\n" for name, (tex, flags) in sorted(materials.items()))


def run_shared(files):
    """GMod runs a weapon/entity folder's init.lua on the server and cl_init.lua on the client. A realm whose own
    file is missing runs shared.lua instead, so a folder with only shared.lua (M9K, most packs) runs it in both.
    Only the realm to run it in changes: include( "shared.lua" ) finds the file from either realm as before."""
    here = {f["lua"] for f in files}
    for f in files:
        folder, _, name = f["lua"].rpartition("/")
        if name != "shared.lua" or f["kind"] not in ("weapon", "entity") or folder.count("/") != 2:
            continue
        server, client = f"{folder}/init.lua" not in here, f"{folder}/cl_init.lua" not in here
        if server or client:
            f["run"] = True
            f["realm"] = "shared" if server and client else "server" if server else "client"


def put_in_place(new_dir, out_dir):
    """Replaces out_dir by new_dir. If that fails (a file in it is open, say), out_dir is as it was before."""
    old_dir = out_dir + ".old"
    if os.path.isdir(old_dir):                         # left by a run that was stopped half way
        if os.path.isdir(out_dir):
            shutil.rmtree(old_dir, ignore_errors=True)
        else:
            os.replace(old_dir, out_dir)
    replacing = os.path.isdir(out_dir)
    if replacing:
        os.replace(out_dir, old_dir)
    try:
        os.replace(new_dir, out_dir)
    except BaseException:
        if replacing:
            os.replace(old_dir, out_dir)
        raise
    shutil.rmtree(old_dir, ignore_errors=True)


def package_addon(wid, path, data_dir=None, log=print, cancel=None):
    """Translates the Lua of one Workshop addon into <data>/gmodcompat/addons/<wid>/ and returns its
    manifest entry. Files that don't translate are listed in 'errors'; the rest still work."""
    root = root_dir(data_dir)
    out_dir = os.path.join(root, "addons", wid)
    info = addon_info(path)
    stamp = os.stat(path)

    files, errors, warnings = [], [], set()
    icons = {}                                        # weapon/entity class -> spawn icon texture
    materials = {}                                    # material -> (texture, flags), for surface.SetTexture/SetMaterial
    vm_sounds = {}                                    # view model path -> sequences with sound events
    vm_acts = {}                                      # view model path -> (sequence, activity, duration)
    vm_complete = set()                               # view models whose vm_acts are all the sequences they have
    tmp_dir = out_dir + ".new"
    shutil.rmtree(tmp_dir, ignore_errors=True)
    os.makedirs(tmp_dir)
    try:
        named = set()
        for _, data in iter_gma_files(path, lambda n: n.startswith("lua/") and n.endswith(".lua"), MAX_LUA_FILE):
            named |= view_models_named(data)
        for name, data in iter_gma_files(path, lambda n: (n.startswith("lua/") and n.endswith(".lua")) or is_view_model(n)
                                         or n.lower() in named
                                         or n.lower().endswith(".vmt"),
                                         MAX_LUA_FILE):
            if cancel is not None and cancel.is_set():
                raise InterruptedError()
            if name.lower().endswith(".vmt"):
                icon = spawn_icon(name, data)
                if icon:
                    icons[icon[0]] = icon[1]
                hud = hud_material(name, data) or glass_material(name, data)
                if hud:
                    materials[hud[0]] = hud[1:]
                continue
            if not name.endswith(".lua"):
                # View models: their reload/draw/fire sounds are animation events the game plays itself.
                vm_sounds[name.lower()] = sequence_sounds(data)
                vm_acts[name.lower()] = sequence_acts(data, every=True)
                if has_all_sequences(data):
                    vm_complete.add(name.lower())
                continue
            rel = safe_rel(name)
            if rel is None:
                errors.append({"file": name, "error": "unusual file name, skipped"})
                continue
            for rx, what in UNSUPPORTED:
                if rx.search(data):
                    warnings.add(what)
            chunk = f"{wid}/{rel}"
            try:
                source = translate_source(data.decode("latin-1"), chunk)
            except LuaSyntaxError as e:
                errors.append({"file": rel, "error": str(e)})
                continue
            except Exception as e:                    # a translator bug: report, keep going
                errors.append({"file": rel, "error": f"translator: {type(e).__name__}: {e}"})
                continue
            # The game replaces some of an addon's functions by C# versions, only for the exact file those were made from.
            source = f"// Lua sha1 {hashlib.sha1(data).hexdigest()}\n{source}"
            realm, run, order, kind = classify(rel)
            ext = ".server.csx" if realm == "server" else ".csx"
            csx = f"{csx_name(rel)}{ext}"
            dest = os.path.join(tmp_dir, *csx.split("/"))
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            with open(dest, "w", encoding="utf-8", newline="\n") as f:
                f.write(source)
            files.append({"lua": rel, "csx": csx, "chunk": chunk, "realm": realm, "run": run,
                          "order": order, "kind": kind, "bytes": len(source)})
        if icons:
            with open(os.path.join(tmp_dir, "icons.txt"), "w", encoding="utf-8", newline="\n") as f:
                f.write(icons_text(icons))
        if materials:
            with open(os.path.join(tmp_dir, "materials.txt"), "w", encoding="utf-8", newline="\n") as f:
                f.write(materials_text(materials))
        events = events_text(vm_sounds, vm_acts, vm_complete)
        if events:
            with open(os.path.join(tmp_dir, "vm_events.txt"), "w", encoding="utf-8", newline="\n") as f:
                f.write(events)
        put_in_place(tmp_dir, out_dir)
    except BaseException:
        shutil.rmtree(tmp_dir, ignore_errors=True)
        raise

    run_shared(files)
    files.sort(key=lambda f: (f["order"], f["lua"]))
    log(f"{wid}: {len(files)} file(s) translated, {len(errors)} failed")
    return {"id": wid, "title": info.title or wid, "enabled": True, "source": path,
            "source_size": stamp.st_size, "source_mtime": int(stamp.st_mtime),
            "translator": TRANSLATOR_VERSION, "files": files, "errors": errors,
            "warnings": sorted(warnings), "packaged": int(time.time())}


def is_current(entry, path):
    """True if entry was made from this exact file by this translator version."""
    try:
        st = os.stat(path)
    except OSError:
        return False
    return (entry.get("translator") == TRANSLATOR_VERSION and entry.get("source_size") == st.st_size
            and entry.get("source_mtime") == int(st.st_mtime))


def _stamp(path):
    st = os.stat(path)
    return [st.st_size, int(st.st_mtime)]


def _is_our_link(entry, link):
    """True if link is still the file we once linked there. When Steam replaces a download, our link keeps the old
    file; its size and time then show that it is ours, and not one GMod put there since."""
    if entry.get("mount_link") != link:
        return False
    ours = entry.get("mount_stamp") or [entry.get("source_size"), entry.get("source_mtime")]
    return _stamp(link) == ours


def stale_link(entry):
    """True if our link in GMod's cache still holds the addon's previous version."""
    link, src = entry.get("mount_link"), entry.get("source") or ""
    try:
        return bool(link) and not os.path.samefile(link, src) and _is_our_link(entry, link)
    except OSError:
        return False


def mount_link(entry, gmod_dir, log=print):
    """The s&box GMod mount reads addon content (models, materials, sounds) only from GMod's own
    garrysmod/cache/workshop/*.gma, where GMod unpacks old-style (legacy .bin) Workshop items. A newer
    item is a plain .gma under steamapps/workshop/content/4000/<id>/, which the mount never sees, so we
    hard-link it there as <id>.gma (no copy). The link is recorded in the entry and removed with it. A link of
    ours to the version before an update is replaced."""
    src = entry.get("source") or ""
    if not gmod_dir or not src.lower().endswith(".gma") or not entry["id"].isdigit():
        return
    cache = os.path.join(gmod_dir, "garrysmod", "cache", "workshop")
    link = os.path.join(cache, entry["id"] + ".gma")
    try:
        if os.path.exists(link):
            if os.path.samefile(link, src):
                entry["mount_link"], entry["mount_stamp"] = link, _stamp(link)
                return
            if not _is_our_link(entry, link):
                return                               # GMod's own file (or someone else's): never touch it
        if not os.path.isdir(cache):
            return
        with new_file(link) as tmp:                  # the old link stays if the new one can't be made
            if os.path.exists(tmp):
                os.remove(tmp)                       # left by a run that was stopped half way
            os.link(src, tmp)
        entry["mount_link"], entry["mount_stamp"] = link, _stamp(link)
        log(f"{entry['id']}: linked into GMod's cache/workshop so the s&box mount can load its models")
    except OSError as e:
        log(f"{entry['id']}: could not link into GMod's cache/workshop ({e}); its models won't load")


def unlink_mount(entry):
    link = entry.get("mount_link")
    src = entry.get("source") or ""
    if not link or not link.lower().endswith(".gma"):
        return
    try:
        # Only the hard link we made: still the same file as the Workshop .gma, or as that was when we linked it.
        if os.path.exists(link) and ((os.path.exists(src) and os.path.samefile(link, src)) or _is_our_link(entry, link)):
            os.remove(link)
    except OSError:
        pass


def add_addons(wids, workshop_dirs, data_dir=None, log=print, cancel=None, force=False, gmod_dir=None, failed=None):
    """Translates and enables the given Workshop ids. Returns the new manifest. With a list as failed, an addon
    that can't be packaged is logged and its id added there, and the others go on; without one, it raises."""
    manifest = load_manifest(data_dir)
    if gmod_dir:
        ensure_base(gmod_dir, manifest, data_dir, log)
    known = dict(workshop_files(workshop_dirs))
    for wid in wids:
        path = known.get(wid)
        if path is None:
            log(f"{wid}: not found in the Workshop folders")
            if failed is not None:
                failed.append(wid)
            continue
        old = next((a for a in manifest["addons"] if a["id"] == wid), None)
        if old and not force and is_current(old, path):
            old["enabled"] = True
            old["source"] = path
            mount_link(old, gmod_dir, log)
            log(f"{wid}: already up to date")
            continue
        try:
            entry = package_addon(wid, path, data_dir, log, cancel)
        except InterruptedError:                       # cancelled
            raise
        except Exception as e:
            if failed is None:
                raise
            log(f"{wid}: failed ({type(e).__name__}: {e})")
            failed.append(wid)
            continue
        if old and old.get("mount_link"):
            entry["mount_link"] = old["mount_link"]
            entry["mount_stamp"] = old.get("mount_stamp") or [old.get("source_size"), old.get("source_mtime")]
        mount_link(entry, gmod_dir, log)
        manifest["addons"] = [a for a in manifest["addons"] if a["id"] != wid] + [entry]
        save_manifest(manifest, data_dir)
    save_manifest(manifest, data_dir)
    return manifest


def remove_addons(wids, data_dir=None, log=print):
    manifest = load_manifest(data_dir)
    root = os.path.realpath(os.path.join(root_dir(data_dir), "addons"))
    for wid in wids:
        target = os.path.realpath(os.path.join(root, wid))
        if wid.isdigit() and os.path.dirname(target) == root:   # only ever inside our own folder
            shutil.rmtree(target, ignore_errors=True)
            shutil.rmtree(target + ".old", ignore_errors=True)
        for a in manifest["addons"]:
            if a["id"] == wid:
                unlink_mount(a)
        manifest["addons"] = [a for a in manifest["addons"] if a["id"] != wid]
        log(f"{wid}: removed")
    save_manifest(manifest, data_dir)
    return manifest


def set_enabled(wid, enabled, data_dir=None):
    manifest = load_manifest(data_dir)
    for a in manifest["addons"]:
        if a["id"] == wid:
            a["enabled"] = enabled
    save_manifest(manifest, data_dir)


# ---------------------------------------------------------------------------
# GMod's own Lua ("gmod base")
# ---------------------------------------------------------------------------
# Pure-Lua parts of GMod (hook, weapons, scripted_ents, list, baseclass, the table/string/math
# extensions...) run unchanged on the translator. They are read from the player's own GMod install
# and translated into the data folder as pseudo-addon "gmod"; nothing of GMod is copied into this
# project. The loader runs them first, in this order.

BASE_ID = "gmod"
BASE_FILES = [
    "includes/extensions/math/ease.lua", "includes/extensions/math.lua", "includes/extensions/table.lua",
    "includes/extensions/string.lua", "includes/modules/baseclass.lua", "includes/modules/hook.lua",
    "includes/modules/list.lua", "includes/util/color.lua", "includes/util.lua",
    "includes/extensions/util/worldpicker.lua", "includes/extensions/util.lua", "includes/extensions/net.lua",
    "includes/modules/weapons.lua", "includes/modules/scripted_ents.lua", "includes/modules/team.lua",
    "includes/modules/utf8.lua", "includes/modules/cvars.lua", "includes/modules/concommand.lua",
]


# The base weapon and base entities live in the base gamemode folder, not in lua/. They are packaged as
# if they were an addon's lua/weapons/... files, so the loader registers them like any SWEP/ENT.
BASE_ENTITY_FILES = [
    ("weapons/weapon_base/shared.lua", "lua/weapons/weapon_base/shared.lua"),
    ("weapons/weapon_base/sh_anim.lua", "lua/weapons/weapon_base/sh_anim.lua"),
    ("weapons/weapon_base/init.lua", "lua/weapons/weapon_base/init.lua"),
    ("weapons/weapon_base/cl_init.lua", "lua/weapons/weapon_base/cl_init.lua"),
    ("weapons/weapon_base/ai_translations.lua", "lua/weapons/weapon_base/ai_translations.lua"),
    ("entities/base_anim.lua", "lua/entities/base_anim.lua"),
    ("entities/base_point.lua", "lua/entities/base_point.lua"),
    ("entities/base_brush.lua", "lua/entities/base_brush.lua"),
    ("entities/base_filter.lua", "lua/entities/base_filter.lua"),
]


def package_gmod_base(gmod_dir, data_dir=None, log=print):
    """Translates BASE_FILES from the GMod install into addons/gmod and returns its manifest entry."""
    root = root_dir(data_dir)
    out_dir = os.path.join(root, "addons", BASE_ID)
    lua_root = os.path.join(gmod_dir, "garrysmod", "lua")
    tmp_dir = out_dir + ".new"
    shutil.rmtree(tmp_dir, ignore_errors=True)
    files, errors = [], []
    try:
        for order, rel in enumerate(BASE_FILES):
            src = os.path.join(lua_root, *rel.split("/"))
            try:
                with open(src, "rb") as f:
                    data = f.read()
            except OSError:
                errors.append({"file": rel, "error": "not found in your Garry's Mod install"})
                continue
            path = "lua/" + rel
            chunk = f"{BASE_ID}/{path}"
            try:
                source = translate_source(data.decode("latin-1"), chunk)
            except Exception as e:
                errors.append({"file": rel, "error": f"{type(e).__name__}: {e}"})
                continue
            dest = os.path.join(tmp_dir, *(path[:-4] + ".csx").split("/"))
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            with open(dest, "w", encoding="utf-8", newline="\n") as f:
                f.write(source)
            files.append({"lua": path, "csx": path[:-4] + ".csx", "chunk": chunk, "realm": "shared", "run": False,
                          "order": order, "kind": "base", "bytes": len(source)})
        ent_root = os.path.join(gmod_dir, "garrysmod", "gamemodes", "base", "entities")
        for src_rel, path in BASE_ENTITY_FILES:
            try:
                with open(os.path.join(ent_root, *src_rel.split("/")), "rb") as f:
                    data = f.read()
            except OSError:
                errors.append({"file": src_rel, "error": "not found in your Garry's Mod install"})
                continue
            chunk = f"{BASE_ID}/{path}"
            try:
                source = translate_source(data.decode("latin-1"), chunk)
            except Exception as e:
                errors.append({"file": src_rel, "error": f"{type(e).__name__}: {e}"})
                continue
            realm, run, order, kind = classify(path)
            dest = os.path.join(tmp_dir, *(path[:-4] + (".server.csx" if realm == "server" else ".csx")).split("/"))
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            with open(dest, "w", encoding="utf-8", newline="\n") as f:
                f.write(source)
            files.append({"lua": path, "csx": path[:-4] + (".server.csx" if realm == "server" else ".csx"), "chunk": chunk,
                          "realm": realm, "run": run, "order": order, "kind": kind, "bytes": len(source)})
        put_in_place(tmp_dir, out_dir)
    except BaseException:
        shutil.rmtree(tmp_dir, ignore_errors=True)
        raise
    log(f"gmod base: {len(files)} file(s) translated, {len(errors)} failed")
    return {"id": BASE_ID, "title": "GMod base (translated from your Garry's Mod install)", "enabled": True,
            "source": gmod_dir, "source_size": 0, "source_mtime": 0, "translator": TRANSLATOR_VERSION,
            "files": files, "errors": errors, "warnings": [], "packaged": int(time.time())}


def ensure_base(gmod_dir, manifest, data_dir=None, log=print):
    """Makes sure the manifest has an up-to-date gmod base entry."""
    old = next((a for a in manifest["addons"] if a["id"] == BASE_ID), None)
    if old and old.get("translator") == TRANSLATOR_VERSION and not old["errors"] and len(old["files"]) == len(BASE_FILES) + len(BASE_ENTITY_FILES):
        return manifest
    entry = package_gmod_base(gmod_dir, data_dir, log)
    manifest["addons"] = [a for a in manifest["addons"] if a["id"] != BASE_ID] + [entry]
    return manifest


# ---------------------------------------------------------------------------
# Command line
# ---------------------------------------------------------------------------

def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("command", choices=["list", "add", "remove", "status"])
    ap.add_argument("ids", nargs="*")
    ap.add_argument("--data", help="Sandbox data folder (default: found from the s&box install)")
    ap.add_argument("--force", action="store_true", help="translate again even if up to date")
    args = ap.parse_args(argv)

    if args.command == "status":
        for a in load_manifest(args.data)["addons"]:
            print(f"{a['id']:>12}  {'on ' if a['enabled'] else 'off'}  {len(a['files']):4} files  "
                  f"{len(a['errors'])} errors  {a['title']}" + (f"  [{', '.join(a['warnings'])}]" if a["warnings"] else ""))
        return 0
    if args.command == "remove":
        remove_addons(args.ids, args.data)
        return 0
    gmod_dir, workshop_dirs = find_paths(folders_button=False)
    if args.command == "list":
        for a in scan_workshop(workshop_dirs):
            print(f"{a['id']:>12}  {a['lua']:5} lua files  {a['title']}")
        return 0
    failed = []
    add_addons(args.ids, workshop_dirs, args.data, force=args.force, gmod_dir=gmod_dir, failed=failed)
    if failed:
        print(f"{len(failed)} addon(s) failed: {', '.join(failed)}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
