"""
Checks the behaviour addons in general rely on (health, bullets, reload time, view models, finding
entities, console commands) inside the running game: tests/lua/play/compat.lua, once without and once
with a Lua weapon in hand, next to a spawned NPC.

    python tests/compat_check.py [weapon class ...]

Needs the editor open on sbox/gmod_compat and at least one packaged addon with those weapons.
"""

import json
import os
import sys
import tempfile
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)
sys.path.insert(0, os.path.join(ROOT, "tests"))

import gmod_addons  # noqa: E402
from gmod_common import sandbox_data_dir  # noqa: E402
from gmodcompat_translator.translate import translate_source  # noqa: E402
from test_loader import cli, script  # noqa: E402

CHUNK = "tests/play/compat.lua"


def reload_lengths():
    """view model path -> the lengths of its ACT_VM_RELOAD sequences, from the packaged tables."""
    out, model = {}, None
    base = os.path.join(gmod_addons.root_dir(sandbox_data_dir()), "addons")
    for wid in os.listdir(base):
        path = os.path.join(base, wid, "vm_events.txt")
        if not os.path.exists(path):
            continue
        with open(path, encoding="utf-8") as f:
            for line in f:
                p = line.rstrip("\n").split("\t")
                if p[0] == "M":
                    model = p[1]
                elif p[0] == "Q" and p[2] == "ACT_VM_RELOAD":
                    out.setdefault(model, []).append(float(p[3]))
    return out


def text(answer):
    """The string a script returned (the CLI may print it as JSON)."""
    try:
        v = json.loads(answer)
        return v if isinstance(v, str) else answer
    except ValueError:
        return answer


def main():
    weapons = sys.argv[1:] or ["m9k_m4a1", "m9k_m3", "weapon_mp5_nch"]
    lengths = reload_lengths()
    cli("play_stop", {})
    time.sleep(2)
    cli("play_start", {})
    time.sleep(20)
    script("GmcLoaderCheck.Start()")
    for _ in range(300):
        time.sleep(1)
        if text(script("GmcLoaderCheck.Status()")).startswith("done"):
            break
    print(text(script("GmcLoaderCheck.Status()"))[:300])

    with open(os.path.join(ROOT, "tests", "lua", "play", "compat.lua"), encoding="latin-1", newline="") as f:
        cs = translate_source(f.read(), CHUNK)
    work = os.path.join(tempfile.mkdtemp(prefix="gmc_play_"), "compat.csx")
    with open(work, "w", encoding="utf-8") as f:
        f.write(cs)
    print(cli("run_csharp", {"code": f'''
var r = Game.Scripting.LoadFile( "gmodcompat/tests/play_compat.csx", System.IO.File.ReadAllText( @"{work}" ) );
var ours = r.Diagnostics.Select( d => d.ToString() ).Where( d => d.Contains( "play_compat" ) ).ToList();
return ours.Count == 0 ? "loaded" : string.Join( " | ", ours );'''}))

    failed = 0
    for weapon in [None] + weapons:
        print("==", weapon or "no Lua weapon in hand")
        if weapon:
            print(equip(weapon))
            time.sleep(2)
        print(text(script("GmcProbe.SpawnNpcAhead( 120f )")))
        time.sleep(1)
        result = run()
        if "FAIL" not in result and "ok   " not in result:
            failed += 1
        for line in result.splitlines():
            if line.startswith("RELOAD\t"):
                _, cls, model, ok, took, dur = line.split("\t")
                want = lengths.get(model.lower(), [])
                good = ok == "true" and (any(abs(w - float(took)) < 0.02 for w in want) if want else abs(float(took) - 77) < 0.02)
                line = f"{'ok   ' if good else 'FAIL '}DefaultReload takes {float(took):.3f} s; the model's reload is {want or 'not in the table (ReloadTime used)'}"
            failed += line.startswith("FAIL")
            print(" ", line)
        time.sleep(1)
        ran = ran_command()
        good = ran == "true one|two three"
        failed += not good
        print("  " + ("ok   " if good else "FAIL ") + "ply:ConCommand reached the server's command: " + ran)
        print("  engine:", text(script("GmcCompatCheck.Engine()")))
    print("Lua errors:", text(script("GmcLoaderCheck.Errors( 3000 )")))
    print("FAILED" if failed else "PASSED", failed)
    return 1 if failed else 0


def call(expression):
    """script() with string arguments: the CLI wrapper can't carry quotes, so escape them for the inner script."""
    wrapper = ("var s = Game.Scripting.CreateScript( @\"return " + expression.replace('"', '""') + ";\" );"
               " return s.RunAndReturn<string>() ?? ( \"SCRIPT ERROR: \" + s.LastError );")
    path = os.path.join(tempfile.mkdtemp(prefix="gmc_call_"), "call.cs")
    with open(path, "w", encoding="utf-8") as f:
        f.write(wrapper)
    return text(cli("run_csharp", {"path": path}))


def equip(weapon):
    call(f'GmcSwepCheck.Give( "{weapon}" )')
    time.sleep(1)
    return call(f'GmcSwepCheck.Equip( "{weapon}" )')


def run():
    return call(f'GmcCompatCheck.Run( "{CHUNK}" )')


def ran_command():
    return call('GmcCompatCheck.Global( "COMPAT_RAN" )')


if __name__ == "__main__":
    sys.exit(main())
