# Phase 0 results: what s&box allows (2026-12-18)

Tested in the s&box editor with probe scripts in `sbox/gmod_compat/Assets/gmodcompat/probe/`.

## Change from PLAN.md: no separate library project
This s&box build has no library packages ("Library packages no longer exist" in the engine docs). So there are only two places our code can live:

| | **A. Sandbox addon** (`sbox/gmod_compat`, made from the `sandbox.addon` template) | **B. Game (fork of Facepunch Sandbox, MIT)** |
|---|---|---|
| Code | `.csx` scripts inside `Assets/`, run by s&box's "Breen" script engine | Normal `Code/*.cs`, compiled C# (whitelisted) |
| Players | Use the official Sandbox and enable our addon | Launch our game instead of Sandbox |
| Maintenance | None: follows official Sandbox updates | We merge Facepunch's Sandbox updates into our copy |

## What Breen `.csx` scripts can and can't do (tested)

Works:
- classes, enums, `sealed`, `virtual`/`override`, static classes, closures/lambdas, custom exceptions with try/catch/finally
- `Dictionary`/`List`/`Stack` of host types and `object`, `Array.Resize`, `StringBuilder`, `Math`, `Convert.ToInt64(s, 16)`, invariant-culture number parsing, UTF-8 encoding, `DateTimeOffset`, bit operations, `Regex`
- subclassing `BaseSandboxWeapon` and `ToolMode` from the Sandbox gamemode
- `FileSystem.Data` read/write/find. For an addon this is **the parent game's** folder: `<steam>\steamapps\common\sbox\data\facepunch\sandbox\`
- compiling and running C# at runtime: `Game.Scripting.CreateScript("return 6 * 7;").RunAndReturn<int>()` → 42

Doesn't work:
- `struct` declarations ("put shared structs in host code")
- `abstract` classes, our own `interface`s, our own generic classes
- implementing generic interfaces with our own types (`IEquatable<OurType>`); calling `Equals`/`GetHashCode` overrides through a Dictionary key
- `GetType()`, reflection (`GetMethods`), `System.IO`, `Span<T>`, `stackalloc`
- `async void`: async methods must return `Task`
- mutable static fields in static classes (only `const` and `static readonly` are allowed; keep state in readonly collections or in component instances)
- **Loop guard:** a single call that runs more than 1,000,000 loop iterations without yielding is aborted, and `catch` can't stop it

Speed in the first probe (4 rounds only, which was too few for tier-up; see Benchmark 1 below for warmed-up numbers):
- bytecode-style dispatch loop: about 160k simple ops in ~350 ms (≈ 0.45M ops/s)
- boxed-double add loop: 200k iterations in ~130–190 ms
- `Dictionary<object,object>` with boxed doubles: 50k sets in ~65 ms
- fib(20) recursive: ~31–44 ms

## Other findings
- `FileSystem.Mounted.FileExists("models/weapons/w_pistol.mdl")` was **False**. GMod content is reached through the mount system under different paths. `MountUtility` / `MountSpawner` in Sandbox show how; this needs a look in Phase 3.
- The editor's first start took about 3 minutes (shader compile). Later starts are quicker.

## Benchmark 1: tier-up in play mode (2026-12-18)
One round of each benchmark per frame for 300 frames, in play mode (`sbox/gmod_compat/Assets/gmodcompat/bench/GmcBench.csx`). Times are ms per round:

| Benchmark | Round 1 | 10 | 50 | 300 | Speed-up |
|---|---|---|---|---|---|
| Dispatch loop, 80k ops | 301.9 | 141.0 | 2.7 | 2.4 | ~125× (≈ 30 ns/op, ≈ 33M ops/s) |
| Boxed double add, 100k | 130.1 | 65.4 | 17.5 | 17.6 | ~7× (≈ 175 ns/add) |
| `Dictionary<object,object>`, 20k sets | 35.3 | 22.0 | 6.0 | 6.0 | ~6× (≈ 300 ns/set) |
| fib(18), ~8k calls | 14.5 | 6.2 | 0.4 | 0.4 | ~36× (≈ 50 ns/call) |
| 50k small method calls | 36.3 | 19.2 | 2.6 | 2.5 | ~15× (≈ 50 ns/call) |
| Same boxed add, via `Game.Scripting.CreateScript` | 156.1 | 65.4 | 66.3 | 65.5 | ~2.4×: **never fully compiled** |

Then, from `run_csharp`, the same functions were loaded as a named script with `Game.Scripting.LoadFile("gmodcompat/rt_bench.csx", source)` and called 200 times:

