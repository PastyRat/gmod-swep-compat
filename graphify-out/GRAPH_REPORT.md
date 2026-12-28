# Graph Report - gmodcompat  (2026-12-28)

## Corpus Check
- 129 files · ~192,486 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 2143 file(s) not represented in the graph (top: .meta 1073, .sent 901, .prefab 134)
- WARNING: 2143 of 2274 files seen (94%) have no supported extractor and are missing from this graph entirely. It may look complete while representing only part of the codebase.

## Summary
- 2617 nodes · 8548 edges · 142 communities (70 shown, 72 thin omitted)
- Extraction: 89% EXTRACTED · 11% INFERRED · 0% AMBIGUOUS · INFERRED: 945 edges (avg confidence: 0.85)
- Token cost: 217,235 input · 0 output

## Graph Freshness
- Built from commit: `6f140944`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Clientside Models and Skeletons
- Player
- gmod_addons.py
- find_paths
- Map Picker and GMA Files
- emit_check.py
- LuaSwep Weapon Component
- Weapon and Player API
- GmcSight.Update
- Lua Lexer and Parser
- LuaTable.RawSet
- Scope Resolver and Parser Tests
- Compile-Check LuaOps Stub
- GmcRender
- Vector3
- Lua Operators Runtime
- LuaTable Core
- World, Traces and Net
- Vector and Angle Types
- Lua Standard Library
- GmcArc9
- GmcBox
- Effects and Particles
- GmcNative
- GmcProbe
- test_translator.py
- Spawn Menu Slots and Icons
- Weapon Looks and View Models
- Picker Unit Tests
- LuaError
- C# Emitter Tests
- LuaOps.Call0
- GmcBench
- MDL Sequence Reader
- Resolver
- LuaTable.RawGetStr
- Map Picker Window
- gmod_common.py
- GmcLoaderCheck
- GmcSwep.Inst
- FunctionEmitter
- Node
- GmcFast Engine Calls
- LuaStringLib.Dispatch
- Bones and Physics Objects
- JSON and KeyValues Utilities
- LuaFunction
- GmcRender.RenderFn
- mount_link
- is_num
- ARC9 Comparison Checks
- GmcHookRun
- Phase 0 Feature Probes
- GmcRender.GlobalFn
- Language Probe
- test_ids.py
- Addon Picker Window
- FoldersDialog
- Lua Chunks and Registry
- JSON Reader
- Old Picker Notice
- GMod Compat for s&box Sandbox (user README)
- Sight Tester
- LoadFile Checks
- Expression and Call Emission
- Compile-Check LuaFunction Stub
- compat_check.py
- Compile-Check Chunk Stub
- Loader.csx
- Component
- Map Addon Record
- code-checker/SKILL.md
- Sound API and Model Events
- LuaUserdata
- GmcDraw
- Profiler Hooks
- Number and Error Formatting
- Check Registry
- emit_csharp.py
- Metatable Tests
- Success Conditions and Scanner
- Client State Probes
- Emitter Goto Plans
- Compile-Check Env and Table Stub
- LuaSwep.csx
- GmcFx.Tracer
- GmcIsValidFn
- specific-check/SKILL.md
- Engine Probe
- Virtual Method Probe
- Interface Probe
- Closure and Loop Tests
- Probe Value Kinds
- Performance Probe
- Abstract Class Probe
- Chk9_Calls.csx
- Classify
- Generic Class Probe
- Lua Benchmark
- Compile-Check Project
- GMod to s&box Sandbox compatibility layer
- Async Probe
- Hook and Timer Tests
- In-Play Compatibility Test
- Recursion Probe
- GmcActs

## God Nodes (most connected - your core abstractions)
1. `LuaTable` - 187 edges
2. `LuaEntity` - 143 edges
3. `LuaSwep` - 110 edges
4. `LuaEnv` - 107 edges
5. `LuaError` - 89 edges
6. `LuaOps` - 80 edges
7. `GmcModels` - 79 edges
8. `GmcNative` - 77 edges
9. `GmcSwepInst` - 73 edges
10. `LuaVec` - 67 edges

## Surprising Connections (you probably didn't know these)
- `Weapons tab sections per source addon` --references--> `GmcSpawnMenu`  [INFERRED]
  SUCCESSCOND.md → sbox/gmod_compat/Assets/gmodcompat/sandbox/LuaSwep.csx
