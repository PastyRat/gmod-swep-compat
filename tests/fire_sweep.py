"""
Fires every registered SWEP through the per-frame control path real input uses: equips each weapon,
holds attack1 for 1.2 s (GmcWeapons.State.ForceAttack1 stands in for the mouse button) and reports
shots, clip changes and the Lua errors raised meanwhile.

    python tests/fire_sweep.py [--all] WORKSHOP_ID [WORKSHOP_ID...]

Tests one weapon of each type (see weapon_check.py); --all tests every weapon.
"""
import os, sys, time
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT); sys.path.insert(0, os.path.join(ROOT, "tests"))
import gmod_addons
from gmod_common import sandbox_data_dir, find_paths
from test_loader import cli, script
from weapon_check import start_play


def main(ids):
    every = "--all" in ids
    ids = [i for i in ids if i != "--all"]
    data = sandbox_data_dir()
    gmod, ws = find_paths()
    gmod_addons.add_addons(ids, ws, data, force=True, gmod_dir=gmod)
    keep = os.environ.get("KEEP") == "1"
    try:
        print(start_play())
        print(script("GmcSwepCheck.GiveAll()" if every else "GmcSample.Give( 1 )"))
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
