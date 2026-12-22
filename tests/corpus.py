"""
Corpus test: runs the translator over every Lua file in Garry's Mod itself and in every
installed Workshop addon, and reports what fails.

    python tests/corpus.py              parse only
    python tests/corpus.py --emit       parse and translate to C#
    python tests/corpus.py --limit 50   only the first 50 addons (quick check)

Reads the .gma files directly (old LZMA .bin downloads are unpacked in memory); never writes
anything into the Workshop or GMod folders. A report goes to tests/corpus_report.txt.
"""

import argparse
import collections
import os
import sys
import time
import traceback

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

import gmod_map_picker as picker  # noqa: E402  (GMA readers and folder detection)
from gmodcompat_translator.lexer import LuaSyntaxError  # noqa: E402
from gmodcompat_translator.parser import parse  # noqa: E402

MAX_LUA_FILE = 8 << 20   # skip absurdly large files (generated data dumps)


def gmod_lua_files(gmod_dir):
    """GMod's own Lua: lua/ and gamemodes/ (base, sandbox, terrortown...)."""
    base = os.path.join(gmod_dir, "garrysmod")
    for sub in ("lua", "gamemodes"):
        for folder, _dirs, files in os.walk(os.path.join(base, sub)):
            for f in files:
                if f.endswith(".lua"):
                    path = os.path.join(folder, f)
                    rel = os.path.relpath(path, base).replace("\\", "/")
                    with open(path, "rb") as fh:
                        yield "garrysmod", rel, fh.read()


def gma_lua_files(path):
    """Yields (name, bytes) for each .lua entry of a .gma or legacy .bin."""
    if path.endswith(".gma"):
        info = picker.read_gma(path)
        for e in info.entries:
            if e.name.endswith(".lua") and e.size <= MAX_LUA_FILE:
                yield e.name, picker.read_file_part(path, e.offset, e.size)
        return
    # Legacy .bin: LZMA-compressed GMA. Read the header, then stream once more and cut out
    # the .lua entries by offset.
    info = picker.read_legacy_bin(path)
    wanted = sorted((e.offset, e.size, e.name) for e in info.entries
                    if e.name.endswith(".lua") and e.size <= MAX_LUA_FILE)
    if not wanted:
        return
    pos = 0
    buf = bytearray()
    wi = 0
    for chunk in picker._lzma_chunks(path):
        buf += chunk
        while wi < len(wanted):
            off, size, name = wanted[wi]
            if off + size > pos + len(buf):
                break
            start = off - pos
            yield name, bytes(buf[start:start + size])
            wi += 1
        # Drop what no remaining entry needs.
        keep_from = wanted[wi][0] - pos if wi < len(wanted) else len(buf)
        if keep_from > 0:
            del buf[:keep_from]
            pos += keep_from
        if wi >= len(wanted):
            return


def workshop_addons(workshop_dirs):
    for wdir in workshop_dirs:
        for item in sorted(os.listdir(wdir)):
            folder = os.path.join(wdir, item)
            if not os.path.isdir(folder):
                continue
            for f in os.listdir(folder):
                if f.endswith(".gma") or f.endswith(".bin"):
                    yield item, os.path.join(folder, f)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--emit", action="store_true", help="also translate each file to C#")
    ap.add_argument("--limit", type=int, default=0, help="only this many Workshop addons")
    ap.add_argument("--show", type=int, default=40, help="failures to print")
    args = ap.parse_args()

    emit = None
    if args.emit:
        from gmodcompat_translator.translate import translate_file
        emit = translate_file

    gmod_dir, workshop_dirs = picker.find_paths()
    stats = collections.Counter()
    failures = []           # (source, file, kind, message)
    error_kinds = collections.Counter()
    t0 = time.time()
    total_bytes = 0

    def check(source, name, data):
        nonlocal total_bytes
        stats["files"] += 1
        total_bytes += len(data)
        text = data.decode("latin-1")
        try:
            tree = parse(text, name)
            stats["parsed"] += 1
        except LuaSyntaxError as e:
            failures.append((source, name, "syntax", str(e)))
            error_kinds["syntax: " + e.message.split(" near ")[0]] += 1
            return
        except RecursionError:
            failures.append((source, name, "recursion", "nesting too deep for the parser"))
            error_kinds["recursion"] += 1
            return
        except Exception as e:  # a parser bug, not bad input
            failures.append((source, name, "crash", f"{type(e).__name__}: {e}\n{traceback.format_exc()}"))
            error_kinds["parser crash: " + type(e).__name__] += 1
            return
        if emit:
            try:
                emit(tree, name)
                stats["emitted"] += 1
            except Exception as e:
                failures.append((source, name, "emit", f"{type(e).__name__}: {e}\n{traceback.format_exc()}"))
                error_kinds["emit: " + str(e).split("\n")[0][:80]] += 1

    for source, name, data in gmod_lua_files(gmod_dir):
        check(source, name, data)

    addons = list(workshop_addons(workshop_dirs))
    if args.limit:
        addons = addons[:args.limit]
    for i, (item, path) in enumerate(addons):
        stats["addons"] += 1
        try:
            for name, data in gma_lua_files(path):
                check(item, name, data)
        except picker.NotAGma:
            stats["not addons"] += 1
        except Exception as e:
            stats["unreadable addons"] += 1
            failures.append((item, os.path.basename(path), "read", f"{type(e).__name__}: {e}"))
        if (i + 1) % 50 == 0:
            print(f"  ...{i + 1}/{len(addons)} addons, {stats['files']} files", flush=True)

    elapsed = time.time() - t0
    lines = [f"files {stats['files']} ({total_bytes / 1e6:.1f} MB), parsed {stats['parsed']}"
             + (f", emitted {stats['emitted']}" if emit else "")
             + f", addons {stats['addons']} (not addons {stats['not addons']}, unreadable {stats['unreadable addons']})"
             + f", {elapsed:.1f} s",
             f"parse rate: {100.0 * stats['parsed'] / max(1, stats['files']):.3f}%"]
    if emit:
        lines.append(f"emit rate (of parsed): {100.0 * stats['emitted'] / max(1, stats['parsed']):.3f}%")
    lines.append("failure kinds:")
    for kind, count in error_kinds.most_common():
        lines.append(f"  {count:6d}  {kind}")
    report = "\n".join(lines)
    print(report)
    print("first failures:")
    for f in failures[:args.show]:
        print(f"  [{f[2]}] {f[0]} {f[1]}: {f[3].splitlines()[0]}")
    with open(os.path.join(ROOT, "tests", "corpus_report.txt"), "w", encoding="utf-8") as out:
        out.write(report + "\n\nall failures:\n")
        for f in failures:
            out.write(f"[{f[2]}] {f[0]} {f[1]}: {f[3]}\n")


if __name__ == "__main__":
    main()