| Benchmark | Round 1 | 2 | 200 |
|---|---|---|---|
| Boxed add, 100k | 77.9 | 17.2 | 18.0 |
| Dispatch, 80k ops | 158.8 | 2.4 | 2.6 |

What this shows:
- **Breen does compile hot code.** Script code in `.csx` files becomes much faster after warm-up: 10–50 rounds for asset scripts, 1–2 calls for code loaded with `LoadFile`.
- **Code loaded at runtime with `LoadFile` reaches the same speed.** Temporary scripts from `CreateScript` don't, so they should only be thin entry points, never hot code.
- **Boxing is still the expensive part** once compiled: about 175 ns per boxed add against about 30 ns per unboxed op. Avoiding boxing where types are known (numeric `for` loops, locals that only ever hold numbers) would matter.
- `LoadFile` on the host replicates `.csx` names to clients, except names ending in `.server.csx`. That matches GMod's realms: server-only Lua → `.server.csx`, shared/client Lua → `.csx`, so clients get them automatically. (Clients themselves can't call `LoadFile`.)
- The 1,000,000-iteration loop guard still applies to compiled code.
- Still unmeasured: compiled C# in a game project (benchmark 2), so the exact gap to option B is still an estimate. Normal compiled C# usually runs a loop like the dispatch one at about 1–3 ns/op, so warmed-up Breen is probably about 10–30× slower than compiled C#, not 100–1000×.

## What this means for the Lua VM
- **Option A (addon):** the workable design is to **translate GLua to C# script source and load it with `Game.Scripting.LoadFile`**. Breen then compiles it like any other script. Rough estimate from Benchmark 1: a few million Lua ops/s, with boxed numbers and `object`-keyed tables as the main cost. Long Lua loops still hit the 1M-iteration guard.
- **Option B (game fork):** the VM is ordinary compiled C# with structs and generics, as PLAN.md assumed. It's far faster, and the loop guard doesn't apply. The cost is shipping a separate game and merging Sandbox updates.

Recommendation (revised after Benchmark 1): **undecided until benchmark 2.** Tier-up makes option A far more viable than the first probe suggested. A is now roughly 2–10× slower than B is expected to be, not 100×. A's remaining costs are the restricted language, the loop guard and the work of translating Lua to C#. Running the same benchmarks as compiled C# in a game project would give B real numbers.

## Phase 0b: checks before building (2026-12-18)
Run in play mode in `sbox/gmod_compat`. Check scripts: `Assets/gmodcompat/checks/Chk*.csx`. They're kept as a re-runnable test, and their methods are called from `sbox-cli run_csharp` through `Game.Scripting.CreateScript("return GmcLoadCheck.X();")`.

| # | Check | Result |
|---|---|---|
| 1 | Loaded code calls `.csx` runtime types; runtime calls back into it | **Pass.** One catch: generated code must not use static method groups (`L_x.Main` as a delegate isn't supported); write `a => L_x.Main( a )` or use class instances (see the closure-lifetime row) |
| 2 | Load limits | **Pass.** 10 and 50 files of ~48 KB each all loaded, at a steady **~42 ms per 48 KB file** (2.4 MB in 2.1 s). Nothing was rejected. A 300-file pack would take ~13 s, so loading should be spread across frames |
| 3 | Top-level statements in loaded files run | **Pass.** They run when the file publishes |
| 4 | Script weapon derived from `BaseSandboxWeapon` | **Pass.** `PrimaryAttack`/`SecondaryAttack` overrides run through the engine's `FirePrimary()` path; `[Sync]` property, `SetNextPrimaryFire` and `OnStart` all work |
| 5 | Spawn-menu entries at runtime | **Pass, with a workaround.** `ScriptedEntity.Register()` and `ResourceLibrary` aren't available to scripts. Instead: ship a pool of slot resources (`gmodcompat/slots/weapon_NNN.sent`, `Developer: true` so unused ones are hidden), load them with `GameResource.Load<ScriptedEntity>()`, and set `Title`/`Category`/`Developer=false` at runtime. The spawn menu's own query then lists them. Sandbox gives weapons straight to the inventory and fires only `ISpawnEvents.OnSpawn` for them (not `OnPostSpawn`), so a listener cancels the spawn for GMod slots, calls `PlayerInventory.Pickup(prefab)` itself, and tags the new weapon with its Lua class. Tested with `GameManager.Spawn("entity:gmodcompat/slots/weapon_000.sent")`, the same call the menu makes |
| 6 | GMod content paths | **Pass.** The format is `mount://gmod/<original path>.<compiled ext>`, e.g. `mount://gmod/models/weapons/w_pistol.mdl.vmdl`, `mount://gmod/sound/weapons/pistol/pistol_fire2.wav.vsnd`, `mount://gmod/materials/x.vmt.vmat`. The `gmod` mount lists 158,557 resources (11,759 models), **including installed Workshop addon content** (e.g. M9K materials), so the picker may not need to link content at all. Mounted models reported `AnimationCount = 0`; view-model animation needs a look in Phase 5. Scripts can't read `MountInfo.IsInstalled` (it's `Available`/`Mounted`) |
| 7 | Error line numbers | **None available.** A runtime exception keeps only its message: `StackTrace` is unavailable and no line is reported. Even a file with a syntax error (`return 1 +;`) loaded with `Success=True`. So the translator must emit valid code and track Lua lines itself |
| 8 | Replication | **Pass.** With a second local client (`network_spawn_instance`), a host-loaded `*.csx` ran on the client (`IsHost=False`), and a `*.server.csx` ran only on the host. Side note: a *local, unpublished* addon's assets (the prefab) weren't on the client; published addons are downloaded |

