# Graph Report - gmodcompat  (2026-12-28)

## Corpus Check
- 129 files · ~191,658 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 2146 file(s) not represented in the graph (top: .meta 1073, .sent 901, .prefab 134)
- WARNING: 2146 of 2277 files seen (94%) have no supported extractor and are missing from this graph entirely. It may look complete while representing only part of the codebase.

## Summary
- 2606 nodes · 8540 edges · 137 communities (64 shown, 73 thin omitted)
- Extraction: 89% EXTRACTED · 11% INFERRED · 0% AMBIGUOUS · INFERRED: 946 edges (avg confidence: 0.85)
- Token cost: 217,235 input · 0 output

## Graph Freshness
- Built from commit: `a8a3a723`
- Run `git rev-parse HEAD` and compare to check if the graph is stale.
- Run `graphify update .` after code changes (no API cost).

## Community Hubs (Navigation)
- Clientside Models and Skeletons
- Player
- gmod_addons.py
- find_paths
- Map Picker and GMA Files
- compat_check.py
- LuaSwep Weapon Component
- Weapon and Player API
- SWEP Instances and Sights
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
- Userdata Lookup and Benchmarks
- MDL Sequence Reader
- Resolver
- LuaOps.Call1
- Map Picker Window
- Lua Functions and Hook Dispatch
- Loader Limits and Checks
- GmcDriver
- FunctionEmitter
- ast.py
- GmcFast Engine Calls
- LuaStringLib.Dispatch
- Bones and Physics Objects
- JSON and KeyValues Utilities
- Weapon Class Registration
- Cached Engine Constants
- GmcEffectTester.OnUpdate
- is_num
- ARC9 Comparison Checks
- GmcHookRun
- Phase 0 Feature Probes
- GmcTableCopyFn
- Language Probe
- test_ids.py
- Addon Picker Window
- Weapon Sampling and Sound State
- Lua Chunks and Registry
- JSON Reader
- Old Picker Notice
- GMod Compat for s&box Sandbox (user README)
- Sight Tester
- LoadFile Checks
- Expression and Call Emission
- Compile-Check LuaFunction Stub
- Sandbox addon (.csx) vs game fork decision
- Compile-Check Chunk Stub
- GmcLoader.AddFileFunctions
- GmcNoopFn
- Map Addon Record
- View Model Tester
- Sound API and Model Events
- GmcModels.AddDt
- GMod API shim (.csx api/)
- Profiler Hooks
- Number and Error Formatting
- Check Registry
- emit_csharp.py
- Metatable Tests
- Success Conditions and Scanner
- Client State Probes
- Emitter Goto Plans
- Compile-Check Env and Table Stub
- Guests run no Lua (host-only Lua)
- Weapon Input Control
- Native IsValid
- Native Type Function
- Engine Probe
- Virtual Method Probe
- Interface Probe
- Closure and Loop Tests
- ARC9 C# replacements guarded by Lua SHA-1
- Probe Value Kinds
- Performance Probe
- Abstract Class Probe
- Generic Class Probe
- Lua Benchmark
- Compile-Check Project
- Async Probe
- Hook and Timer Tests
- In-Play Compatibility Test
- Recursion Probe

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
- `Packager output: addons.json, index.txt, translated files` --references--> `package_addon()`  [INFERRED]
  PHASE0_RESULTS.md → gmod_addons.py
- `net library is host-side loopback` --references--> `GmcWorld`  [INFERRED]
  PHASE0_RESULTS.md → sbox/gmod_compat/Assets/gmodcompat/api/ApiWorld.csx
- `Weapons tab sections per source addon` --references--> `GmcSpawnMenu`  [INFERRED]
  SUCCESSCOND.md → sbox/gmod_compat/Assets/gmodcompat/sandbox/LuaSwep.csx
- `Breen tier-up of hot code` --references--> `GmcBench`  [INFERRED]
  PHASE0_RESULTS.md → sbox/gmod_compat/Assets/gmodcompat/checks/Chk9_Bench.csx
