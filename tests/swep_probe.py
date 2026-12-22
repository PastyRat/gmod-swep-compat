"""Phase 5 probe: loads real SWEP addons, gives one to the player, fires it from Lua and reports.

    python tests/swep_probe.py WORKSHOP_ID CLASS [CLASS...]
"""
import os, sys, time
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT); sys.path.insert(0, os.path.join(ROOT, "tests"))
import gmod_addons
from gmod_common import sandbox_data_dir, find_paths
from test_loader import cli, script


def main(args):
    wid, classes = args[0], args[1:]
    data = sandbox_data_dir()
    gmod, ws = find_paths()
    gmod_addons.add_addons([wid], ws, data, force=True, gmod_dir=gmod)
    try:
        cli("play_stop", {}); time.sleep(3); cli("play_start", {}); time.sleep(25)
        script("GmcLoaderCheck.Start()")
        for _ in range(120):
            time.sleep(1)
            if "phase=done" in script("GmcLoaderCheck.Status()"):
                break
        print(script("GmcLoaderCheck.Status()")[:600])
        print("weapons:", script("GmcLoaderCheck.Weapons()")[:800])
        for cls in classes:
            script('GmcSwepCheck.Give( \\"%s\\" )' % cls)
        time.sleep(2)
        for cls in classes:
            print(cls, "->", script('GmcSwepCheck.Run( \\"%s\\" )' % cls)[:1500])
    finally:
        cli("play_stop", {})
        gmod_addons.remove_addons([wid], data, log=lambda *_: None)


if __name__ == "__main__":
    main(sys.argv[1:])