### New constraint: lambdas die when anything else loads
Each `LoadFile` publishes a new script generation, and **every script lambda created before it becomes invalid** ("The script closure is no longer current"). This includes lambdas made by earlier generated files and lambdas made while a check was running. **Instances of script classes survive**: a `GmcFn` subclass created by file A kept working, and kept its field state, after file B loaded. Calling an entry point fresh through `CreateScript` after loading also works.

What this means for the translator:
- Each Lua function becomes a **small class** (`sealed class F_123 : LuaFunction`, overriding `Call`), with upvalues as fields or shared cell objects. **Never a C# lambda.**
- Each file registers an **instance** (`GmcRegistry.Files[path] = new L_file();`), not a delegate.
- Load everything first, then run. Also any engine-side callbacks (hooks, timers) must point at instances.
- Risk: if another addon publishes scripts mid-game, lambdas anywhere break. Ours won't, because we won't have any.

## Phase 2: the runtime in Breen (2026-12-18)

### More Breen rules found while bringing the runtime up
| Rule | Consequence |
|---|---|
| No `goto` at all ("goto, including goto case and goto default, is not supported") | The translator builds all control flow from `while (true)`, `for`, `break` and `continue` (see below) |
| No `do { } while` ("This syntax is not supported") | `repeat ... until` becomes `while (true) { body; if (cond) break; }` |
| A base-constructor argument must be a parameter or a literal | `LuaError : Exception` passes a literal and overrides `Message` |
| `object.ReferenceEquals` is unavailable | `a == b` on two `object`s is the reference comparison |
| If any member a method uses is unavailable, the whole method fails, even paths that never touch it (`DateTimeOffset.LocalDateTime` broke `os.clock`) | Keep risky API use in small separate methods |
| `static readonly` field values survive a type being reloaded | Classes whose constants can change get a content hash in their name (`K_<file>_<hash>`) |

### How Lua `goto` is translated (no C# goto)
In the corpus: 29 files use `goto`. That's 35 "continue"-style uses, 5 that jump out of a nested loop, and 27 forward jumps out of nested `if`s to a later label (VJ Base's AI).
- A label at the end of a loop body becomes the loop's `continue`.
- A forward jump wraps the statements from the goto's statement up to the label in a one-shot `while (true) { ...; break; }`, and the goto `break`s out of it.
- A backward jump wraps the statements after the label, and the goto `continue`s.
- A `break`, `continue` or goto that has to cross several C# loops sets `ex = code; break;`. Code after each loop hands the exit on, or acts on it if it's the target.
- Crossing jump ranges are rejected. There are none in the corpus.
All 17,368 corpus outputs still compile with Roslyn after the change.

### Semantics tests: 9/9 pass in s&box
`python tests/run_semantics.py` (needs the editor open on `sbox/gmod_compat`). It translates `tests/lua/semantics/*.lua`, loads the C# with `LoadFile`, runs each test in a fresh Lua state and compares print output with the `.expected` file. The suites are basics, strings and patterns, `string.format`, tables, metatables, closures and loops, errors (messages with `file:line:`, levels, `pcall`/`xpcall`, `debug.traceback`), GLua syntax, bit/math, and **GMod's own `string`/`table`/`math` extension files from the local GMod install, run on the runtime**. Expected outputs are written by hand from Lua 5.1/LuaJIT behaviour, because no reference Lua interpreter is installed. Known differences from GMod's messages: no variable names ("attempt to index a nil value (field 'x')", not "...local 'x'...").