- `Scope and iron sight effects and anims on right click` --references--> `GmcSightTester`  [INFERRED]
  SUCCESSCOND.md → sbox/gmod_compat/Assets/gmodcompat/checks/Chk7_Sight.csx

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Workshop addon to running Lua pipeline** — claude_picker_packager, claude_lua_to_csx_translation, claude_addon_loader, claude_lua_runtime, claude_api_shim [EXTRACTED 1.00]
- **End-user setup flow** — readme_workshop_subscribe, readme_addon_picker, readme_spawn_loader [EXTRACTED 1.00]
- **Breen performance constraints shaping fast paths** — claude_interpreted_method_slowness, claude_call_cost, progress_general_speed_fastpaths, progress_arc9_speed_natives [INFERRED 0.85]
- **Host-only Lua multiplayer design** — progress_guests_run_no_lua, progress_synced_weapon_looks, progress_guest_visual_gaps, progress_guest_testing_method [INFERRED 0.85]
- **Design forced by script reload generations** — phase0_results_lambda_invalidation, phase0_results_class_per_lua_function, phase0_results_loader_component [INFERRED 0.85]

## Communities (137 total, 73 thin omitted)

### Community 0 - "Clientside Models and Skeletons"
Cohesion: 0.08
Nodes (8): ARC9 weapon pack support, Mount model and material limitations, Scope pictures via second camera and lens shader, GmcCs, GmcLater, GmcModels, GmcModelState, GmcSkel

### Community 1 - "Player"
Cohesion: 0.10
Nodes (4): GmcReloadCheck, GmcInputCheck, GmcLuaProbe, GmcSwepCheck

### Community 2 - "gmod_addons.py"
Cohesion: 0.05
Nodes (34): work(), classify(), csx_name(), ensure_base(), is_current(), _is_our_link(), load_manifest(), make_index() (+26 more)

### Community 3 - "find_paths"
Cohesion: 0.09
Nodes (27): Test suite (unit, emit, semantics, loader, compat), work(), add_addons(), main(), remove_addons(), find_paths(), sandbox_data_dir(), First SWEP sweep results (M9K and others) (+19 more)

### Community 4 - "Map Picker and GMA Files"
Cohesion: 0.04
Nodes (42): auto_detect_paths(), _ChunkReader, ensure_free_space(), find_steam_path(), GmaEntry, GmaInfo, _has_workshop_items(), human_size() (+34 more)

### Community 5 - "compat_check.py"
Cohesion: 0.08
Nodes (19): LuaSyntaxError, main(), translate_source(), Lua semantics suites in the editor, call(), equip(), main(), ran_command() (+11 more)

### Community 6 - "LuaSwep Weapon Component"
Cohesion: 0.04
Nodes (32): LuaSwep, FirstPerson, HeldElsewhere, HiddenHudElements, LookAim, LookBob, LookCross, LookFlip (+24 more)

### Community 7 - "Weapon and Player API"
Cohesion: 0.10
Nodes (6): Ammo HUD mirrored into engine clip fields, GmcBullet, GmcPunch, GmcSwepState, GmcWeapons, GmcCompatCheck

### Community 8 - "SWEP Instances and Sights"
Cohesion: 0.13
Nodes (4): GmcClient, GmcSight, GmcSwepInst, GmcSwep

### Community 9 - "Lua Lexer and Parser"
Cohesion: 0.19
Nodes (3): Lexer, _parse_number(), Parser

### Community 10 - "LuaTable.RawSet"
Cohesion: 0.10
Nodes (3): GmcActs, LuaEnv, GMod ACT_* activity name list (~528 names)

### Community 11 - "Scope Resolver and Parser Tests"
Cohesion: 0.14
Nodes (5): parse(), resolve(), check(), ParserTests, ScopeTests