- `Scope and iron sight effects and anims on right click` --references--> `GmcSightTester`  [INFERRED]
  SUCCESSCOND.md → sbox/gmod_compat/Assets/gmodcompat/checks/Chk7_Sight.csx
- `Packager output: addons.json, index.txt, translated files` --references--> `make_index()`  [INFERRED]
  PHASE0_RESULTS.md → gmod_addons.py
- `package_addon()` --uses--> `LuaSyntaxError`  [INFERRED]
  gmod_addons.py → gmodcompat_translator/lexer.py
- `Packager output: addons.json, index.txt, translated files` --references--> `package_addon()`  [INFERRED]
  PHASE0_RESULTS.md → gmod_addons.py

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Workshop addon to running Lua pipeline** — claude_picker_packager, claude_lua_to_csx_translation, claude_addon_loader, claude_lua_runtime, claude_api_shim [EXTRACTED 1.00]
- **End-user setup flow** — readme_workshop_subscribe, readme_addon_picker, readme_spawn_loader [EXTRACTED 1.00]
- **Breen performance constraints shaping fast paths** — claude_interpreted_method_slowness, claude_call_cost, progress_general_speed_fastpaths, progress_arc9_speed_natives [INFERRED 0.85]
- **Host-only Lua multiplayer design** — progress_guests_run_no_lua, progress_synced_weapon_looks, progress_guest_visual_gaps, progress_guest_testing_method [INFERRED 0.85]
- **Design forced by script reload generations** — phase0_results_lambda_invalidation, phase0_results_class_per_lua_function, phase0_results_loader_component [INFERRED 0.85]

## Communities (142 total, 72 thin omitted)

### Community 0 - "Clientside Models and Skeletons"
Cohesion: 0.07
Nodes (9): ARC9 weapon pack support, Mount model and material limitations, Scope pictures via second camera and lens shader, GmcCs, GmcLater, GmcModels, GmcModelState, GmcSkel (+1 more)

### Community 1 - "Player"
Cohesion: 0.05
Nodes (11): GmcReloadCheck, GmcInputCheck, GmcProbe, GmcSwepCheck, GmcEffectRun, GmcEffectTester, GmcEntWatch, GmcPhysCheck (+3 more)

### Community 2 - "gmod_addons.py"
Cohesion: 0.06
Nodes (32): work(), add_addons(), classify(), csx_name(), ensure_base(), glass_material(), hud_material(), icons_text() (+24 more)

### Community 3 - "find_paths"
Cohesion: 0.10
Nodes (23): Test suite (unit, emit, semantics, loader, compat), find_paths(), sandbox_data_dir(), First SWEP sweep results (M9K and others), main(), q(), main(), main() (+15 more)

### Community 4 - "Map Picker and GMA Files"
Cohesion: 0.05
Nodes (30): _ChunkReader, ensure_free_space(), GmaEntry, GmaInfo, human_size(), legacy_unpacked_size(), _lzma_chunks(), new_file() (+22 more)

### Community 5 - "emit_check.py"
Cohesion: 0.15
Nodes (9): main(), translate_file(), translate_source(), gma_lua_files(), gmod_lua_files(), main(), workshop_addons(), main() (+1 more)

### Community 6 - "LuaSwep Weapon Component"
Cohesion: 0.04
Nodes (32): LuaSwep, FirstPerson, HeldElsewhere, HiddenHudElements, LookAim, LookBob, LookCross, LookFlip (+24 more)

### Community 7 - "Weapon and Player API"
Cohesion: 0.09
Nodes (7): Ammo HUD mirrored into engine clip fields, GmcPunch, GmcSwepInst, GmcSwepState, GmcWeapons, Alive, GmcSwep

### Community 9 - "Lua Lexer and Parser"
Cohesion: 0.17
Nodes (4): Lexer, _parse_number(), Token, Parser

### Community 10 - "LuaTable.RawSet"
Cohesion: 0.10
Nodes (3): GmcNative, Name, LuaEnv

### Community 11 - "Scope Resolver and Parser Tests"
Cohesion: 0.08
Nodes (8): is_multi(), walk(), LuaSyntaxError, parse(), resolve(), check(), ParserTests, ScopeTests

### Community 13 - "GmcRender"
Cohesion: 0.15
Nodes (3): GmcRender, LuaMatrix, TypeName

