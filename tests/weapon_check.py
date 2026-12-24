"""
The everyday weapon check: one weapon of each type (assault rifle, pistol, shotgun, sniper, melee, rocket
launcher, grenade) from the installed addons is fired, aimed, animated and shot at an NPC. Takes about
three minutes; every weapon (130 or so) takes about 40. It changes nothing in the list of installed addons.

    python tests/weapon_check.py                      one weapon of each type
    python tests/weapon_check.py --per-type 3         three of each
    python tests/weapon_check.py --only fire,sight    some of the checks: fire, sight, anim, damage, reload
    python tests/weapon_check.py m9k_acr m9k_m3       these weapons instead (damage is not checked: their type isn't known)
    python tests/weapon_check.py ar=m9k_acr           the same with its type, so damage is checked too
    python tests/weapon_check.py --section M9K        only from spawn menu sections with this in their name
    python tests/weapon_check.py --all                every weapon (not damage or reload)
    python tests/weapon_check.py --restart            in a new play session (needed after a script change)

Needs the editor open on sbox/gmod_compat. Exit code 1 if something looks wrong.
"""

import argparse
import os
import re
import sys
import time

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)
sys.path.insert(0, os.path.join(ROOT, "tests"))

from test_loader import cli, script  # noqa: E402

CHECKS = ("sight", "damage", "fire", "anim", "reload")
# Seconds to wait and distance to the NPC for each type; the button is held for 0.2 s.
DAMAGE = {"melee": (1, 50), "grenade": (5, 250), "rocket": (2.5, 500), "shotgun": (0.6, 150)}


def start_play():
    """Starts a new play session and waits until the addons are loaded; returns the loader's status."""
    cli("play_stop", {})
    time.sleep(2)
    cli("play_start", {})
    for _ in range(60):
        time.sleep(1)
        if "started" in script("GmcLoaderCheck.Start()"):
            break
    return wait("GmcLoaderCheck.Status()", lambda r: r.startswith("done"), 240)[:200]


def wait(report, done, seconds):
    end = time.time() + seconds
    r = script(report)
    while not done(r):
        if time.time() > end:
            sys.exit(f"{report} did not finish in {seconds} s:\n{r[:500]}")
        time.sleep(1)
        r = script(report)
    return r


def call(method, text):
    return script(f'{method}( \\"{text}\\" )')


def begin(method, text):
    """Starts a tester. Its last report stays readable, so a start that failed must not pass for a result."""
    answer = call(method, text)
    if not re.match(r"(testing|started) [1-9]", answer):
        sys.exit(f"{method} did not start: {answer[:300]}")


def fresh(classes):
    """Every check starts with new weapons: full magazines, and grenades that weren't thrown yet."""
    call("GmcSample.Take", ",".join(classes))
    time.sleep(0.5)
    for c in classes:
        call("GmcSwepCheck.Give", c)
    time.sleep(1.5)


def problems_fire(report, types):
    return [line for line in report.split("\n")[1:] if re.search(r"errs=[1-9]| calls=0 .*clips=\[\]", line)]      # some bases attack from Think


def problems_sight(report, types):
    bad = []
    for line in report.split("\n")[1:]:
        cls, _, rest = line.partition(": rest ")
        if not rest:
            continue
        parts = rest.split(" | ")
        held, after = parts[1], next((p for p in parts if p.startswith("after ")), "")      # clicks of a toggled sight come between
        if "ERRORS" in line or "MISSING" in line or "NaN" in line:
            bad.append(line)
        elif "fov=75.0" not in after or "hidden" in after:
            bad.append("doesn't return to normal: " + line)
        elif types.get(cls) == "sniper" and "fov=75.0" in held:
            bad.append("a sniper without zoom: " + line)
    return bad


def problems_anim(report, types):
    return [line for line in report.split("\n")[1:] if line and "@" not in line]      # no clip played at all


def problems_damage(report, types):
    bad = []
    for line in report.split("\n")[1:]:
        m = re.search(r"npc=([\d.]+)", line)                # "no npc": killed
        if "errs=0" not in line or (m and float(m.group(1)) >= 100):
            bad.append(line)
    return bad


def problems_reload(report, types):
    return [line for line in report.split("\n") if "NOTHING" in line]