### Community 13 - "GmcRender"
Cohesion: 0.06
Nodes (14): GmcCam, GmcPic, GmcQuad, GmcRender, GmcRenderState, GmcTarget, LuaMatrix, TypeName (+6 more)

### Community 14 - "Vector3"
Cohesion: 0.08
Nodes (6): GmcCalls, GmcEntInst, GmcEnts, GmcEntState, LuaEnt, LuaClass

### Community 15 - "Lua Operators Runtime"
Cohesion: 0.07
Nodes (5): ARC9 speed measurements (engine calls and lookups), Method calls dominate Breen cost (file is the cost unit), Reading another type's const blocks compilation, LuaCallWrapper, LuaOps

### Community 16 - "LuaTable Core"
Cohesion: 0.13
Nodes (3): GmcClasses, LuaSlot, LuaTable

### Community 17 - "World, Traces and Net"
Cohesion: 0.10
Nodes (7): GmcNetMsg, GmcWorld, GmcWorldState, LuaEntity, Alive, TypeName, LuaCell

### Community 18 - "Vector and Angle Types"
Cohesion: 0.15
Nodes (5): GmcMath, LuaAng, TypeName, LuaVec, TypeName

### Community 19 - "Lua Standard Library"
Cohesion: 0.18
Nodes (3): LuaBuiltin, Name, LuaStdlib

### Community 20 - "GmcArc9"
Cohesion: 0.10
Nodes (11): GmcArc9, GmcArcAtt, GmcArcFn, Line, Name, Source, GmcArcHits, GmcArcKey (+3 more)

### Community 21 - "GmcBox"
Cohesion: 0.15
Nodes (8): GmcBox, GmcClassStep, GmcFileEntry, GmcLoadClock, GmcLoader, GmcLoaderConfig, GmcRunStep, GmcState

### Community 22 - "Effects and Particles"
Cohesion: 0.11
Nodes (5): GmcEngine, GmcFxState, GmcLuaEffect, GmcParticle, GmcPoint

### Community 23 - "GmcNative"
Cohesion: 0.10
Nodes (7): GmcApi, GmcApiState, GmcCommand, GmcEnvApi, GmcTimer, GmcNative, Name

### Community 24 - "GmcProbe"
Cohesion: 0.07
Nodes (10): GmcAnimProbe, GmcAnimTimeline, GmcEntCheck, GmcFakeInput, Action, Frames, GmcFireRun, GmcFireTester (+2 more)

### Community 25 - "test_translator.py"
Cohesion: 0.12
Nodes (4): Token, tokenize(), LexerTests, values()

### Community 27 - "Weapon Looks and View Models"
Cohesion: 0.10
Nodes (5): Source mount Source1.ViewModel public API, Synced weapon looks applied on every machine, SendWeaponAnim to mount clip mapping, GmcLook, GmcLooks

### Community 28 - "Picker Unit Tests"
Cohesion: 0.09
Nodes (9): put_in_place(), find_sbox_dir(), FailedUpdate, OneFails, quiet(), SameAddonTwice, SteamFolders, TempCase (+1 more)

### Community 31 - "LuaOps.Call0"
Cohesion: 0.18
Nodes (3): GmcAdvanceFn, Name, LuaTestRunner

### Community 33 - "MDL Sequence Reader"
Cohesion: 0.08
Nodes (17): glass_material(), hud_material(), icons_text(), is_view_model(), materials_text(), package_addon(), _cstr(), _duration() (+9 more)

### Community 34 - "Resolver"
Cohesion: 0.21
Nodes (4): FunctionInfo, Resolver, Scope, Variable

### Community 36 - "Map Picker Window"
Cohesion: 0.20
Nodes (3): App, done(), sbox_running()

### Community 37 - "Lua Functions and Hook Dispatch"
Cohesion: 0.25
Nodes (4): LuaFunction, Line, Name, Source