### Community 14 - "Vector3"
Cohesion: 0.11
Nodes (6): Scripted entities and PhysObj emulation, GmcEntInst, GmcEnts, GmcEntState, LuaEnt, LuaClass

### Community 15 - "Lua Operators Runtime"
Cohesion: 0.07
Nodes (5): ARC9 speed measurements (engine calls and lookups), Method calls dominate Breen cost (file is the cost unit), Reading another type's const blocks compilation, LuaCallWrapper, LuaOps

### Community 16 - "LuaTable Core"
Cohesion: 0.14
Nodes (4): GmcBullet, GmcClasses, LuaSlot, LuaTable

### Community 17 - "World, Traces and Net"
Cohesion: 0.13
Nodes (4): Multiplayer: only the host needs the picker and runs addon code, GmcNetMsg, GmcWorld, GmcWorldState

### Community 18 - "Vector and Angle Types"
Cohesion: 0.11
Nodes (5): GmcMath, LuaAng, TypeName, LuaVec, TypeName

### Community 19 - "Lua Standard Library"
Cohesion: 0.19
Nodes (3): LuaBuiltin, Name, LuaStdlib

### Community 20 - "GmcArc9"
Cohesion: 0.09
Nodes (13): GmcArc9, GmcArcAtt, GmcArcFn, Line, Name, Source, GmcArcHits, GmcArcKey (+5 more)

### Community 21 - "GmcBox"
Cohesion: 0.12
Nodes (5): GmcBox, GmcClassStep, GmcDriver, GmcFileEntry, GmcRunStep

### Community 22 - "Effects and Particles"
Cohesion: 0.10
Nodes (5): GmcEngine, GmcFxState, GmcLuaEffect, GmcParticle, GmcPoint

### Community 23 - "GmcNative"
Cohesion: 0.12
Nodes (5): GmcApi, GmcApiState, GmcCommand, GmcEnvApi, GmcTimer

### Community 24 - "GmcProbe"
Cohesion: 0.10
Nodes (9): GmcAnimProbe, GmcAnimTimeline, GmcEntCheck, GmcFireRun, GmcFireTester, GmcLookCheck, GmcVmClip, GmcVmRun (+1 more)

### Community 25 - "test_translator.py"
Cohesion: 0.23
Nodes (3): tokenize(), LexerTests, values()

### Community 26 - "Spawn Menu Slots and Icons"
Cohesion: 0.15
Nodes (3): GmcFastState, GmcSample, GmcSpawnMenu

### Community 28 - "Picker Unit Tests"
Cohesion: 0.09
Nodes (8): put_in_place(), FailedUpdate, OneFails, quiet(), SameAddonTwice, SteamFolders, TempCase, Window

### Community 31 - "LuaOps.Call0"
Cohesion: 0.36
Nodes (3): GmcAdvanceFn, Name, LuaTestRunner

### Community 32 - "GmcBench"
Cohesion: 0.07
Nodes (6): Breen .csx language limits (measured), Breen tier-up of hot code, 1,000,000 loop iteration guard, GmcBench, GmcK, LuaMethodCache

### Community 33 - "MDL Sequence Reader"
Cohesion: 0.13
Nodes (12): Source mount Source1.ViewModel public API, _cstr(), _duration(), events_text(), has_all_sequences(), sequence_acts(), sequence_sounds(), _sequence_sounds() (+4 more)

### Community 34 - "Resolver"
Cohesion: 0.22
Nodes (4): FunctionInfo, Resolver, Scope, Variable

### Community 36 - "Map Picker Window"
Cohesion: 0.16
Nodes (5): load_settings(), save_settings(), App, done(), sbox_running()

### Community 37 - "gmod_common.py"
Cohesion: 0.08
Nodes (17): Python picker/packager pipeline, auto_detect_paths(), find_sbox_dir(), find_steam_path(), installed_app_dir(), _is_leftover(), _manifest(), steam_libraries() (+9 more)

### Community 41 - "Node"
Cohesion: 0.33
Nodes (3): Node, _node(), __init__()

### Community 43 - "LuaStringLib.Dispatch"
Cohesion: 0.21
Nodes (3): LuaGmatchIterator, Name, LuaStringLib

### Community 45 - "JSON and KeyValues Utilities"
Cohesion: 0.17
Nodes (3): GmcKeyValuesReader, GmcUtil, GmcUtilState