### Speed of translated Lua (tests/lua/perf/bench.lua, 40 warm-up rounds, editor play mode)
| Workload | Per op |
|---|---|
| `x = x + i * 2 - 1` | ~2.0 µs |
| local function call | ~2.8 µs |
| array set+get | ~3.0 µs |
| field set+get | ~3.8 µs |
| method call `o:inc()` | ~10 µs |
| global library call `math.abs(x)` | ~10.7 µs |
| string concat | ~2.8 µs |

This is far too slow for heavy addons: a 1,000-op `Think` would cost ~3 ms. Probes found where the time goes. Breen compiles **typed** code well, but object-heavy code badly:
| Code (50k-iteration loop, after warm-up) | ns/iter |
|---|---|
| `double` locals only | **1** |
| boxed add with `a is double && b is double ? (object)((double)a + (double)b)` inline | 257 |
| same through a helper method | 410 |
| same with `is double x` patterns | 540 |
| `new object[] { 1.0 }` | 306 |
| trivial cross-file static call | ~150 |
| `LuaTable.RawGetStr` (dictionary lookup) | ~450 |
`try/catch` and `try/finally` cost nothing measurable.

**Direction for Phase 6:**
- type inference in the translator, so numbers stay `double` where provable (numeric for loops, locals only ever assigned numbers, arithmetic on them);
- fixed-arity call paths with no argument or return arrays;
- inline type checks instead of runtime helper calls on hot paths;
- caching global and field lookups.
The 1 ns result shows the ceiling is high once values aren't boxed.

## Speed work (2026-12-18)

### What Breen actually costs (micro-benchmarks, warmed up, 20k-iteration loops)
| Operation | ns |
|---|---|
| typed `double` arithmetic in a loop | ~1 |
| typed class locals, `==` on class refs, `double` fields | 0–5 |
| host calls (`Dictionary.TryGetValue`, `string.GetHashCode`, `string.Equals`) | 5–60 |
| inline `is` type test | ~20–40 |
| boxing a double / small-int cache hit | ~125 / ~22 |
| `object[]` index | ~150 |
| new object | ~190–270 |
| `==` on two `object`s | ~70–230 |
| any method call (typed args ~45, `object` args ~95, virtual ~90–120) | 45–120 |
| …a call into another **file** (loaded or asset, any class) | **+~100–200** |
| a small helper such as `IndexStr` as a call vs. the same code inline | ~390–530 vs ~135 |

**Breen rules found:**
- **A method that reads any other type's `const` is never compiled.** This includes .NET's own: `Math.PI`, `double.PositiveInfinity`, `long.MaxValue`, enum members (`MidpointRounding.ToEven`, `StringComparison.Ordinal`). Use literals, or cast the enum's number. One `Math.PI` kept `math.abs` at ~3,000 ns instead of ~470 ns. `LuaOps.MaxDepth` in the generated prologue kept *every* generated function interpreted.
- The call-cost unit is the **file**, not the class: calls between classes in one file cost the same as within a class. The hot runtime (core types, tables, operators) is therefore one file, `runtime/LuaRuntime.csx`.
- `??=`, `is false`, `is not null`, pattern variables in `?:`, and `out var` in conditions all work.
- The `sbox-cli --project` launcher closes the editor it owns after 600 s with no MCP requests. Use `--idle-timeout 86400`.

### What changed
- **Calling convention:** `LuaFunction.Invoke0..3( object… )` plus `InvokeN( object[] )`. Each returns the first result; extra results go in `LuaOps.S.Multi`, read with `LuaOps.All( result )` straight after the call. A generated function overrides the `Invoke` matching its parameter count (the others forward to it), so there are no argument or result arrays on the common path.
- **Call dispatch inline:** `( ( t = f ) is LuaFunction cf ? cf : LuaOps.Callable( t ) ).Invoke1( a )`; method calls use `LuaOps.MethodTarget( t = obj, "m" ).Invoke2( t, a )`.
- **Number type inference** (`gmodcompat_translator/numtypes.py`): locals that only ever hold numbers (and numeric-for variables) are C# `double`. Arithmetic, comparisons, `%`, `^` and numeric-for bounds on them are plain C#. Values are boxed only where an object is needed.
- **Mixed arithmetic** (one side a known number): the other side is tested with `is double` inline before falling back to `LuaOps.Add` etc.
- **Tables:** the hash part is `Dictionary<object, LuaSlot>` plus an insertion-ordered slot array. Constant-key access goes through `LuaOps.IndexStr` / `SetIndexStr`, and number keys through `IndexNum` / `SetIndexNum`.
- **Globals:** each function caches the `_G` slot per global name (`gs_N ??= env.G.SlotFor( "x" )`). `_G` is pinned so slots are never dropped.
- **Builtins:** allocation-free `Invoke1` / `Invoke2` fast paths for math functions, `type`, `tostring`, `tonumber` and `rawget`. Method lookups on strings (`("x"):upper()`) go straight to the string library.
- **Measured and rejected:** inlining constant-key field reads and writes into generated code. It made field access ~15% faster but generated code 1.5× bigger (load time), and method calls got slower.

