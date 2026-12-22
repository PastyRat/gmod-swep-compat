"""
Fires every registered SWEP through the per-frame control path real input uses: equips each weapon,
holds attack1 for 1.2 s (GmcWeapons.State.ForceAttack1 stands in for the mouse button) and reports
shots, clip changes and the Lua errors raised meanwhile.

    python tests/fire_sweep.py WORKSHOP_ID [WORKSHOP_ID...]
"""
import os, sys, time
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT); sys.path.insert(0, os.path.join(ROOT, "tests"))
import gmod_addons
from gmod_common import sandbox_data_dir, find_paths
from test_loader import cli, script


def main(ids):
    data = sandbox_data_dir()
    gmod, ws = find_paths()
    gmod_addons.add_addons(ids, ws, data, force=True, gmod_dir=gmod)
    keep = os.environ.get("KEEP") == "1"
    try:
        cli("play_stop", {}); time.sleep(3); cli("play_start", {}); time.sleep(25)
        script("GmcLoaderCheck.Start()")
        for _ in range(240):
            time.sleep(1)
            if script("GmcLoaderCheck.Status()").startswith("done"):
                break
        print(script("GmcLoaderCheck.Status()")[:300])
        print(script("GmcSwepCheck.GiveAll()"))
        time.sleep(4)
        print(script("GmcFireTester.Start()"))
        for _ in range(900):
            time.sleep(5)
            rep = script("GmcFireTester.Report()")
            if "| done" in rep:
                break
        print(rep)
    finally:
        if not keep:
            cli("play_stop", {})
            gmod_addons.remove_addons(ids, data, log=lambda *_: None)


if __name__ == "__main__":
    main(sys.argv[1:])
