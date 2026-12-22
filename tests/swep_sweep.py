"""
Phase 5 progress measure: loads real addons, gives the player every SWEP they register, fires,
reloads and thinks each once from Lua, and prints the most common errors.

    python tests/swep_sweep.py WORKSHOP_ID [WORKSHOP_ID...]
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
    try:
        cli("play_stop", {}); time.sleep(3); cli("play_start", {}); time.sleep(25)
        script("GmcLoaderCheck.Start()")
        for _ in range(180):
            time.sleep(1)
            if script("GmcLoaderCheck.Status()").startswith("done"):
                break
        print(script("GmcLoaderCheck.Status()")[:300])
        print(script("GmcLoaderCheck.Slots()"))
        print(script("GmcSwepCheck.GiveAll()"))
        time.sleep(4)
        print(script("GmcSwepCheck.FireAll()"))
        print(script("GmcEntCheck.SpawnAll()"))
        time.sleep(5)
        print(script("GmcEntCheck.Report()"))
    finally:
        cli("play_stop", {})
        gmod_addons.remove_addons(ids, data, log=lambda *_: None)


if __name__ == "__main__":
    main(sys.argv[1:])