### Result (tests/lua/perf/bench.lua, 40 warm-up rounds, editor)
| Workload | Before | After |
|---|---|---|
| `x = x + i * 2 - 1` (number locals) | ~2,000 ns | **~2 ns** |
| local function call | ~2,800 ns | **~670 ns** |
| array set+get | ~3,000 ns | ~1,200 ns |
| field set+get | ~3,800 ns | ~1,050 ns |
| method call `o:inc()` | ~10,000 ns | ~2,500 ns |
| library call `math.abs(x)` | ~10,700 ns | ~1,900 ns |
| string concat | ~2,800 ns | ~2,500 ns |

Everything still passes: 9/9 semantics suites in s&box, 55 unit tests, and the whole corpus (17,368 distinct files) compiles with Roslyn. Generated C# is now **4.3×** the Lua size, up from 3.1×, so load time is roughly 1.4× longer.

**What's left:** calls and table operations still cost ~0.7–2.5 µs, because Breen charges ~100–250 ns per method call and the runtime needs several per Lua operation. Further gains would come from fewer calls per operation (more specialised helpers) and from shrinking generated code for load time (shorter names).


## Speed work 2 (2026-12-24, for ARC9)

Measured in the editor on a held ARC9 weapon (one frame: about 3,600 field reads by constant name, 3,500 other lookups, 1,300 method lookups, 2,700 string joins, 1,450 engine calls):

| Operation | Before | After |
|---|---|---|
| `self.Field` / a field that isn't there | 1.4 / 5.1 µs | 0.8-1.4 / 1.2 |
| looking up an engine method on an entity | 3.9 | 1.2 |
| `IsValid( ent )` | 12 | 3.7 |
| `CurTime()`, `engine.TickCount()` | 3.2 | 0.8 |
| `self:GetOwner()`, `self:Clip1()` | 6.4, 4.7 | 2.7, 1.8 |
| `ply:IsNPC()`, `ply:EyeAngles()` | 10.6, 10 | 1.7, 5 |
| `Vector( x, y, z )` | 10 | 4.2 |

- **Not the cause:** the engine's 256 classes per call site (it forgets the oldest, and one frame stays below it), and interpreted code (the engine refuses none of ARC9's 518 functions).
- One call a frame costs about 20 µs more than the same call in a loop.
- Offline a call into the same file costs nearly as much as one into another file, unlike what "Speed work" above found.

## Phase 3: picker and loader (2026-12-18)

**What scripts can't do (all tested in play mode):** a `GameObjectSystem` subclass in a script is never created; `ISceneStartup` is unavailable; `[Event(...)]` is unavailable; `[ConCmd]` in a script isn't registered; `Task.Delay`, `Task.Yield` and `GameTask` can't be awaited in loaded scripts; top-level statements run when the file loads, but `Game.ActiveScene` is null then; `Global.I*Events` listeners only receive events if they are Components in the scene (`RunEvent` found no plain-class listener). `GameObjectSystem<T>` with an own generic base also fails. **What works:** a `Component` subclass in a script that's part of a prefab (spawned from a `.sent`) gets `OnStart`/`OnUpdate`. So the loader is that component.

**Component state:** private fields of a script Component are reset when scripts reload, and every `LoadFile` reloads. All loader progress therefore lives in `GmcState.Box` (a `static readonly` object).

