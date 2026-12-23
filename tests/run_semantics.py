"""
Semantics tests: translates tests/lua/semantics/*.lua, has the open s&box editor load the C#
with Game.Scripting.LoadFile, runs each chunk (LuaTestRunner.csx) and compares what it printed
with the matching .expected file.

    python tests/run_semantics.py            all tests
    python tests/run_semantics.py strings    one test
    python tests/run_semantics.py --dir tests/lua/other   another folder of NAME.lua + NAME.expected
    python tests/run_semantics.py --repeat 30 --dir tests/lua/perf   run each test 30 times, show the last

Needs the s&box editor open on sbox/gmod_compat (sbox-cli --project ...). s&box, and GMod for
"gmod:" requirements, are found through Steam; set FACEPUNCH_ENGINE to the s&box folder if that fails.
"""

import json
import os
import subprocess
import sys
import tempfile
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT)

from gmod_common import find_paths  # noqa: E402
from gmodcompat_translator.translate import translate_source  # noqa: E402
from test_loader import sbox_cli  # noqa: E402

TESTS = os.path.join(ROOT, "tests", "lua", "semantics")
PROJECT = os.path.join(ROOT, "sbox", "gmod_compat")


def main():
    args = sys.argv[1:]
    tests_dir = TESTS
    repeat = 1
    while args[:1] in (["--dir"], ["--repeat"]):
        if args[0] == "--dir":
            tests_dir = os.path.join(ROOT, args[1])
        else:
            repeat = int(args[1])
        args = args[2:]
    only = args
    names = sorted(f[:-4] for f in os.listdir(tests_dir) if f.endswith(".lua"))
    if only:
        names = [n for n in names if n in only]
    work = tempfile.mkdtemp(prefix="gmc_sem_")
    gmod = None         # the user's garrysmod folder, looked up only if a test requires a file from it
    chunks = {}         # test name -> "|"-joined chunk names to run in one Lua state, in order
    extra = {}          # file key -> chunk name, for --@require'd files
    for n in names:
        with open(os.path.join(tests_dir, n + ".lua"), "rb") as f:
            src = f.read().decode("latin-1")
        chain = []
        # "--@require PATH" lines run other files first, in the same Lua state. PATH is relative to
        # the project, or "gmod:PATH" for a file in the user's own GMod install (never copied here).
        for line in src.splitlines():
            if not line.startswith("--@require "):
                break
            req = line.split(" ", 1)[1].strip()
            if req.startswith("gmod:"):
                gmod = gmod or os.path.join(find_paths()[0], "garrysmod")
                path = os.path.join(gmod, req[5:])
                req_chunk = req[5:]
            else:
                path = os.path.join(ROOT, req)
                req_chunk = req
            key = "req_%08x" % zlib.crc32(req_chunk.encode())   # the same in every run: the editor keeps loaded files
            if key not in extra:
                with open(path, "rb") as f:
                    req_cs = translate_source(f.read().decode("latin-1"), req_chunk)
                with open(os.path.join(work, key + ".csx"), "w", encoding="utf-8") as f:
                    f.write(req_cs)
                extra[key] = req_chunk
            chain.append(req_chunk)
        chunk = f"tests/semantics/{n}.lua"
        cs = translate_source(src, chunk)
        with open(os.path.join(work, n + ".csx"), "w", encoding="utf-8") as f:
            f.write(cs)
        chunks[n] = "|".join(chain + [chunk])

    runner = "RunApiChain" if os.path.basename(tests_dir.rstrip("/\\")) == "api" else "RunChain"
    script = os.path.join(work, "run.cs")
    with open(script, "w", encoding="utf-8") as f:
        f.write(f"""
var folder = @"{work}";
var chunks = new Dictionary<string, string> {{ {", ".join(f'{{ "{n}", "{c}" }}' for n, c in chunks.items())} }};
var files = new List<string> {{ {", ".join(f'"{k}"' for k in list(extra) + list(chunks))} }};
var results = new Dictionary<string, string>();
foreach ( var key in files )
{{
	var text = System.IO.File.ReadAllText( System.IO.Path.Combine( folder, key + ".csx" ) );
	var r = Game.Scripting.LoadFile( "gmodcompat/tests/" + key + ".csx", text );
	// LoadFile also reports other addons' broken scripts: only ours count.
	var ours = r.Diagnostics.Select( d => d.ToString() ).Where( d => d.Contains( "gmodcompat/" ) ).ToList();
	if ( !r.Success && ours.Count > 0 )
		results[key] = "LOAD FAILED: " + string.Join( " | ", ours );
}}
// Load everything before running anything (each load would invalidate lambdas; we use none,
// but this also matches how the real loader works).
await Task.Yield();
foreach ( var pair in chunks )
{{
	if ( results.ContainsKey( pair.Key ) ) continue;
	var s = Game.Scripting.CreateScript( "return LuaTestRunner.{runner}( \\"" + pair.Value + "\\" );" );
	// --repeat N: run N times, one per frame (warms up Breen's compiler); keep the last output.
	for ( int i = 0; i < {repeat}; i++ )
	{{
		results[pair.Key] = s.RunAndReturn<string>() ?? ( "SCRIPT ERROR: " + s.LastError );
		await Task.Yield();
	}}
}}
System.IO.File.WriteAllText( System.IO.Path.Combine( folder, "results.json" ), Json.Serialize( results ) );
return "ok";
""")
    proc = subprocess.run([sbox_cli(), "--call", "run_csharp", json.dumps({"path": script})],
                          cwd=PROJECT, capture_output=True, text=True, encoding="utf-8", errors="replace")
    results_path = os.path.join(work, "results.json")
    if not os.path.exists(results_path):
        print("run failed:", proc.stdout, proc.stderr)
        return 2
    with open(results_path, encoding="utf-8") as f:
        results = json.load(f)

    failed = 0
    for n in names:
        with open(os.path.join(tests_dir, n + ".expected"), "rb") as f:
            expected = f.read().decode("latin-1").rstrip("\n")
        got = results.get(n, "(no result)")
        if got == expected:
            print(f"PASS {n}")
            continue
        failed += 1
        print(f"FAIL {n}")
        exp_lines, got_lines = expected.split("\n"), got.split("\n")
        for i in range(max(len(exp_lines), len(got_lines))):
            e = exp_lines[i] if i < len(exp_lines) else "<missing>"
            g = got_lines[i] if i < len(got_lines) else "<missing>"
            if e != g:
                print(f"   line {i + 1}\n     expected: {e!r}\n     got:      {g!r}")
    print(f"{len(names) - failed}/{len(names)} passed  (generated C# in {work})")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