### Community 46 - "LuaFunction"
Cohesion: 0.08
Nodes (12): GmcNoopFn, Name, GmcRegisterFn, Name, GmcTableCopyFn, Name, GmcWeaponGetFn, Name (+4 more)

### Community 48 - "mount_link"
Cohesion: 0.16
Nodes (8): _is_our_link(), mount_link(), stale_link(), _stamp(), unlink_mount(), MountLinkTest, add(), download()

### Community 49 - "is_num"
Cohesion: 0.20
Nodes (4): infer(), is_num(), _sources(), NumberInferenceTests

### Community 52 - "Phase 0 Feature Probes"
Cohesion: 0.11
Nodes (6): GmcProbe, ProbeReflection, ProbeRegex, ProbeFile, ProbeTypeName, ProbeSpan

### Community 53 - "GmcRender.GlobalFn"
Cohesion: 0.23
Nodes (3): GmcCam, GmcRenderState, GmcTarget

### Community 54 - "Language Probe"
Cohesion: 0.20
Nodes (5): ProbeClosure, ProbeLanguage, ProbeLuaError, ProbeTable, ProbeValue

### Community 56 - "Addon Picker Window"
Cohesion: 0.17
Nodes (4): App, work(), main(), Release build of the picker with PyInstaller

### Community 57 - "FoldersDialog"
Cohesion: 0.17
Nodes (4): _has_workshop_items(), normalize_gmod_dir(), normalize_workshop_dir(), FoldersDialog

### Community 58 - "Lua Chunks and Registry"
Cohesion: 0.17
Nodes (7): Lua semantics runtime, Lua value representation in C#, LuaChunk, Source, LuaForIn, LuaRegistry, LuaShared

### Community 60 - "Old Picker Notice"
Cohesion: 0.21
Nodes (3): Old picker notice for outdated packaged addons, GmcPicker, GmcPickerState

### Community 61 - "GMod Compat for s&box Sandbox (user README)"
Cohesion: 0.14
Nodes (10): Addon loader (units, per-frame chunk execution), Breen (.csx) script compiler limitations, Scene events reach only Components via public implicit methods, User step: choose GMod addons in the picker (.exe or ZIP), GMod Compat for s&box Sandbox (user README), Known limits: 800 weapons, 100 entities, unsupported features, User step: spawn GMod Compat Loader once per game, Troubleshooting (report.txt, FACEPUNCH_ENGINE, missing models) (+2 more)

### Community 65 - "Compile-Check LuaFunction Stub"
Cohesion: 0.14
Nodes (4): LuaFunction, Line, Name, Source

### Community 66 - "compat_check.py"
Cohesion: 0.28
Nodes (7): call(), equip(), main(), ran_command(), reload_lengths(), run(), text()

### Community 67 - "Compile-Check Chunk Stub"
Cohesion: 0.15
Nodes (6): LuaCell, LuaChunk, Source, LuaForIn, LuaRegistry, LuaShared

### Community 68 - "Loader.csx"
Cohesion: 0.17
Nodes (7): GmcIncludeFn, Name, GmcLoadClock, GmcLoader, GmcLoaderConfig, GmcRequireFn, Name

### Community 69 - "Component"
Cohesion: 0.29
Nodes (3): GmcFakeInput, Action, Frames

### Community 71 - "code-checker/SKILL.md"
Cohesion: 0.33
Nodes (5): Method, Report, Scope, Severity, What to look for

### Community 72 - "Sound API and Model Events"
Cohesion: 0.15
Nodes (6): Sounds wrapped in runtime SoundEvent, GmcSeqSounds, GmcSound, GmcSoundDef, GmcSoundState, GmcVmActs

### Community 73 - "LuaUserdata"
Cohesion: 0.22
Nodes (3): GmcDt, LuaUserdata, TypeName

### Community 74 - "GmcDraw"
Cohesion: 0.12
Nodes (7): GMod API shim (.csx api/), GmcConstants, GmcDraw, GmcDrawState, GmcHudOp, GmcHudPanel, GmcMat

### Community 75 - "Profiler Hooks"
Cohesion: 0.29
Nodes (4): GmcProf, GmcProfData, GmcTimedFn, Name

### Community 77 - "Check Registry"
Cohesion: 0.24
Nodes (4): GmcCheck, GmcFn, GmcRegistry, GmcRuntimeProbe

### Community 78 - "emit_csharp.py"
Cohesion: 0.09
Nodes (11): cs_double(), cs_string(), file_key(), FileEmitter, Frame, LuaLoop, mangle(), own_nodes() (+3 more)