### Community 38 - "Loader Limits and Checks"
Cohesion: 0.13
Nodes (3): Addon loader (units, per-frame chunk execution), Breen (.csx) script compiler limitations, GmcLoaderCheck

### Community 39 - "GmcDriver"
Cohesion: 0.15
Nodes (3): Scene events reach only Components via public implicit methods, User step: spawn GMod Compat Loader once per game, GmcDriver

### Community 41 - "ast.py"
Cohesion: 0.18
Nodes (5): is_multi(), Node, _node(), __init__(), walk()

### Community 43 - "LuaStringLib.Dispatch"
Cohesion: 0.38
Nodes (3): LuaGmatchIterator, Name, LuaStringLib

### Community 45 - "JSON and KeyValues Utilities"
Cohesion: 0.17
Nodes (3): GmcKeyValuesReader, GmcUtil, GmcUtilState

### Community 46 - "Weapon Class Registration"
Cohesion: 0.20
Nodes (4): GmcRegisterFn, Name, GmcWeaponGetFn, Name

### Community 48 - "GmcEffectTester.OnUpdate"
Cohesion: 0.15
Nodes (5): Scripted entities and PhysObj emulation, GmcEffectRun, GmcEffectTester, GmcEntWatch, GmcPhysCheck

### Community 49 - "is_num"
Cohesion: 0.20
Nodes (4): infer(), is_num(), _sources(), NumberInferenceTests

### Community 52 - "Phase 0 Feature Probes"
Cohesion: 0.11
Nodes (6): GmcProbe, ProbeReflection, ProbeRegex, ProbeFile, ProbeTypeName, ProbeSpan

### Community 54 - "Language Probe"
Cohesion: 0.20
Nodes (5): ProbeClosure, ProbeLanguage, ProbeLuaError, ProbeTable, ProbeValue

### Community 56 - "Addon Picker Window"
Cohesion: 0.12
Nodes (9): GMod to s&box Sandbox compatibility layer, Python picker/packager pipeline, Published Workshop copy (item 3859265773), App, main(), Open: picker error text and missing-download removal, Picker fixes for addon list not updating, User's real-game testing with friends (+1 more)

### Community 57 - "Weapon Sampling and Sound State"
Cohesion: 0.21
Nodes (5): GmcSeqSounds, GmcSoundDef, GmcSoundState, GmcVmActs, GmcSample

### Community 58 - "Lua Chunks and Registry"
Cohesion: 0.11
Nodes (10): Lua semantics runtime, Lua value representation in C#, LuaChunk, Source, LuaForIn, LuaMethodCache, LuaRegistry, LuaShared (+2 more)

### Community 60 - "Old Picker Notice"
Cohesion: 0.24
Nodes (3): Old picker notice for outdated packaged addons, GmcPicker, GmcPickerState

### Community 61 - "GMod Compat for s&box Sandbox (user README)"
Cohesion: 0.22
Nodes (6): User step: choose GMod addons in the picker (.exe or ZIP), GMod Compat for s&box Sandbox (user README), Known limits: 800 weapons, 100 entities, unsupported features, Multiplayer: only the host needs the picker and runs addon code, Troubleshooting (report.txt, FACEPUNCH_ENGINE, missing models), User step: subscribe to GMod Compat and tick it in Sandbox > Addons

### Community 65 - "Compile-Check LuaFunction Stub"
Cohesion: 0.14
Nodes (4): LuaFunction, Line, Name, Source

### Community 66 - "Sandbox addon (.csx) vs game fork decision"
Cohesion: 0.33
Nodes (3): Breen .csx language limits (measured), Breen tier-up of hot code, 1,000,000 loop iteration guard

### Community 67 - "Compile-Check Chunk Stub"
Cohesion: 0.15
Nodes (6): LuaCell, LuaChunk, Source, LuaForIn, LuaRegistry, LuaShared

### Community 68 - "GmcLoader.AddFileFunctions"
Cohesion: 0.38
Nodes (4): GmcIncludeFn, Name, GmcRequireFn, Name