def press_reload(cls):
    """Presses the reload key with two rounds missing and waits for the magazine to fill."""
    call("GmcSwepCheck.Equip", cls)
    time.sleep(2.5)
    spent = str(script("GmcReloadCheck.Spend()")).split()
    if not re.fullmatch(r"\d+", spent[0]):
        return f"{cls}: no magazine"
    call("GmcSightTester.Hold", "Reload")
    time.sleep(0.3)
    call("GmcSightTester.Hold", "")
    began = time.time()
    while time.time() - began < 10:
        now = script("GmcReloadCheck.Now()").strip()
        if re.fullmatch(r"\d+", now) and int(now) > int(spent[0]):
            return f"{cls}: {spent[0]} -> {now} of {spent[1]} after {time.time() - began:.1f} s"
        time.sleep(0.3)
    return f"{cls}: NOTHING loaded, still {now} of {spent[1]}"


def graph_errors():
    """The animation graph's complaints in the editor console (a clip or parameter it doesn't have)."""
    text = cli("read_console", {"minimumLevel": "Warn", "limit": 500})
    return [line for line in str(text).split("\n") if "animgraph2" in line.lower()]


def run(check, classes, types):
    names = ",".join(classes)
    limit = 60 + 20 * len(classes) if classes != [""] else 3600
    if check == "fire":
        begin("GmcFireTester.Start", names)
        return wait("GmcFireTester.Report()", lambda r: "| done" in r[:80], limit)
    if check == "sight":
        begin("GmcSightTester.Start", names)
        return wait("GmcSightTester.Report()", lambda r: r.startswith("done"), limit)
    if check == "anim":
        begin("GmcVmTester.Start", names)
        return wait("GmcVmTester.Report()", lambda r: r.startswith("done"), limit)
    if check == "reload":
        return "\n".join(press_reload(c) for c in classes)
    plan = []
    for c in classes:
        seconds, distance = DAMAGE.get(types[c], (0.6, 200))
        aim = types[c] in ("rocket", "sniper")      # some launchers only fire while aiming, and snipers miss from the hip
        plan.append(f"{c}:{3 if aim else 1}:{0.8 if types[c] == 'rocket' else 0.2}:{seconds}:{distance}")
    begin("GmcEffectTester.Start", " ".join(plan))
    return wait("GmcEffectTester.Report()", lambda r: r.startswith("done"), limit)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("classes", nargs="*")
    ap.add_argument("--per-type", type=int, default=1)
    ap.add_argument("--only", default=",".join(CHECKS))
    ap.add_argument("--section", default="")
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--restart", action="store_true")
    args = ap.parse_args(argv)
    checks = [c for c in CHECKS if c in args.only.split(",")]
    began = time.time()

    if args.restart or not script("GmcLoaderCheck.Status()").startswith("done"):
        print(start_play())
    types = {}
    if args.all:
        print(script("GmcSwepCheck.GiveAll()"))
        classes = [""]                                       # the testers' "every held weapon"
    elif args.classes:
        types = {c: t for t, _, c in (a.rpartition("=") for a in args.classes) if t}
        classes = [a.rpartition("=")[2] for a in args.classes]
    else:
        picked = script(f'GmcSample.GiveFrom( {args.per_type}, \\"{args.section}\\" )')
        if "=" not in picked:
            sys.exit("no weapons to test: " + picked[:300])
        types = {c: t for t, c in (p.split("=") for p in picked.split(","))}
        classes = list(types)
        print("  ".join(f"{t}: {c}" for c, t in types.items()))
    if not types or len(types) < len(classes):
        checks = [c for c in checks if c != "damage"]
    if args.all:
        checks = [c for c in checks if c != "reload"]
        time.sleep(4)

    failed = 0
    before = set(graph_errors())
    for check in checks:
        t0 = time.time()
        if not args.all:
            fresh(classes)
        report = run(check, classes, types)
        bad = globals()["problems_" + check](report, types)
        if not args.all:
            bad += [f"{c} is missing from the results" for c in classes if c not in report]
        failed += len(bad)
        print(f"{'FAIL' if bad else 'PASS'} {check} ({time.time() - t0:.0f} s)")
        for line in bad:
            print("    " + line[:300])
        if os.environ.get("SHOW_ALL"):
            print(report)
    graph = [line for line in graph_errors() if line not in before]
    failed += len(graph)
    for line in graph:
        print("FAIL console: " + line[:300])
    print(f"{failed} problem(s), {time.time() - began:.0f} s")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