### Community 80 - "Metatable Tests"
Cohesion: 0.22
Nodes (3): V.__add(), V.new(), V.__unm()

### Community 81 - "Success Conditions and Scanner"
Cohesion: 0.29
Nodes (7): GMod content at mount://gmod/<path>.<compiled ext>, Mounted models report no animation sequences, Scope and iron sight effects and anims on right click, Task success conditions, Weapons animate with no animgraph2 errors, Non-melee weapons fire bullets or objects that damage or explode, Weapons tab sections per source addon

### Community 84 - "Compile-Check Env and Table Stub"
Cohesion: 0.33
Nodes (3): LuaEnv, LuaSlot, LuaTable

### Community 85 - "LuaSwep.csx"
Cohesion: 0.22
Nodes (6): Phase plan status (0-4 done, 5 in verification, 6 next), Testing with a local second client, Known gaps in guest visuals (fires, particles, attachments), Synced weapon looks applied on every machine, Not done: STOOLs, DrawWorldModel, SCK, client Lua for guests, GmcMenu

### Community 87 - "GmcIsValidFn"
Cohesion: 0.19
Nodes (4): GmcIsValidFn, Name, GmcTypeFn, Name

### Community 88 - "specific-check/SKILL.md"
Cohesion: 0.33
Nodes (5): Method, Report, Severity, What to look for, Which changes

### Community 89 - "Engine Probe"
Cohesion: 0.29
Nodes (3): ProbeEngine, ProbeSwep, ProbeToolMode

### Community 90 - "Virtual Method Probe"
Cohesion: 0.43
Nodes (3): ProbeVirtual, ProbeVirtualBase, ProbeVirtualDerived

### Community 91 - "Interface Probe"
Cohesion: 0.48
Nodes (3): IProbeCallable, ProbeCallable, ProbeInterface

### Community 94 - "Probe Value Kinds"
Cohesion: 0.33
Nodes (6): ProbeKind, Bool, Nil, Number, String, Table

### Community 96 - "Abstract Class Probe"
Cohesion: 0.53
Nodes (3): ProbeAbstract, ProbeAbstractBase, ProbeAbstractDerived

### Community 102 - "GMod to s&box Sandbox compatibility layer"
Cohesion: 0.50
Nodes (3): GMod to s&box Sandbox compatibility layer, Published Workshop copy (item 3859265773), User's real-game testing with friends

## Knowledge Gaps
- **95 isolated node(s):** `net10.0`, `Microsoft.NET.Sdk`, `TypeName`, `LuaClass`, `TypeName` (+90 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 527 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **72 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `LuaFunction` connect `LuaFunction` to `LuaTable.RawSet`, `Lua Operators Runtime`, `Lua Standard Library`, `GmcArc9`, `GmcBox`, `LuaError`, `LuaOps.Call0`, `GmcBench`, `LuaStringLib.Dispatch`, `ARC9 Comparison Checks`, `GmcHookRun`, `Lua Chunks and Registry`, `Loader.csx`, `LuaUserdata`, `Profiler Hooks`, `emit_csharp.py`, `GmcIsValidFn`?**
  _High betweenness centrality (0.148) - this node is a cross-community bridge._
- **Are the 76 inferred relationships involving `LuaTable` (e.g. with `GmcArc9.Affectors()` and `GmcArc9.Bodygroups()`) actually correct?**
  _`LuaTable` has 76 INFERRED edges - model-reasoned connections that need verification._
- **What connects `net10.0`, `Microsoft.NET.Sdk`, `TypeName` to the rest of the system?**
  _95 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Clientside Models and Skeletons` be split into smaller, more focused modules?**
  _Cohesion score 0.0686641697877653 - nodes in this community are weakly interconnected._
- **Why does `Each Lua function is a small LuaFunction subclass` connect `emit_csharp.py` to `LuaFunction`?**
  _High betweenness centrality (0.131) - this node is a cross-community bridge._
- **Are the 7 inferred relationships involving `LuaEntity` (e.g. with `GmcModels.GlobalFn()` and `GmcClient.Of()`) actually correct?**
  _`LuaEntity` has 7 INFERRED edges - model-reasoned connections that need verification._
- **Should `Player` be split into smaller, more focused modules?**
  _Cohesion score 0.0528169014084507 - nodes in this community are weakly interconnected._