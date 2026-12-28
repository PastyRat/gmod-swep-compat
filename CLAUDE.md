# GMod → s&box Sandbox compatibility layer

Runs GMod Lua addons and SWEPs inside Facepunch's official Sandbox, as an s&box **addon** (`sbox/gmod_compat`, type `sandbox.addon`, parent `facepunch.sandbox`). No fork of Sandbox.

Read `PROGRESS.md` (status, open problems), `PLAN.md` (phases) and `PHASE0_RESULTS.md` (measured findings) before big changes. `PLAN_v1_fork_or_library.md` is the abandoned first plan.

## How it works
1. **Python picker/packager** (`gmod_addon_picker.py`, `gmod_addons.py`, `gmod_common.py`) reads Workshop `.gma` files and translates every `.lua` to C# script (`.csx`) with `gmodcompat_translator/` (lexer → parser → scope → `emit_csharp.py`). Output goes to `<steam>\steamapps\common\sbox\data\facepunch\sandbox\gmodcompat\addons\<id>\` plus `addons.json` and `index.txt`.
2. **Loader** (`sbox/gmod_compat/Assets/gmodcompat/loader/Loader.csx`): `GmcDriver : Component`, spawned from a prefab/`.sent`, reads `index.txt`, joins the files of an addon into units (≤400,000 characters or 50 files) and calls `Game.Scripting.LoadFile` once per frame, then runs chunks in GMod order for about 8 ms per frame with per-file error isolation. Also drives per-frame work: timers, net pump, `Think`/`Tick` hooks, `Initialize`/`InitPostEntity`, player event hooks.
3. **Runtime** (`.../runtime/*.csx`): Lua semantics (`LuaTable`, `LuaOps`, `LuaEnv`, stdlib, `module`/`package`).
4. **API shim** (`.../api/*.csx`, Phase 4): `ApiMath` (Vector/Angle userdata), `ApiCore` (globals, timer, convars, stub libs), `ApiWorld` (entities, ents/player, net loopback, traces), `ApiConstants` (IN_*, MASK_*, ...), `ApiSight` (a held weapon's client-side instance, sights, scopes, `surface`/`draw`; ids 1000+), `ApiUtil` (JSON, KeyValues, geometry, surface names, model checks; ids 900-959, bones 960+ in `GmcPhys.BoneFn`), `ApiModel` (`ClientsideModel`, view-model parts, any sequence; ids 1207+), `ApiRender` (`render`/`cam`, scope pictures; ids 1200+), `ApiFx` (fires, explosions, Lua EFFECTs, particles, `HUDPaint`; ids 1100+), `ApiArc9` (ARC9's busiest functions in C#, only for the exact files it was written from: see "ARC9 speed" in `PROGRESS.md`).
5. **GMod base**: GMod's own pure-Lua files (`includes/extensions/*`, `includes/modules/hook|weapons|scripted_ents|...`) are translated from the user's install by `package_gmod_base` into pseudo-addon `gmod` (kind `base`). Nothing from GMod is copied into the repo.

## Paths
- `<steam>` below is the Steam library folder; `python -c "import gmod_common as g; print(g.find_sbox_dir(), g.find_paths())"` prints the real folders. Keep machine paths out of the repo (it is public).
- The project root is a git repo. Windows; use Git Bash or PowerShell.
- GMod: `<steam>\steamapps\common\GarrysMod`; s&box: `<steam>\steamapps\common\sbox`; Workshop: `<steam>\steamapps\workshop\content\4000`.
- Editor CLI: `<steam>\steamapps\common\sbox\bin\managed\sbox-cli.exe` (run from `sbox/gmod_compat`). Use the `sbox` skill / `sbox-cli --skill` for its commands. Handy: `--call call_tools '{"calls":[{"name":"play_start"}]}'`, `--call run_csharp`, `--call read_console '{"minimumLevel":"Warn","limit":N}'`.

## Breen (.csx) rules (verified, not guesses)
- Not supported: structs, abstract classes, own interfaces/generics, mutable static fields in static classes (only `const`/`static readonly`), reflection, `System.IO`/`Linq`, `goto`, `do/while`, `params`/`in`/`this` parameters, `[Event]`/`[ConCmd]`, `ISceneStartup`, awaiting `Task.Delay`/`GameTask`.
- A method reading another type's `const` is never compiled (~100× slower): use literals.
- Every `LoadFile` makes a new script generation: lambdas made earlier die and private fields on script Components reset. Keep all persistent state in class instances reached via `static readonly` (`GmcState.Box`, `GmcApi.State`, `GmcWorld.State`).
- Scene-event interfaces (`Global.IPlayerEvents` etc.) only reach **Components**, and only via **public implicit** methods.
- Type names must be unique across all `.csx` files (a duplicate `GmcFn` clashed with the checks; the native fn class is `GmcNative`).
- Also unavailable in scripts: `GetType()`, `object.ReferenceEquals` (use `==` on object), `Task.Result` (so no polling async loads: use synchronous `Model.Load` after the mount is up), properties in static classes (only methods, const and static readonly).
- **A `static readonly` state object can survive a script reload** if its shape didn't change, so a `Ready` flag in it hides edits: rebuild method tables on every `Install`. When a type seems stale (`SetMember 'X' is unavailable`), touch (append a newline to) the files involved to force a consistent generation.
- A prefab that references a script component caches `MissingComponent` if it was loaded before the script compiled; touch the `.prefab` to reload it.
- Protected engine members may still be blocked: `ImpactEffect` is "unavailable in this script module" even from a subclass; `ShootEffects`/`ShootBullet` work. `Source1.ViewModel.Mirrored` has no public setter.
- A holstered weapon's GameObject is disabled, so its `OnUpdate` stops: hide/holster in `OnDisabled`. `inv.SwitchWeapon( w, true )` on the active weapon holsters it.
- Computer-use `zoom` re-crops the last full screenshot, and the editor game view can look frozen in captures: verify effects from scene data, not pictures.
- Scripts that call `Game.Scripting.LoadFile` etc. and are checked via `sbox-cli run_csharp` can't contain `\"` in the argument text; add a method to a `checks/*.csx` class instead.
- `BaseCombatWeapon.GetReserveAmmo` is `protected` virtual (an override must keep that accessibility). `Clip1`, `ClipMaxSize`, `UsesAmmo`, `UsesClips`, `AutoReload` are settable from scripts.
- The Source mount's `Source1.ViewModel` public API: `OnDeploy`, `OnAttack`, `OnAlternateAttack(bool)`, `OnDryFire`, `OnReloadStart/OnIncrementalReload/OnReloadFinish/OnReloadCancel`, `OnSilencer(bool)`, `OnSecondaryWindup`, `OnSqueeze`, `OnThrow(string clip)` (plays a named clip; null = default throw), clip-name properties (`Fire`, `Reload`, `Pump`, ...). `PlaySequence` is internal. `TypeDescription.Members/Properties` are blocked in scripts; read the mount dll's metadata with a small `System.Reflection.Metadata` tool instead.
- `Player.IsGodMode` can't be set from scripts; `Player.Health` can.
- `Sound.Play( string )` only plays `.sound` event resources: a mount file path returns null. Wrap the file: `new SoundEvent { Sounds = { SoundFile.Load( "mount://gmod/sound/x.wav.vsnd" ) } }` (the `.wav.vsnd` form; without `.vsnd` it looks for `x.vsnd_c`). `ResourceLibrary` is unavailable in scripts.
- Breen compiles a method lazily on its first call and reports errors then, as a runtime exception (it surfaced as a Lua error at the calling line). In a `switch`, a pattern variable in an unbraced case shares the switch block scope ("Local 'o' conflicts"): brace every case. `out` arguments to fields (`out d.X`) are rejected ("A call with ref or out arguments needs value arguments whose types are known").
- `BaseInventoryItem.OnAdding( BaseInventoryComponent )` is overridable only as `protected override` ("An override must preserve its base method's accessibility").
- `Collision`/`CollisionStop` are unavailable types, so `ICollisionListener` can't be implemented. Contacts come from `Rigidbody.Touching` plus velocity jumps per `OnFixedUpdate` (`GmcPhys.Step`). `ITriggerListener` and `IPressable` do work.
- `LoadFile` reports `!Success` with **every** loaded addon's broken scripts (the installed s&storms addon always has one: `WireComponent`). Only count diagnostics containing `gmodcompat/`. Don't use a lambda right after `LoadFile`: its generation is already dead.
- Scene traces: `IgnoreDynamic()` does not skip NPCs; world-only traces use `.WithTag( "world" )`. A model's real mass is `model.Physics.Parts[i].Mass`; `Rigidbody.Mass` is otherwise guessed from volume.
- Breen stops at **128 nested script calls** with an error nothing can catch: walk nested data with a list, not recursion (`GmcJsonReader`, `GmcUtil.ToJson`).
- `static readonly` arrays (`EntStubs`, `NoopGlobals`, ...) keep their old contents across hot reloads: restart the editor after changing one.
- Drafts can be compiled offline in 5 s with a small csproj (net10.0, `DisableImplicitFrameworkReferences`, .NET 11's `System*.dll`, `Sandbox.*.dll`, `package.facepunch.sandbox.dll`, `package.local.source1.dll`). One error is expected there and fine in Breen: `LuaSwep.csx` `PrefabCollection is not null`.
- `LoadFile` runs only on the main thread and costs about 40 ms plus 85 ms per million characters, so join small files. Adding a file that declares a new class is fast; with many scripts loaded, a file with only statements, a changed file or `RemoveFile` takes about 3 s. The parallel `LoadFiles` replaces every named script, other addons' too.
- Breen's first-call compile time grows with method size, and a method isn't compiled in the middle of a loop: put loop bodies in small methods. `FileSystem.Data.ReadAllText` returns null for a missing file.
- AnimGraph2 ID hashes are MurmurHash2 (seed `0x31415926`) of the lower-case sequence name. `Source1.ViewModel.OnReloadStart` holds the last frame until finish/cancel and stretches clips to `ReloadTime` (0 = own speed).
- Breen accepts `[Sync( SyncFlags.FromHost )]`, `[Rpc.Owner( NetFlags.HostOnly )]` and `[Rpc.Broadcast( NetFlags.HostOnly )]` on script components.
- `Camera.AddPunch` is applied at render time: `Camera.WorldRotation` doesn't show it, a `camera_screenshot` does.
- Breen reports compile problems only in the editor console (`read_console`); grep it for `.csx` after every edit.
- `Painter`, `HudPainter`, `Camera.Hud` and `Sandbox.UI.PanelTransform` are unavailable in scripts, and so are overrides with `ref`/`out` parameters (`OnCameraMove`, `DrawHud( Painter )` can't be overridden; `OnCameraSetup` can). HUD drawing is UI panels under our own `ScreenPanel` (`Style.Set( "transform", "rotate( 5deg )" )` works).
- `Input.SetAction` in a script lasts one frame and components updated earlier in it miss it: tests use `GmcWeapons.State.TestDown/TestPressed/TestReleased`.
- `Model.Parts` is unavailable in scripts (`Model.BodyGroupCount` works) and `GetBodyGroup` throws for a group the model lacks. `Texture.Transparent` is white with alpha 0: additive materials show it.
- `PlayerInventory.ActiveWeapon` stays set to a destroyed weapon (non-null, invalid): always check `IsValid()`.
- **What keeps a method slow:** the engine interprets a method and compiles it in the background after 16 calls; interpreted code is 10-50x slower, and one refused construct keeps the **whole** method interpreted. Refused: reading another type's `const` or enum member (use `GmcK`'s `static readonly` fields); lambdas in the method; a struct method called directly on a property, field or call result (copy it to a local, or use `GmcCalls`); a large `switch` with named const labels (write `case 204 /*EntIsValid*/:`; `tests/test_ids.py` checks the numbers); a method call on a member of a pattern variable. Take the third measurement, not the first: early ones are interpreted.
- Shared Lua runs twice, for the client and the server instance: anything it stores on something both share (a player's fields) must stay apart (`LuaUserdata.Apart`), or the first run blocks the second.
- **What a call costs:** about 0.4-0.7 µs for any script method, in the same file or another, before it does anything; an engine function through `GmcApi.Dispatch` 5-20 µs. So fewer calls is what helps, not smaller ones. Tried and dropped: a helper object per field name in translated files (saves 0.3 µs on a hit, costs 0.7 on a miss).
- An engine function called hundreds of times a frame belongs in `GmcFast` (`ApiMath.csx`), next to its normal version: change both. Tables whose methods are cached are `Watched`; a new way of changing such a table must count `LuaOps.S.MethodEdits`.
- A constructor of a class with a script base class is never compiled (1.7 µs for a `LuaVec` against 0.4).
- `ModelRenderer.Materials`, `Material.Flags`, `MemberwiseClone`, `Source1.AnimationPlayer`, `ModelSequences` and `ModelClips` are unavailable. Material overrides work through `r.DeserializeImmediately( {"Materials":{"indexed":{"0":"path.vmat"}}} )`, only for materials with a path. `Model.BodyParts`, `GraphBuilder`, `Clip` and `Skeleton` work.
- A mount material is `mount://gmod/materials/<name>.vmt.vmat`. A script camera's render target holds gamma colours (`pow( c, 2.2 )` in a shader). Shaders need `[Blend( BlendMode.Alpha )]` and no `=>` methods.
- `GetAttachment`/`TryGetBoneTransform` give world places of the last posing, a frame behind an object that turns with the camera, and ignore the object's scale: use `GmcModels.PosedAt`.
- The editor grows with every reload (to about 25 GB, then OutOfMemoryException or a hang): restart it every few reloads. Keep `sbox-cli`'s stdin open (`tail -f /dev/null |`), or the editor closes.
- `camera_screenshot` is 1280x720 by default and stretches our HUD: pass the game view's `width`/`height` to judge a scope.
- Lua values: nil=null, bool=boxed `bool` (`LuaOps.True/False/Bool`), number=boxed double, string=one char per byte, `LuaTable`, `LuaFunction`, `LuaUserdata`.
- Emitted code never contains addon text as C#; identifiers are mangled and strings escaped.

## Tests (run from project root)
```
python -m unittest discover -s tests -p "test_*.py"     # 106 translator/packager/picker/mdl/id tests
python tests/emit_check.py /tmp/emit_out --every 20      # Roslyn compile of translated corpus
python tests/run_semantics.py                            # Lua semantics suites in the editor (needs editor open)
python tests/test_loader.py                              # end-to-end loader fixture (needs editor)
python tests/load_real.py <workshop ids...>              # real addons; set SHOW_ERRORS=1 for full errors
python tests/swep_sweep.py <workshop ids...>             # Phase 5: give/fire every SWEP, spawn entities, error histogram
python tests/run_semantics.py --dir tests/lua/api        # API semantics (vectors, hooks, timers, convars, JSON, util, console commands)
python tests/weapon_check.py [--restart]                 # the everyday weapon check: one weapon per type, about 3 minutes
python tests/compat_check.py [weapon classes]            # in play: health, bullets, reload time, view model, finding entities, commands
```
**Keep weapon tests short (the user's rule):** test one weapon of each type (assault rifle, pistol, shotgun, sniper, melee, rocket launcher, grenade) with `weapon_check.py`, not every weapon. `--only fire,sight` runs less, class names test just those (`type=class` says which type, so damage is tested too), `--section TEXT` picks from the addons with that text in their title, `--per-type N` more; `--all` (about 40 minutes) only when the user asks for it. `fire_sweep.py` samples the same way (`--all` for every weapon). Types come from hold and ammo types (`GmcSample` in `checks/Chk8_Sample.csx`).
`load_real.py` prints a histogram of missing names (Phase 4 measure); `swep_sweep.py` is the Phase 5 one.
Ammo: `game.GetAmmoID` is -1 for unknown types; GMod's 22 built-in types are registered in its order.
`load_real.py` and `fire_sweep.py` delete the packaged folders of the ids they are given: never pass an installed id, and don't kill them half-way (they put the installed list back at the end). `test_loader.py` swaps the installed list too: don't kill it (it takes about a minute); after a killed run, run it again and it puts the list back from `index.txt.before_test`/`addons.json.before_test`.
If `run_semantics.py` reports OutOfMemoryException the editor needs a restart (after hours of reloads). The API suite's `util` test fails on a second run in the same editor session (`TestAmmo` is registered by the first run; ammo ids outlive play): restart the editor. The editor log sometimes says a destroyed scene is "still referenced": probably our static state, not looked into.

## Status
Phases 0-4 are done; Phase 5 (SWEPs, scripted entities, spawn menu, multiplayer looks, ARC9) works but is still being verified in real play; Phase 6 (hardening, speed, STOOLs, drawing) is next.

**`PROGRESS.md` has the details: read the matching part before changing any of these** (`grep` it for the name):
- weapons, view models, animations, hold poses, icons, spawn menu (`LuaSwep.csx`, `GmcLooks`, `GmcSpawnMenu`)
- bullets, ammo HUD, input, sounds, entities and physics (`ApiWeapon`, `ApiSound`, `ApiPhys`, `LuaEnt.csx`)
- multiplayer: guests run no Lua, and how to test with a second client
- iron sights, scopes, zoom, `DrawHUD` (`ApiSight`; check: `GmcSightTester` in `checks/Chk7_Sight.csx`)
- load speed, the GMod mount link, `fire_sweep`/effect testers, results per addon
- ARC9 (attachments, scopes, what is left out), what is not done or untested, open bugs, last test results, published copy

## Conventions
- Nothing in `sbox/` may depend on one mod's names (the checks ship too): pass classes, models and plans as arguments, and keep mod-specific test data in `tests/`. The `specific-check` skill checks the recent changes for this, and `code-checker` checks the project for personal information (both in `.claude/skills/`). **Exception (the user's rule):** ARC9 is a large addon base, so lines specific to it are fine where a global fix isn't possible; make the fix global whenever it can be, and say in a comment why it isn't.
- "Unsupported" GMod APIs are an explicit stub list (logged once per addon), not a catch-all `__index`, which breaks the `X = X or {}` idiom. A catch-all is only for library tables addons don't extend.
- `sbox-cli --project .` closes the editor it opened after 600 s without requests: pass `--idle-timeout 86400` for long sessions.
- Any editor/launcher process you start, stop by its own PID when done (leftover `sbox-cli` editor and `tail -f /dev/null` helpers may be running).
- Keep the picker/translator free of GMod content; only read from the user's install at package time.

## Keeping this file current
When you finish a phase, or stop with work half-done or untested, update `PROGRESS.md` before ending the turn: what now works, what is untested, open problems, and what to do next. Also record any new Breen finding under the Breen rules here. Keep this file short: status, dates and test results go in `PROGRESS.md` (change the summary under **Status** only when the phase changes), long findings in `PHASE0_RESULTS.md`.

## Publishing
**Uploaded to the Steam Workshop** as item `3859265773`; the user exports it from the editor (what the published copy contains: `PROGRESS.md`). `gmod_compat.sbproj` mounts `gmod`; the `checks/` and `tests/` scripts ship too (code can't be excluded). `Org` is still `local`. The Python picker is a separate download, see `README.md`.
- **Not in the spawn menu of the real game?** Check `<sbox>/config/workshop-addons.json`: `facepunch.sandbox.<id>` = `false` means the user switched the addon off (main menu > Sandbox > Addons > tick); a missing entry means on. It applies the next time they host. Then the loader still has to be spawned once per game (Entities tab > GMod Compat); until then the slots are `Developer` entities, which the real game hides but the editor shows.
- Untested: whether the editor (which also loads enabled Workshop addons) gets duplicate script types when the published copy is enabled next to this project.

## graphify

This project has a knowledge graph at graphify-out/ with god nodes, community structure, and cross-file relationships.

Rules:
- When graphify-out/graph.json exists, use the graph before your first grep, search or source-file read for a codebase question, and put this rule in every subagent prompt that explores code. For a precise structural lookup, run a terse `file:line` command — `graphify def NAME`, `graphify callers NAME` / `graphify callees NAME` (add `--depth 3` for callers of callers), `graphify chain FROM TO`, `graphify importers FILE`, `graphify tests NAME`, or `graphify outline FILE`; `callers` already cross-checks with rg, so do not grep again to confirm. Use `graphify query "<question>"` for a broad question about how a feature spans files. Read raw files only for the lines these commands point to. Use `graphify path "<A>" "<B>"` for relationships and `graphify explain "<concept>"` for focused concepts. When the answer is under a Markdown heading, `graphify section "<heading>"` prints that section's text, so the .md need not be opened. These return a scoped subgraph, usually much smaller than GRAPH_REPORT.md or raw grep output.
- If graphify-out/wiki/index.md exists, use it for broad navigation instead of raw source browsing.
- Read graphify-out/GRAPH_REPORT.md only for broad architecture review or when query/path/explain do not surface enough context.
- After modifying code, run `graphify update .` to keep the graph current (AST-only, no API cost).
- A committed graphify-out/graph.json is rewritten whole on every build, so a large diff to it in a pull request is expected. Do not flag it as churn or suggest skipping the graph rebuild or its hooks.
