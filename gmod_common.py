"""Helpers shared by the map picker and the addon picker: finding Steam / GMod / the
Workshop folders, and reading GMA (Garry's Mod addon) files, old LZMA-packed ones included."""

import contextlib
import json
import lzma
import os
import re
import shutil
import struct
import time
import zlib


# Leave as None to find Steam automatically from the registry.
STEAM_PATH_OVERRIDE = None          # e.g. "E:\steam"

# Nothing this tool writes may leave less free space than this on the drive.
KEEP_FREE_BYTES = 2 << 30

GMOD_APP_ID = "4000"
SBOX_APP_ID = "590830"

# Limits that stop a damaged or booby-trapped Workshop addon from using huge amounts of
# memory or disk. Real addons are far below all of them.
MAX_HEADER_BYTES = 64 << 20        # an addon's title, description and file list
LZMA_MEMLIMIT = 256 << 20          # old-format addons use at most a 32 MB dictionary


# ---------------------------------------------------------------------------
# Finding Steam, GMod and the Workshop folders
# ---------------------------------------------------------------------------

def find_steam_path():
    if STEAM_PATH_OVERRIDE:
        return STEAM_PATH_OVERRIDE
    try:
        import winreg
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam") as key:
            return os.path.normpath(winreg.QueryValueEx(key, "SteamPath")[0])
    except OSError:
        return None


def _unique_paths(paths):
    """Removes duplicates (ignoring case and slashes) but keeps the original spelling."""
    seen, out = set(), []
    for p in paths:
        key = os.path.normcase(os.path.normpath(p))
        if key not in seen:
            seen.add(key)
            out.append(os.path.normpath(p))
    return out


def steam_libraries(steam):
    """Every Steam library folder, Steam's own first."""
    libraries = [steam]
    try:
        with open(os.path.join(steam, "steamapps", "libraryfolders.vdf"), encoding="utf-8", errors="replace") as f:
            for m in re.finditer(r'"path"\s+"([^"]+)"', f.read()):
                libraries.append(m.group(1).replace("\\\\", "\\"))
    except OSError:
        pass
    return _unique_paths(libraries)


def _manifest(steamapps, app_id):
    return os.path.join(steamapps, f"appmanifest_{app_id}.acf")


def installed_app_dir(library, app_id, default_name):
    """The folder of a game Steam has installed in this library, or None. A folder without Steam's manifest
    doesn't count: moving or uninstalling a game can leave one behind."""
    steamapps = os.path.join(library, "steamapps")
    try:
        with open(_manifest(steamapps, app_id), encoding="utf-8", errors="replace") as f:
            m = re.search(r'"installdir"\s+"([^"]+)"', f.read())
    except OSError:
        return None
    folder = os.path.join(steamapps, "common", m.group(1) if m else default_name)
    return folder if os.path.isdir(folder) else None


def auto_detect_paths():
    """Asks Steam where things are. Returns (gmod_dir or None, [workshop dirs]); never raises."""
    steam = find_steam_path()
    if not steam or not os.path.isdir(steam):
        return None, []
    gmod_dir = None
    workshop_dirs = []
    for lib in steam_libraries(steam):
        gmod_dir = gmod_dir or installed_app_dir(lib, GMOD_APP_ID, "GarrysMod")
        ws = os.path.join(lib, "steamapps", "workshop", "content", GMOD_APP_ID)
        if os.path.isdir(ws):
            workshop_dirs.append(ws)
    return gmod_dir, workshop_dirs


# --- Folders chosen by hand (the "Folders…" button) are saved next to this script ---

SETTINGS_FILE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "gmod_map_picker_settings.json")


def load_settings():
    try:
        with open(SETTINGS_FILE, encoding="utf-8") as f:
            s = json.load(f)
    except (OSError, ValueError):
        s = {}
    return {"gmod_dir": s.get("gmod_dir") or "",
            "workshop_dirs": [d for d in s.get("workshop_dirs", []) if d]}


def save_settings(settings):
    with open(SETTINGS_FILE, "w", encoding="utf-8") as f:
        json.dump(settings, f, indent=2)