**Packager output** (`<sbox>/data/facepunch/sandbox/gmodcompat/`): `addons.json` (full manifest), `index.txt` (tab-separated, what the loader reads, no JSON needed in scripts), `addons/<id>/<lua path>.csx` or `.server.csx` for server-realm files (server realm = `init.lua`, `sv_*`, `autorun/server`). Effects' `init.lua` is client. A weapon/entity folder with only `shared.lua` runs that file itself. Warnings (coroutines, `loadstring`, `setfenv`, `require`, binary modules, `ffi`, `sql`, `http`) are found by regex and shown in the picker.

**Measured:** packaging 615 files from 5 addons takes 2 s. Loading them in the editor took ~39 s wall time, but editor frames were 1 s each here, and the loader loads at most 200 KB per frame. All 615 compile with no Breen errors. 60 unit tests pass.


## Phase 4: core API (2026-12-18)

**Component events:** `Global.IPlayerEvents` / `IConnectionEvents` / `ISpawnEvents` listeners only reach **Components in the scene**, and the methods must be **public implicit implementations** (explicit interface implementations are never dispatched). A script Component receives `OnPlayerSpawned` / `OnPlayerJoined`.

**Rpc/Sync:** `[Rpc.Broadcast]` and `[Sync]` work on a script Component on the host. A remote client was not tested, so `net` is loopback between the host's server and client Lua states (values are passed typed, not bit-packed).

**`module()`:** `module("x", package.seeall)` at the top of a file switches the rest of that file to a view env whose `G` is the module table (the translator emits `env = LuaOps.ModuleEnv( env )`); `package.loaded`, `_NAME`, `_M`, `_PACKAGE` are set.

**Stubs:** unsupported functions are explicit lists, never a catch-all `__index` on tables addons extend (it breaks `X = X or {}`); a catch-all exists only on library tables addons don't extend (`surface`, `draw`, `render`, `vgui`, ...). Each called stub is recorded in `report.txt`.

**Breen traps hit this phase:** a name used by two script files (`GmcFn` in a test and the API) is an error; a static class may not hold a mutable static (state lives in `GmcApi.State`); a bad `Substring` in a static initializer path surfaced only as "Exception when calling Update" with no stack, so loader code is wrapped to log the exception type; a LINQ-heavy `BuildSteps` is fine, but anything that throws inside `NewEnv` stops the run at that line.

**Editor:** after hours of reloads the editor ran out of memory in Breen's lexer and had to be restarted; restart it if `run_semantics.py` reports an OutOfMemoryException.

**Not done / known gaps:** `OrderVectors`, bit widths in `net.Write*`, remote clients, SWEP behaviour (Phase 5), drawing (`surface`/`draw`: Phase 5 stubs).


## Phase 5: SWEPs and entities (2026-12-19)

**Mount paths:** a GMod model `models/x/y.mdl` is `mount://gmod/models/x/y.mdl.vmdl` (keep the `.mdl`); `...y.vmdl` without it is an error model. Sounds: `mount://gmod/sound/<path>.vsnd`. Workshop addon models (M9K) load from the same mount. Models loaded this way have **no animation sequences** (`AnimationCount` 0), so view-model animation is not possible; the bind pose is shown. `Model.Load` works synchronously once the mount is up (`Sandbox.Mounting.Directory.Mount( "gmod" )` is started in `GmcDriver.OnStart`); `Task.Result` is unavailable in scripts.

**Engine weapon pickup:** `PlayerInventory.Pickup` refuses a second weapon from the same prefab (treated as an ammo donation), so each Lua class gets its own `lua_swep_NNN.prefab`. `BaseCombatWeapon.OnControl()` can be overridden to replace the engine's input loop. `ShootBullet( SceneTraceResult, damage, force )` applies damage and impact effects for a trace made by Lua.

**First person:** a model parented under the player is hidden from the player's own camera. The stand-in is a scene-root GameObject placed in front of `Scene.Camera` every frame.

**Lua side:** `weapons.Get( class )` (GMod's own code) returns the merged SWEP table; copying it into the weapon entity's Fields gives GMod's lookup order (instance fields, SWEP functions, then native methods). `weapon_base`, `sh_anim.lua` and `ai_translations.lua` come from `gamemodes/base/entities/weapons` and need ~530 `ACT_*` names (collected from GMod and the Workshop corpus into `api/ApiActs.csx`).

**Sweep results (first full run):** M9K (36 SWEPs) 36 instantiate / 35 fire; 7 other addons, 128 SWEPs (the prefab cap) 128 / 127; 7 scripted entities spawn with models. Remaining errors are base-class files and things like `self.Owner.NextReload` set in Deploy.

**Not verified:** real mouse input, damage on targets, remote clients, view punch, sound scripts, STOOLs, client-side drawing.
