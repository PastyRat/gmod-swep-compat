"""
Loads real Workshop addons into the game with the loader and reports what happened.
Real addons call GMod's API (hook, Vector, SWEP...), which Phase 4 adds, so Lua errors are
expected; what this checks is that the translated C# loads and compiles in the game.

    python tests/load_real.py 126569806 128091208 ...
"""
import os, sys, time, shutil, tempfile
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)
sys.path.insert(0, os.path.join(ROOT, "tests"))
import gmod_addons
from gmod_common import sandbox_data_dir, find_paths
from test_loader import cli, script


def report(out):
    """Prints the run summary and a histogram of what the failing Lua files were missing."""
    import collections, re
    head, *errs = out.splitlines()
    print(head[:400])
    names = collections.Counter()
    other = collections.Counter()
    base = []
    for e in errs:
        m = re.search(r"\((global|field|method|upvalue|local) '([^']+)'\)", e)
        if e.startswith(("server lua/includes", "client lua/includes", "server lua/includes")):
            base.append(e[:230])
        elif m:
            names[m.group(1) + " " + m.group(2)] += 1
        else:
            other[re.sub(r"^\w+ \S+: \S+?:\d+: ", "", e)[:90]] += 1
    print(f"\n{len(base)} errors in GMod's own base files:")
    for b in base[:12]:
        print("  ", b)
    print("\nmost common missing names in addon code:")
    for k, v in names.most_common(25):
        print(f"{v:5} {k}")
    if os.environ.get("SHOW_ERRORS"):
        print("\nfull errors:")
        seen = set()
        for e in errs:
            key = re.sub(r"^\w+ ", "", e)[:60]
            if key not in seen:
                seen.add(key)
                print("  ", e[:420])
    print("\nother errors:")
    for k, v in other.most_common(12):
        print(f"{v:5} {k}")


def main(ids):
    data = sandbox_data_dir()
    root = gmod_addons.root_dir(data)
    saved = {}
    for name in ("index.txt", "addons.json"):
        p = os.path.join(root, name)
        if os.path.exists(p):
            saved[name] = open(p, "rb").read()
            os.remove(p)
    try:
        gmod, ws = find_paths()
        t0 = time.time()
        gmod_addons.add_addons(ids, ws, data, force=True, gmod_dir=gmod)
        print(f"packaged in {time.time() - t0:.1f}s")
        cli("play_stop", {})
        time.sleep(3)
        cli("play_start", {})
        time.sleep(25)
        script("GmcLoaderCheck.Start()")
        t0 = time.time()
        out = ""
        for _ in range(180):
            time.sleep(1)
            out = script("GmcLoaderCheck.Errors(5000)")
            if "phase=done" in out:
                break
        print(f"loader finished in about {time.time() - t0:.0f}s")
        report(out)
    finally:
        cli("play_stop", {})
        gmod_addons.remove_addons(ids, data, log=lambda *_: None)
        for name in ("index.txt", "addons.json"):
            p = os.path.join(root, name)
            if name in saved:
                open(p, "wb").write(saved[name])
            elif os.path.exists(p):
                os.remove(p)


if __name__ == "__main__":
    main(sys.argv[1:])