### Community 71 - "View Model Tester"
Cohesion: 0.29
Nodes (3): GmcVmClip, GmcVmRun, GmcVmTester

### Community 75 - "Profiler Hooks"
Cohesion: 0.30
Nodes (4): GmcProf, GmcProfData, GmcTimedFn, Name

### Community 77 - "Check Registry"
Cohesion: 0.24
Nodes (4): GmcCheck, GmcFn, GmcRegistry, GmcRuntimeProbe

### Community 78 - "emit_csharp.py"
Cohesion: 0.09
Nodes (12): cs_double(), cs_string(), file_key(), FileEmitter, Frame, LuaLoop, mangle(), own_nodes() (+4 more)

### Community 80 - "Metatable Tests"
Cohesion: 0.22
Nodes (3): V.__add(), V.new(), V.__unm()

### Community 81 - "Success Conditions and Scanner"
Cohesion: 0.17
Nodes (9): code-scanner agent (read-only), GMod content at mount://gmod/<path>.<compiled ext>, Mounted models report no animation sequences, Scope and iron sight effects and anims on right click, Task success conditions, Weapons animate with no animgraph2 errors, Non-melee weapons fire bullets or objects that damage or explode, Weapons tab sections per source addon (+1 more)

### Community 84 - "Compile-Check Env and Table Stub"
Cohesion: 0.33
Nodes (3): LuaEnv, LuaSlot, LuaTable

### Community 85 - "Guests run no Lua (host-only Lua)"
Cohesion: 0.14
Nodes (6): Phase plan status (0-4 done, 5 in verification, 6 next), Testing with a local second client, Known gaps in guest visuals (fires, particles, attachments), Spawn menu per-addon folders, names and icons, Not done: STOOLs, DrawWorldModel, SCK, client Lua for guests, GmcMenu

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

## Knowledge Gaps
- **94 isolated node(s):** `Action`, `Frames`, `Name`, `net10.0`, `Microsoft.NET.Sdk` (+89 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 516 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **73 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `LuaFunction` connect `Lua Functions and Hook Dispatch` to `Lua Operators Runtime`, `Lua Standard Library`, `GmcArc9`, `GmcBox`, `GmcNative`, `LuaError`, `LuaOps.Call0`, `Userdata Lookup and Benchmarks`, `LuaStringLib.Dispatch`, `Weapon Class Registration`, `ARC9 Comparison Checks`, `GmcHookRun`, `GmcTableCopyFn`, `Lua Chunks and Registry`, `GmcLoader.AddFileFunctions`, `GmcNoopFn`, `Profiler Hooks`, `emit_csharp.py`, `Native IsValid`, `Native Type Function`?**
  _High betweenness centrality (0.157) - this node is a cross-community bridge._
- **Are the 76 inferred relationships involving `LuaTable` (e.g. with `GmcArc9.Affectors()` and `GmcArc9.Bodygroups()`) actually correct?**
  _`LuaTable` has 76 INFERRED edges - model-reasoned connections that need verification._
- **What connects `Action`, `Frames`, `Name` to the rest of the system?**
  _94 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `Clientside Models and Skeletons` be split into smaller, more focused modules?**
  _Cohesion score 0.07563025210084033 - nodes in this community are weakly interconnected._
- **Why does `Each Lua function is a small LuaFunction subclass` connect `emit_csharp.py` to `Lua Functions and Hook Dispatch`?**
  _High betweenness centrality (0.144) - this node is a cross-community bridge._
- **Are the 7 inferred relationships involving `LuaEntity` (e.g. with `GmcModels.GlobalFn()` and `GmcClient.Of()`) actually correct?**
  _`LuaEntity` has 7 INFERRED edges - model-reasoned connections that need verification._
- **Should `Player` be split into smaller, more focused modules?**
  _Cohesion score 0.09898242368177614 - nodes in this community are weakly interconnected._