def normalize_gmod_dir(path):
    """Accepts the GarrysMod install folder, or the 'garrysmod' folder inside it. None if neither."""
    path = os.path.normpath(path)
    if os.path.isdir(os.path.join(path, "garrysmod")):
        return path
    if os.path.basename(path).lower() == "garrysmod" and os.path.exists(os.path.join(path, "garrysmod_dir.vpk")):
        return os.path.dirname(path)
    return None


def _has_workshop_items(path):
    try:
        return any(name.isdigit() and os.path.isdir(os.path.join(path, name)) for name in os.listdir(path))
    except OSError:
        return False


def normalize_workshop_dir(path):
    """Accepts ...\\workshop\\content\\4000 itself, or any folder above it (a Steam library,
    its steamapps folder, ...). None if no GMod Workshop folder is found there."""
    path = os.path.normpath(path)
    if os.path.basename(path) == GMOD_APP_ID or _has_workshop_items(path):
        return path if os.path.isdir(path) else None
    for sub in (["content", GMOD_APP_ID], ["workshop", "content", GMOD_APP_ID],
                ["steamapps", "workshop", "content", GMOD_APP_ID]):
        candidate = os.path.join(path, *sub)
        if os.path.isdir(candidate):
            return candidate
    return None


def find_paths(settings=None, folders_button=True):
    """Returns (gmod_dir, [workshop content dirs]). Hand-picked folders win over detected ones.
    folders_button: whether the caller has the map picker's 'Folders…' button for its error messages to name."""
    settings = settings or load_settings()
    auto_gmod, auto_ws = auto_detect_paths()

    gmod_dir = auto_gmod
    if settings["gmod_dir"]:
        gmod_dir = normalize_gmod_dir(settings["gmod_dir"])
        if gmod_dir is None:
            raise RuntimeError(f"The Garry's Mod folder you chose doesn't look right:\n{settings['gmod_dir']}\n\n"
                               + ("Click 'Folders…' and choose the GarrysMod folder (the one containing 'garrysmod')."
                                  if folders_button else
                                  "It was chosen in the map picker: choose it again there, or delete the file\n" + SETTINGS_FILE))
    if gmod_dir is None:
        raise RuntimeError("Couldn't find Garry's Mod automatically.\n\n"
                           + ("Click 'Folders…' and choose your GarrysMod folder." if folders_button else
                              "Install it through Steam, start it once and try again."))

    if settings["workshop_dirs"]:
        workshop_dirs = [d for d in (normalize_workshop_dir(p) for p in settings["workshop_dirs"]) if d]
    else:
        workshop_dirs = list(auto_ws)
        # GMod's own library usually holds its Workshop downloads, even if Steam couldn't be asked. It comes
        # first: another library can still have old copies, from before GMod was moved.
        derived = os.path.join(os.path.dirname(os.path.dirname(gmod_dir)), "workshop", "content", GMOD_APP_ID)
        if os.path.isdir(derived):
            workshop_dirs.insert(0, derived)
    return gmod_dir, _unique_paths(workshop_dirs)


# ---------------------------------------------------------------------------
# GMA (GMod addon) files
# ---------------------------------------------------------------------------

class GmaEntry:
    __slots__ = ("name", "size", "offset")

    def __init__(self, name, size, offset):
        self.name, self.size, self.offset = name, size, offset


class GmaInfo:
    def __init__(self, title, description, author, entries):
        self.title = title
        self.description = description
        self.author = author
        self.entries = entries

    @property
    def maps(self):
        return sorted(e.name[5:-4] for e in self.entries if re.fullmatch(r"maps/[^/]+\.bsp", e.name))

    def entry(self, name):
        return next((e for e in self.entries if e.name == name), None)


