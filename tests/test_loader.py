"""
End-to-end check of the picker's packager and the in-game loader.

Builds a fixture addon (tests/lua/loader_fixture) as a .gma, packages it into Sandbox's data
folder as Workshop id 9000001 (your own gmodcompat/index.txt and addons.json are saved and put
back afterwards), starts play mode in the open s&box editor, starts the loader and compares what
the Lua files did with the expectations below.

    python tests/test_loader.py

Needs the editor open on sbox/gmod_compat (sbox-cli --idle-timeout 86400 --project ...).
s&box is found through Steam; set FACEPUNCH_ENGINE to its folder if that fails.
"""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

import gmod_addons  # noqa: E402
from gmod_common import find_paths, find_sbox_dir, sandbox_data_dir, write_gma  # noqa: E402

FIXTURE = os.path.join(ROOT, "tests", "lua", "loader_fixture")
PROJECT = os.path.join(ROOT, "sbox", "gmod_compat")
WID = "9000001"

EXPECTED = {
    "phase": "done",
    "server_order": "main;err;sv;swep;",
    "client_order": "main;err;cl;swep;",
    "server_include": "42",
    "server_helper": "1",
    "client_helper": "1",
    "server_side": "S",
    "client_side": "C",
}


def sbox_cli():
    """The path of sbox-cli.exe. Looked up when needed, so importing this works without s&box."""
    sbox = find_sbox_dir()
    if not sbox:
        raise RuntimeError("Couldn't find s&box. Set the FACEPUNCH_ENGINE environment variable to its folder.")
    return os.path.join(sbox, "bin", "managed", "sbox-cli.exe")


def cli(tool, args):
    p = subprocess.run([sbox_cli(), "--call", tool, json.dumps(args)], cwd=PROJECT, capture_output=True,
                       text=True, encoding="utf-8", errors="replace")
    return p.stdout.strip() + p.stderr.strip()


def script(code):
    """Runs C# in the editor that calls into the loaded game scripts."""
    wrapper = ('var s = Game.Scripting.CreateScript( "return ' + code + ';" );'
               ' return s.RunAndReturn<string>() ?? ( "SCRIPT ERROR: " + s.LastError );')
    return cli("run_csharp", {"code": wrapper})


def main():
    data = sandbox_data_dir()
    root = gmod_addons.root_dir(data)
    saved = {}
    for name in ("index.txt", "addons.json"):
        p = os.path.join(root, name)
        # The user's real list, also kept on disk: a run that is killed never reaches the finally below.
        if os.path.exists(p + ".before_test"):
            os.replace(p + ".before_test", p)
        if os.path.exists(p):
            shutil.copy2(p, p + ".before_test")
            with open(p, "rb") as f:
                saved[name] = f.read()
    work = tempfile.mkdtemp(prefix="gmc_loader_")
    try:
        ws = os.path.join(work, "4000")
        os.makedirs(os.path.join(ws, WID))
        files = {}
        for folder, _d, names in os.walk(FIXTURE):
            for n in names:
                full = os.path.join(folder, n)
                rel = os.path.relpath(full, FIXTURE).replace("\\", "/").lower()
                with open(full, "rb") as f:
                    files[rel] = f.read()
        write_gma(os.path.join(ws, WID, "fixture.gma"), "Loader fixture", "", files)

        # Package only the fixture: a manifest of its own, so the game loads nothing else.
        manifest_path = os.path.join(root, "addons.json")
        if os.path.exists(manifest_path):
            os.remove(manifest_path)
        gmod_addons.add_addons([WID], [ws], data, force=True, gmod_dir=find_paths()[0])

        cli("play_stop", {})
        time.sleep(3)
        print("play_start:", cli("play_start", {})[:80])
        time.sleep(25)                                  # scene load
        print("start:", script("GmcLoaderCheck.Start()"))
        report = ""
        for _ in range(30):
            time.sleep(1)
            report = script("GmcLoaderCheck.Report()")
            if "phase=done" in report:
                break
        errs = script("GmcLoaderCheck.Errors(60)")
        got = dict(line.split("=", 1) for line in report.splitlines() if "=" in line)
        bad = 0
        for k, want in EXPECTED.items():
            ok = got.get(k) == want
            bad += not ok
            print(("PASS " if ok else "FAIL ") + f"{k}: {got.get(k)!r}" + ("" if ok else f" (wanted {want!r})"))
        fx = [l for l in errs.splitlines() if "9000001" in l]
        ok = len(fx) == 2 and all("boom" in l for l in fx)       # only zz_err.lua fails, once per state
        print(("PASS " if ok else "FAIL ") + f"fixture errors: {len(fx)}")
        bad += not ok
        print("base errors (GMod's own Lua):", len([l for l in errs.splitlines() if l.startswith(("server lua/includes", "client lua/includes"))]))
        if bad:
            print("\n" + report)
        return 1 if bad else 0
    finally:
        cli("play_stop", {})
        gmod_addons.remove_addons([WID], data, log=lambda *_: None)
        for name in ("index.txt", "addons.json"):
            p = os.path.join(root, name)
            if name in saved:
                with open(p, "wb") as f:
                    f.write(saved[name])
            elif os.path.exists(p):
                os.remove(p)
            if os.path.exists(p + ".before_test"):
                os.remove(p + ".before_test")
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
