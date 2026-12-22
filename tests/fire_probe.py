"""
Fires SWEPs with simulated input (Input.SetAction held for N frames) and reports what happened.

    python tests/fire_probe.py WORKSHOP_ID CLASS [CLASS...]
"""
import os, sys, time
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT); sys.path.insert(0, os.path.join(ROOT, "tests"))
import gmod_addons
from gmod_common import sandbox_data_dir, find_paths
from test_loader import cli, script


def q(s):
    return '\\"' + s + '\\"'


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
        print(script("GmcInputCheck.Usp()")); time.sleep(2)
        print(script("GmcInputCheck.Hold( 120 )")); time.sleep(5)
        print(script("GmcInputCheck.UspClip()"))
        for cls in classes:
            script("GmcSwepCheck.Give( %s )" % q(cls))
            time.sleep(2)
            print(script("GmcSwepCheck.Equip( %s )" % q(cls)))
            time.sleep(2)
            print(script("GmcInputCheck.Hold( 120 )"))
            time.sleep(5)
            print(script("GmcInputCheck.Counters()"))
    finally:
        cli("play_stop", {})
        gmod_addons.remove_addons([wid], data, log=lambda *_: None)


if __name__ == "__main__":
    main(sys.argv[1:])