class _ChunkReader:
    """Reads a GMA header from any source of byte chunks (a file, or an LZMA stream)."""

    def __init__(self, next_chunk):
        self.next_chunk = next_chunk
        self.buf = bytearray()
        self.pos = 0

    def _more(self):
        if len(self.buf) > MAX_HEADER_BYTES:
            raise ValueError("addon header is far too large (damaged file?)")
        chunk = self.next_chunk()
        if not chunk:
            raise EOFError("unexpected end of addon file")
        self.buf += chunk

    def read(self, n):
        while len(self.buf) - self.pos < n:
            self._more()
        out = bytes(self.buf[self.pos:self.pos + n])
        self.pos += n
        return out

    def cstr(self):
        while True:
            end = self.buf.find(0, self.pos)
            if end >= 0:
                s = self.buf[self.pos:end].decode("utf-8", "replace")
                self.pos = end + 1
                return s
            self._more()


class NotAGma(ValueError):
    """Workshop items that aren't addons (dupes, saves) live in the same folder."""


def _parse_gma(reader):
    if reader.read(4) != b"GMAD":
        raise NotAGma("not a GMA file")
    version = reader.read(1)[0]
    reader.read(16)                                   # steam id, timestamp
    if version > 1:
        while reader.cstr():                          # required content list
            pass
    title, description, author = reader.cstr(), reader.cstr(), reader.cstr()
    reader.read(4)                                    # addon version
    raw = []
    while struct.unpack("<I", reader.read(4))[0] != 0:
        name = reader.cstr().replace("\\", "/").lower()
        size, _crc = struct.unpack("<qI", reader.read(12))
        if size < 0:
            raise ValueError(f"negative file size in addon header ({name}): damaged file?")
        raw.append((name, size))
    offset = reader.pos
    entries = []
    for name, size in raw:
        entries.append(GmaEntry(name, size, offset))
        offset += size
    return GmaInfo(title, description, author, entries)


def read_gma(path):
    with open(path, "rb") as f:
        return _parse_gma(_ChunkReader(lambda: f.read(1 << 16)))


def _lzma_chunks(path, max_out=4 << 20):
    """Unpacks an old-format addon in pieces of at most max_out bytes. LZMA can shrink data
    7000:1, so without that limit one step of a booby-trapped file could need gigabytes of RAM."""
    decomp = lzma.LZMADecompressor(format=lzma.FORMAT_ALONE, memlimit=LZMA_MEMLIMIT)
    with open(path, "rb") as f:
        while not decomp.eof:
            raw = b""
            if decomp.needs_input:
                raw = f.read(1 << 20)
                if not raw:
                    raise EOFError("addon file ends too early (damaged, or still downloading?)")
            out = decomp.decompress(raw, max_length=max_out)
            if out:
                yield out


def read_legacy_bin(path):
    """Old Workshop downloads are LZMA-compressed GMAs. Reads just the header."""
    chunks = _lzma_chunks(path)
    return _parse_gma(_ChunkReader(lambda: next(chunks, b"")))


def legacy_unpacked_size(path):
    with open(path, "rb") as f:
        f.seek(5)
        return struct.unpack("<Q", f.read(8))[0]


def read_file_part(path, offset, size):
    with open(path, "rb") as f:
        f.seek(offset)
        return f.read(size)


@contextlib.contextmanager
def new_file(path):
    """Gives a temporary name to write path's new contents to. When the block ends, the finished
    file takes path's place in one step; if anything fails, the half-written file is deleted."""
    tmp = path + ".tmp"
    try:
        yield tmp
        os.replace(tmp, path)
    except BaseException:
        with contextlib.suppress(OSError):
            os.remove(tmp)
        raise


def write_gma(path, title, description, files):
    """Writes a GMA containing files: {path_in_addon: bytes}."""
    crc = 0
    with new_file(path) as tmp, open(tmp, "wb") as f:
        def w(b):
            nonlocal crc
            crc = zlib.crc32(b, crc)
            f.write(b)

        w(b"GMAD" + bytes([3]) + struct.pack("<QQ", 0, int(time.time())) + b"\0")
        for s in (title, description, "gmod_map_picker"):
            w(s.encode("utf-8") + b"\0")
        w(struct.pack("<i", 1))
        for i, (name, data) in enumerate(files.items(), 1):
            w(struct.pack("<I", i) + name.encode("utf-8") + b"\0" + struct.pack("<qI", len(data), zlib.crc32(data)))
        w(struct.pack("<I", 0))
        for data in files.values():
            w(data)
        f.write(struct.pack("<I", crc & 0xFFFFFFFF))


