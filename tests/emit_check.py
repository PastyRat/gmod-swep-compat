"""
Translates GMod's own Lua and Workshop addons to C#, writes the files to a folder, and compiles
them against gmodcompat_translator/runtime_contract.cs with tests/cscheck (Roslyn from s&box).

    python tests/emit_check.py OUT_FOLDER            every addon
    python tests/emit_check.py OUT_FOLDER --every 8  every 8th addon (quicker)

OUT_FOLDER is emptied first. Needs the .NET SDK and FACEPUNCH_ENGINE (the s&box install).
"""

import argparse
import glob
import hashlib
import os
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

import gmod_map_picker as picker  # noqa: E402
from gmodcompat_translator.lexer import LuaSyntaxError  # noqa: E402
from gmodcompat_translator.translate import translate_source  # noqa: E402
from tests.corpus import gma_lua_files, gmod_lua_files, workshop_addons  # noqa: E402


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("out")
    ap.add_argument("--every", type=int, default=1)
    args = ap.parse_args()

    if os.path.isdir(args.out):
        shutil.rmtree(args.out)
    os.makedirs(args.out)
    gmod_dir, workshop_dirs = picker.find_paths()
    written = lua_bytes = cs_bytes = 0

    def write(source, name, data):
        nonlocal written, lua_bytes, cs_bytes
        try:
            cs = translate_source(data.decode("latin-1"), name)
        except LuaSyntaxError:
            return
        key = hashlib.sha1((source + "/" + name).encode()).hexdigest()[:10]
        base = os.path.basename(name)[:-4]
        with open(os.path.join(args.out, f"{key}_{base}.csx"), "w", encoding="utf-8") as f:
            f.write(cs)
        written += 1
        lua_bytes += len(data)
        cs_bytes += len(cs)

    for source, name, data in gmod_lua_files(gmod_dir):
        write(source, name, data)
    for i, (item, path) in enumerate(workshop_addons(workshop_dirs)):
        if i % args.every:
            continue
        try:
            for name, data in gma_lua_files(path):
                write(item, name, data)
        except picker.NotAGma:
            pass
    print(f"wrote {written} files: {lua_bytes / 1e6:.1f} MB Lua -> {cs_bytes / 1e6:.1f} MB C# "
          f"({cs_bytes / max(1, lua_bytes):.2f}x)", flush=True)

    checker = os.path.join(ROOT, "tests", "cscheck")
    return subprocess.call(["dotnet", "run", "--project", checker, "--", args.out])


if __name__ == "__main__":
    sys.exit(main())