def human_size(n):
    for unit in ("B", "KB", "MB", "GB"):
        if n < 1024 or unit == "GB":
            return f"{n:.0f} {unit}" if unit in ("B", "KB") else f"{n:.1f} {unit}"
        n /= 1024


def ensure_free_space(folder, needed, what):
    free = shutil.disk_usage(folder).free
    if free - needed < KEEP_FREE_BYTES:
        raise RuntimeError(f"not enough disk space to {what}: it needs {human_size(needed)}, "
                           f"{human_size(free)} is free, and this tool always leaves "
                           f"{human_size(KEEP_FREE_BYTES)} free")


# ---------------------------------------------------------------------------
# s&box, and reading files out of an addon
# ---------------------------------------------------------------------------

def _is_leftover(sbox_dir):
    """True for a folder in a Steam library that Steam doesn't have s&box installed in (any more)."""
    common = os.path.dirname(sbox_dir)
    steamapps = os.path.dirname(common)
    return (os.path.basename(common).lower() == "common" and os.path.basename(steamapps).lower() == "steamapps"
            and not os.path.exists(_manifest(steamapps, SBOX_APP_ID)))


def find_sbox_dir():
    """The s&box install folder: FACEPUNCH_ENGINE, else where Steam says it is installed. Folders an old install
    left behind are only used when there is nothing better: the game doesn't read what is written there."""
    env = os.environ.get("FACEPUNCH_ENGINE")
    env = os.path.normpath(env) if env and os.path.isdir(env) else None
    if env and not _is_leftover(env):
        return env
    steam = find_steam_path()
    libs = steam_libraries(steam) if steam else []
    for lib in libs:
        found = installed_app_dir(lib, SBOX_APP_ID, "sbox")
        if found:
            return found
    if env:
        return env
    for lib in libs:
        cand = os.path.join(lib, "steamapps", "common", "sbox")
        if os.path.isdir(cand):
            return cand
    return None


def sandbox_data_dir(sbox_dir=None):
    """Sandbox's own data folder, which the gmod_compat addon reads (its FileSystem.Data)."""
    sbox_dir = sbox_dir or find_sbox_dir()
    if not sbox_dir:
        raise RuntimeError("Couldn't find s&box. Set the FACEPUNCH_ENGINE environment variable to its folder.")
    return os.path.join(sbox_dir, "data", "facepunch", "sandbox")


def iter_gma_files(path, wanted, max_size=8 << 20):
    """Yields (name, bytes) for each entry of a .gma or legacy .bin whose name wanted(name) accepts.
    Old LZMA downloads are streamed once, never unpacked to disk."""
    if path.endswith(".gma"):
        info = read_gma(path)
        for e in info.entries:
            if wanted(e.name) and e.size <= max_size:
                yield e.name, read_file_part(path, e.offset, e.size)
        return
    info = read_legacy_bin(path)
    todo = sorted((e.offset, e.size, e.name) for e in info.entries if wanted(e.name) and e.size <= max_size)
    if not todo:
        return
    pos, buf, i = 0, bytearray(), 0
    for chunk in _lzma_chunks(path):
        buf += chunk
        while i < len(todo):
            off, size, name = todo[i]
            if off + size > pos + len(buf):
                break
            start = off - pos
            yield name, bytes(buf[start:start + size])
            i += 1
        # Never drop more than the buffer holds: the next wanted file may start beyond it, and pos
        # must stay the absolute offset of buf[0].
        keep_from = min(todo[i][0] - pos, len(buf)) if i < len(todo) else len(buf)
        if keep_from > 0:
            del buf[:keep_from]
            pos += keep_from
        if i >= len(todo):
            return


def addon_info(path):
    return read_gma(path) if path.endswith(".gma") else read_legacy_bin(path)
