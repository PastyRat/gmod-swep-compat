//
// GMod's built-in (C++) API, as native functions: constructors, Vector/Angle methods, time, timers,
// convars, type checks, console output, and no-op stubs for things that only matter on a real GMod.
// Entities, traces and net live in ApiWorld.csx. Everything here is installed into a Lua state by
// GmcApi.Install( env ).
//
// Native functions are GmcNative instances dispatched on an id (no lambdas: they die when scripts load).
//

/// <summary>One running timer.</summary>
public sealed class GmcTimer
{
	public string Name;
	public double Delay, Next;
	public int Reps;          // 0 = forever
	public bool Paused;
	public double PausedLeft;
	public object Fn;
	public bool Dead;
	public bool Client = GmcWeapons.State.Client;     // started by a weapon's client side, and runs as it
}

/// <summary>Per-Lua-state API state (timers, convars, warnings).</summary>
public sealed class GmcEnvApi
{
	public readonly List<GmcTimer> Timers = new();
	public readonly Dictionary<string, GmcTimer> Named = new();
	public readonly Dictionary<string, LuaTable> ConVars = new( StringComparer.OrdinalIgnoreCase );      // Source console names ignore case
	public readonly HashSet<string> Warned = new();
	public readonly List<string> Unsupported = new();     // names of stubs that were called
	public int ThinkErrors;
}

/// <summary>A console command an addon asked for, waiting for the end of the frame.</summary>
public sealed class GmcCommand
{
	public LuaEnv Env;                 // the Lua state it is looked up in first
	public string Name;
	public readonly List<string> Args = new();
	public LuaEntity Player;           // who runs it; NULL for the server itself
}

public sealed class GmcApiState
{
	public int Calls;                 // of API functions, for Watch
	public double FrameFrom;          // when the frame's Lua began (Sys seconds)
	public float FrameAt = -1f;       // the game time of that frame
	public readonly List<GmcCommand> Commands = new();
	public readonly Dictionary<LuaEnv, GmcEnvApi> Envs = new();
	public bool MetaReady;
	public readonly Dictionary<string, LuaTable> RegisteredMetas = new();
	public readonly HashSet<string> LuaFiles = new();   // "weapons/x.lua" (lower case): the Lua files of the enabled addons, for file.Exists( p, "LUA" )
	public readonly HashSet<string> LuaDirs = new();
	public LuaTable ConVarMeta;
	public double Now;            // CurTime, updated by the driver each frame
	public double Delta = 0.015;
	public GmcEnvApi For( LuaEnv env )
	{
		var root = env.Root;
		if ( !Envs.TryGetValue( root, out var s ) ) { s = new GmcEnvApi(); Envs[root] = s; }
		return s;
	}
}

public static class GmcApi
{
	public static readonly LuaTable VecMeta = new LuaTable();
	public static readonly LuaTable AngMeta = new LuaTable();
	public static readonly LuaTable ColorMeta = new LuaTable();
	public static readonly LuaTable VecMethods = new LuaTable();
	public static readonly LuaTable AngMethods = new LuaTable();
	public static readonly LuaTable ColorMethods = new LuaTable();
	public static readonly GmcApiState State = new GmcApiState();
	public static readonly System.Diagnostics.Stopwatch Sys = System.Diagnostics.Stopwatch.StartNew();

	// ---- function ids ----------------------------------------------------------------------
	// Vector
	public const int VecNew = 1, VecIndex = 2, VecNewIndex = 3, VecAdd = 4, VecSub = 5, VecMul = 6, VecDiv = 7, VecUnm = 8,
		VecEq = 9, VecToString = 10, VecLength = 11, VecLengthSqr = 12, VecLength2D = 13, VecNormalize = 14, VecGetNormalized = 15,
		VecDot = 16, VecCross = 17, VecDistance = 18, VecDistToSqr = 19, VecSet = 20, VecZero = 21, VecIsZero = 22, VecAngle = 23,
		VecUnpack = 24, VecLerp = 25, VecAddM = 26, VecSubM = 27, VecMulM = 28, VecDivM = 29, VecRotate = 30, VecDot2D = 31,
		VecLengthSqr2D = 32, VecIsEqualTol = 33, VecWithinAABox = 34, VecSetUnpacked = 35, VecToColor = 36, VecDistance2D = 37;
	// Angle
	public const int AngNew = 50, AngIndex = 51, AngNewIndex = 52, AngAdd = 53, AngSub = 54, AngMul = 55, AngEq = 56, AngToString = 57,
		AngForward = 58, AngRight = 59, AngUp = 60, AngNormalize = 61, AngSet = 62, AngZero = 63, AngIsZero = 64, AngUnpack = 65,
		AngAddM = 66, AngSubM = 67, AngMulM = 68, AngRotateAroundAxis = 69, AngSetUnpacked = 70, AngUnm = 71;
	// Color
	public const int ColNew = 80, ColAlpha = 81, ColToString = 82, ColEq = 83, ColToVector = 84, ColUnpack = 85, ColSet = 86, ColToTable = 87;
	// Globals
	public const int LerpFn = 100, LerpVec = 101, LerpAng = 102, VecRand = 103, AngRand = 104, IsStringFn = 105, IsNumberFn = 106,
		IsBoolFn = 107, IsFunctionFn = 108, IsTableFn = 109, IsVectorFn = 110, IsAngleFn = 111, IsEntityFn = 112, IsColorFn = 113,
		CurTimeFn = 114, RealTimeFn = 115, SysTimeFn = 116, FrameTimeFn = 117, MsgFn = 118, MsgNFn = 119, ErrorNoHaltFn = 120,
		ErrorFn = 121, IsValidFn = 122, NoopFn = 123, StubFn = 124, ToVectorFn = 125, EngineTickInterval = 126, EngineTickCount = 127,
		TrueFn = 128, FalseFn = 129, ZeroFn = 130, EmptyStringFn = 131, MsgCFn = 132, TypeFn = 133, IsMatrixFn = 134, IsPanelFn = 135, FindMetaTableFn = 136, GetGamemodeFn = 137, StubIndexFn = 138, ReturnArg0 = 139, StubObjectFn = 140, RegisterMetaTableFn = 141, FileFindFn = 142, ConVarExistsFn = 143, OneFn = 144,
		PropObjectFn = 145, PropIndexFn = 146, PropGetFn = 147, PropSetFn = 148, PropAddFn = 149;
	// timer
	public const int TimerSimple = 150, TimerCreate = 151, TimerRemove = 152, TimerExists = 153, TimerAdjust = 154, TimerPause = 155,
		TimerUnPause = 156, TimerToggle = 157, TimerStart = 158, TimerStop = 159, TimerTimeLeft = 160, TimerRepsLeft = 161;
	// convars
	public const int ConVarCreate = 180, ConVarGet = 181, CvGetInt = 182, CvGetFloat = 183, CvGetBool = 184, CvGetString = 185,
		CvSetValue = 186, CvGetName = 187, CvGetDefault = 188, GetConVarNumber = 189, GetConVarString = 190,
		RunConsoleCommandFn = 191, ConsoleCommandFn = 192, PlayerConCommandFn = 193, CvRevert = 194;

	// ---- install ---------------------------------------------------------------------------

	static void F( LuaTable t, LuaEnv env, string name, int id ) => t.RawSet( name, new GmcNative( env, id, name ) );

	static LuaTable Lib( LuaEnv env, string name )
	{
		var g = env.G;
		if ( g.RawGetStr( name ) is LuaTable t ) return t;
		t = new LuaTable();
		g.RawSet( name, t );
		return t;
	}

	public static void BuildMetas( LuaEnv env )
	{
		if ( State.MetaReady ) return;
		State.MetaReady = true;
		string[] vecM = { "Length", "LengthSqr", "Length2D", "Normalize", "GetNormalized", "GetNormal", "Dot", "Cross", "Distance", "DistToSqr", "Set", "Zero",
			"IsZero", "Angle", "Unpack", "Lerp", "Add", "Sub", "Mul", "Div", "Rotate", "Dot2D", "Length2DSqr", "IsEqualTol", "WithinAABox", "SetUnpacked", "ToColor", "Distance2D" };
		int[] vecI = { VecLength, VecLengthSqr, VecLength2D, VecNormalize, VecGetNormalized, VecGetNormalized, VecDot, VecCross, VecDistance, VecDistToSqr, VecSet, VecZero,
			VecIsZero, VecAngle, VecUnpack, VecLerp, VecAddM, VecSubM, VecMulM, VecDivM, VecRotate, VecDot2D, VecLengthSqr2D, VecIsEqualTol, VecWithinAABox, VecSetUnpacked, VecToColor, VecDistance2D };
		for ( int i = 0; i < vecM.Length; i++ ) F( VecMethods, env, vecM[i], vecI[i] );
		F( VecMeta, env, "__index", VecIndex ); F( VecMeta, env, "__newindex", VecNewIndex ); F( VecMeta, env, "__add", VecAdd );
		F( VecMeta, env, "__sub", VecSub ); F( VecMeta, env, "__mul", VecMul ); F( VecMeta, env, "__div", VecDiv );
		F( VecMeta, env, "__unm", VecUnm ); F( VecMeta, env, "__eq", VecEq ); F( VecMeta, env, "__tostring", VecToString );
		VecMeta.RawSet( "MetaName", "Vector" );

		string[] angM = { "Forward", "Right", "Up", "Normalize", "Set", "Zero", "IsZero", "Unpack", "Add", "Sub", "Mul", "RotateAroundAxis", "SetUnpacked" };
		int[] angI = { AngForward, AngRight, AngUp, AngNormalize, AngSet, AngZero, AngIsZero, AngUnpack, AngAddM, AngSubM, AngMulM, AngRotateAroundAxis, AngSetUnpacked };
		for ( int i = 0; i < angM.Length; i++ ) F( AngMethods, env, angM[i], angI[i] );
		F( AngMeta, env, "__index", AngIndex ); F( AngMeta, env, "__newindex", AngNewIndex ); F( AngMeta, env, "__add", AngAdd );
		F( AngMeta, env, "__sub", AngSub ); F( AngMeta, env, "__mul", AngMul ); F( AngMeta, env, "__div", AngMul ); F( AngMeta, env, "__unm", AngUnm );
		F( AngMeta, env, "__eq", AngEq ); F( AngMeta, env, "__tostring", AngToString );
		AngMeta.RawSet( "MetaName", "Angle" );

		F( ColorMethods, env, "ToVector", ColToVector ); F( ColorMethods, env, "Unpack", ColUnpack ); F( ColorMethods, env, "Set", ColSet );
		F( ColorMethods, env, "ToTable", ColToTable );
		ColorMeta.RawSet( "__index", ColorMethods );
		F( ColorMeta, env, "__tostring", ColToString ); F( ColorMeta, env, "__eq", ColEq );
		ColorMeta.RawSet( "MetaName", "Color" );
	}

	/// <summary>Names the API accepts and ignores (they only affect a real GMod's downloads, sounds, UI...).</summary>
	static readonly string[] NoopGlobals = { "AddConsoleCommand", "AddWorkshop", "PrecacheParticleSystem", "PrecacheSentenceFile", "PrecacheSentenceGroup",
		"DeriveGamemode", "DebugInfo", "AddCSLuaFile", "AddonMaterial", "SetGlobalString", "SetGlobalInt", "SetGlobalFloat",
		"SetGlobalBool", "SetGlobalEntity", "SetGlobalVector", "SetGlobalAngle", "RegisterDermaMenuForClose", "DisableClipping", "DropEntityIfHeld" };

	/// <summary>Engine convars addons read: name=default.</summary>
	const string EngineConVars = "viewmodel_fov=54 fov_desired=75 sv_gravity=600 phys_timescale=1 host_timescale=1 sv_cheats=0 developer=0 sv_airaccelerate=10 sv_friction=8 "
		+ "sv_accelerate=10 sv_maxspeed=320 sv_infinite_aux_power=0 mp_friendlyfire=0 sv_alltalk=0 maxplayers=1 gmod_language=en cl_drawhud=1 hud_fastswitch=0 "
		+ "sbox_godmode=0 sbox_noclip=1 sbox_weapons=1 sbox_playershurtplayers=1 ai_disabled=0 ai_ignoreplayers=0 ai_serverragdolls=0 ai_keepragdolls=0 "
		+ "cl_showpos=0 mat_dxlevel=95 r_drawviewmodel=1 net_graph=0 fps_max=300 sv_tags= hostname=GModCompat host_framerate=0 "
		+ "physgun_maxrange=4096 physgun_wheelspeed=10 sv_defaultdeployspeed=4 sv_allowcslua=0";

	/// <summary>Reads the Lua file list of the enabled addons from index.txt (rebuilt on every Install).</summary>
	static void LoadLuaFiles()
	{
		State.LuaFiles.Clear(); State.LuaDirs.Clear();
		if ( !FileSystem.Data.FileExists( "gmodcompat/index.txt" ) ) return;
		var enabled = new HashSet<string>();
		foreach ( var line in FileSystem.Data.ReadAllText( "gmodcompat/index.txt" ).Split( '\n' ) )
		{
			var p = line.TrimEnd( '\r' ).Split( '\t' );
			if ( p.Length >= 3 && p[0] == "A" && p[2] == "1" ) enabled.Add( p[1] );
			else if ( p.Length >= 9 && p[0] == "F" && enabled.Contains( p[1] ) && p[8].StartsWith( "lua/" ) )
			{
				var rel = p[8].Substring( 4 ).ToLowerInvariant();
				State.LuaFiles.Add( rel );
				for ( int i = rel.LastIndexOf( '/' ); i > 0; i = rel.LastIndexOf( '/', i - 1 ) ) State.LuaDirs.Add( rel.Substring( 0, i ) );
			}
		}
	}

	/// <summary>file.Find( "dir/*.lua", "LUA" ): files and folders matching a single-'*' pattern.</summary>
	static object[] FindLua( string pattern )
	{
		var files = new LuaTable(); var dirs = new LuaTable();
		int slash = pattern.LastIndexOf( '/' );
		var dir = slash >= 0 ? pattern.Substring( 0, slash ) : "";
		var mask = slash >= 0 ? pattern.Substring( slash + 1 ) : pattern;
		int star = mask.IndexOf( '*' );
		var pre = star >= 0 ? mask.Substring( 0, star ) : mask;
		var post = star >= 0 ? mask.Substring( star + 1 ) : "";
		var seenDirs = new HashSet<string>();
		var names = new List<string>();
		foreach ( var fp in State.LuaFiles )
		{
			int ls = fp.LastIndexOf( '/' );
			var fdir = ls >= 0 ? fp.Substring( 0, ls ) : "";
			if ( fdir == dir ) names.Add( fp.Substring( ls + 1 ) );
		}
		foreach ( var d in State.LuaDirs )
		{
			int ls = d.LastIndexOf( '/' );
			var parent = ls >= 0 ? d.Substring( 0, ls ) : "";
			if ( parent == dir ) seenDirs.Add( d.Substring( ls + 1 ) );
		}
		names.Sort( string.CompareOrdinal );
		int fi = 1, di = 1;
		foreach ( var n in names )
			if ( n.Length >= pre.Length + post.Length && n.StartsWith( pre ) && n.EndsWith( post ) && ( star >= 0 || n == mask ) ) files.RawSet( (double)fi++, n );
		var dl = new List<string>( seenDirs ); dl.Sort( string.CompareOrdinal );
		foreach ( var n in dl )
			if ( n.Length >= pre.Length + post.Length && n.StartsWith( pre ) && n.EndsWith( post ) && ( star >= 0 || n == mask ) ) dirs.RawSet( (double)di++, n );
		return new object[] { files, dirs };
	}

	public static void Install( LuaEnv env )
	{
		for ( int i = 0; i < 6; i++ ) InstallPart( env, i );
	}

	/// <summary>Install in six parts (0-5, in this order), so the loader can give each its own frame.</summary>
	public static void InstallPart( LuaEnv env, int part )
	{
		if ( part == 0 ) { LoadLuaFiles(); BuildMetas( env ); }
		else if ( part == 1 ) InstallGlobals( env );
		else if ( part == 2 ) InstallLibs( env );
		else if ( part == 3 ) { GmcConstants.Install( env ); GmcActs.Install( env ); InstallConVars( env ); }
		else if ( part == 4 ) GmcWorld.Install( env );
		else if ( part == 5 ) { GmcSound.Install( env ); GmcModels.Install( env ); }
	}

	static void InstallGlobals( LuaEnv env )
	{
		var g = env.G;
		var api = State.For( env );
		F( g, env, "Vector", VecNew ); F( g, env, "Angle", AngNew ); F( g, env, "Color", ColNew ); F( g, env, "ColorAlpha", ColAlpha );
		F( g, env, "Lerp", LerpFn ); F( g, env, "LerpVector", LerpVec ); F( g, env, "LerpAngle", LerpAng );
		F( g, env, "VectorRand", VecRand ); F( g, env, "AngleRand", AngRand );
		F( g, env, "isstring", IsStringFn ); F( g, env, "isnumber", IsNumberFn ); F( g, env, "isbool", IsBoolFn );
		F( g, env, "isfunction", IsFunctionFn ); F( g, env, "istable", IsTableFn ); F( g, env, "isvector", IsVectorFn );
		F( g, env, "isangle", IsAngleFn ); F( g, env, "isentity", IsEntityFn ); F( g, env, "IsColor", IsColorFn );
		F( g, env, "ismatrix", IsMatrixFn ); F( g, env, "ispanel", IsPanelFn );
		F( g, env, "CurTime", CurTimeFn ); F( g, env, "RealTime", RealTimeFn ); F( g, env, "SysTime", SysTimeFn ); F( g, env, "FrameTime", FrameTimeFn );
		F( g, env, "Msg", MsgFn ); F( g, env, "MsgN", MsgNFn ); F( g, env, "MsgC", MsgCFn );
		F( g, env, "ErrorNoHalt", ErrorNoHaltFn ); F( g, env, "ErrorNoHaltWithStack", ErrorNoHaltFn ); F( g, env, "Error", ErrorFn );
		F( g, env, "IsValid", IsValidFn );
		F( g, env, "CreateConVar", ConVarCreate ); F( g, env, "CreateClientConVar", ConVarCreate ); F( g, env, "GetConVar", ConVarGet );
		F( g, env, "GetConVar_Internal", ConVarGet ); F( g, env, "GetConVarNumber", GetConVarNumber ); F( g, env, "GetConVarString", GetConVarString );
		F( g, env, "RunConsoleCommand", RunConsoleCommandFn );
		F( g, env, "type", TypeFn );
		foreach ( var n in NoopGlobals ) F( g, env, n, NoopFn );

		var timer = Lib( env, "timer" );
		F( timer, env, "Simple", TimerSimple ); F( timer, env, "Create", TimerCreate ); F( timer, env, "Remove", TimerRemove );
		F( timer, env, "Destroy", TimerRemove ); F( timer, env, "Exists", TimerExists ); F( timer, env, "Adjust", TimerAdjust );
		F( timer, env, "Pause", TimerPause ); F( timer, env, "UnPause", TimerUnPause ); F( timer, env, "Toggle", TimerToggle );
		F( timer, env, "Start", TimerStart ); F( timer, env, "Stop", TimerStop ); F( timer, env, "TimeLeft", TimerTimeLeft );
		F( timer, env, "RepsLeft", TimerRepsLeft );

		var engine = Lib( env, "engine" );
		F( engine, env, "TickInterval", EngineTickInterval ); F( engine, env, "TickCount", EngineTickCount );
		F( engine, env, "ActiveGamemode", EmptyStringFn );
		// No other Source games are mounted: IsMounted( "cstrike" ) etc. are false.
		F( engine, env, "GetGames", FileFindFn ); F( engine, env, "GetAddons", FileFindFn ); F( engine, env, "GetUserContent", FileFindFn );

		string[] libs = { "util", "resource", "sound", "game", "chat" };
		string[][] libNames = {
			new[] { "PrecacheSound", "PrecacheModel", "AddNetworkString", "PrecacheScene", "ScreenShake", "Decal", "DecalEx", "ParticleTracer", "ParticleTracerEx", "SpriteTrail", "ScreenShakeEx", "StartTrace", "GetSurfaceData" },
			new[] { "AddFile", "AddWorkshop", "AddSingleFile" },
			new[] { "Add", "AddSoundOverrides" },
			new[] { "AddParticles", "AddDecal", "AddAmmoType", "SetGlobalState", "SetGlobalCounter", "SetTimeScale", "CleanUpMap", "BuildAmmoTypes", "LoadNextMap", "RemoveRagdolls", "KickID", "StopSound" },
			new[] { "AddText", "PlaySound", "Close" } };
		for ( int li = 0; li < libs.Length; li++ )
			foreach ( var n in libNames[li] ) F( Lib( env, libs[li] ), env, n, NoopFn );
	}

	static void InstallLibs( LuaEnv env )
	{
		var g = env.G;
		F( Lib( env, "game" ), env, "ConsoleCommand", ConsoleCommandFn );
		F( Lib( env, "game" ), env, "SinglePlayer", FalseFn );
		F( Lib( env, "game" ), env, "IsDedicated", FalseFn );
		F( Lib( env, "game" ), env, "GetMap", EmptyStringFn );
		F( Lib( env, "game" ), env, "MaxPlayers", ZeroFn ); F( Lib( env, "game" ), env, "GetGlobalState", ZeroFn ); F( Lib( env, "game" ), env, "GetGlobalCounter", ZeroFn );
		F( Lib( env, "game" ), env, "GetAmmoID", ZeroFn ); F( Lib( env, "game" ), env, "GetAmmoMax", ZeroFn ); F( Lib( env, "game" ), env, "GetTimeScale", OneFn ); F( Lib( env, "game" ), env, "GetIPAddress", EmptyStringFn );

		F( g, env, "ConVarExists", ConVarExistsFn ); F( g, env, "FindMetaTable", FindMetaTableFn ); F( g, env, "RegisterMetaTable", RegisterMetaTableFn );
		F( g, env, "Sound", ReturnArg0 ); F( g, env, "Model", ReturnArg0 ); F( g, env, "EffectData", PropObjectFn );
		F( g, env, "ParticleEffect", StubFn ); F( g, env, "ParticleEffectAttach", StubFn ); F( g, env, "SafeRemoveEntity", StubFn );
		F( g, env, "DamageInfo", PropObjectFn ); F( g, env, "IsFirstTimePredicted", TrueFn ); F( g, env, "SafeRemoveEntityDelayed", StubFn );
		var gmod = Lib( env, "gmod" );
		F( gmod, env, "GetGamemode", GetGamemodeFn );
		var gm = new LuaTable();
		g.RawSet( "GAMEMODE", gm );
		g.RawSet( "GM", gm );
		foreach ( var n in StubLibs ) MakeStubLib( env, n );
		GmcDraw.Install( env );
		GmcRender.Install( env );
		var file = (LuaTable)g.RawGetStr( "file" );
		foreach ( var n in new[] { "Find", "Exists", "IsDir", "Read", "Size", "Time", "Write", "Append", "Delete", "CreateDir" } ) F( file, env, n, FileFindFn );
		F( Lib( env, "util" ), env, "Effect", StubFn );
	}

	static void InstallConVars( LuaEnv env )
	{
		foreach ( var pair in EngineConVars.Split( ' ' ) )
		{
			int eq = pair.IndexOf( '=' );
			var nm = pair.Substring( 0, eq );
			if ( !State.For( env ).ConVars.ContainsKey( nm ) ) State.For( env ).ConVars[nm] = MakeConVar( env, nm, pair.Substring( eq + 1 ) );
		}
		var system = Lib( env, "system" );
		F( system, env, "IsWindows", TrueFn ); F( system, env, "IsLinux", FalseFn ); F( system, env, "IsOSX", FalseFn );
		F( system, env, "HasFocus", TrueFn ); F( system, env, "IsWindowed", TrueFn );
	}

	/// <summary>Libraries addons call but that only matter on a real GMod (UI, drawing, sql, file...): every function is a logged no-op.</summary>
	static readonly string[] StubLibs = { "duplicator", "undo", "cleanup", "properties", "spawnmenu", "language", "killicon", "usermessage", "notification",
		"surface", "draw", "render", "cam", "vgui", "input", "gui", "halo", "derma", "sql", "effects", "cvars", "concommand", "file", "http", "steamworks",
		"system", "gamemode", "player_manager", "numpad", "widget", "cookie", "markup", "construct", "constraint", "saverestore", "debugoverlay", "physenv",
		"navmesh", "ai", "ai_schedule", "ai_task", "motionsensor", "menu", "team", "gameevent" };

	static void MakeStubLib( LuaEnv env, string name )
	{
		if ( env.G.RawGetStr( name ) is not null ) return;
		var t = new LuaTable();
		var meta = new LuaTable();
		meta.RawSet( "_lib", name );
		F( meta, env, "__index", StubIndexFn );
		t.Meta = meta;
		env.G.RawSet( name, t );
	}

	// ---- dispatch --------------------------------------------------------------------------

	static object[] R( object v ) => new object[] { v };

	/// <summary>GMod stops Lua that never comes back ("Infinite Loop Detected!"); without this the whole game would hang.</summary>
	public static void Watch()
	{
		State.Calls = 0;
		double now = Sys.Elapsed.TotalSeconds;
		// Lua can run before the loader has marked a new frame (after a script reload, for one).
		if ( Time.Now != State.FrameAt ) { State.FrameAt = Time.Now; State.FrameFrom = now; return; }
		if ( now - State.FrameFrom < 30 ) return;
		State.FrameFrom = now;
		throw new LuaError( "Infinite Loop Detected! (30 seconds in one frame)" );
	}

	/// <summary>An object whose every method is a logged no-op.</summary>
	public static LuaTable StubObject( GmcNative f )
	{
		var o = new LuaTable();
		var meta = new LuaTable();
		meta.RawSet( "_lib", f.FnName );
		meta.RawSet( "__index", new GmcNative( f.Env, StubIndexFn, "__index" ) );
		o.Meta = meta;
		return o;
	}

	/// <summary>An object (DamageInfo, EffectData) whose GetX/SetX/AddX methods read and write stored fields.</summary>
	public static LuaTable PropObject( LuaEnv env )
	{
		var o = new LuaTable();
		var meta = new LuaTable();
		meta.RawSet( "__index", new GmcNative( env, PropIndexFn, "__index" ) );
		o.Meta = meta;
		return o;
	}

	static object PropDefault( string name )
	{
		if ( name == "Attacker" || name == "Inflictor" || name == "Entity" || name == "Weapon" ) return GmcWorld.State.Null;
		if ( name == "Origin" || name == "Start" || name == "Normal" || name == "DamagePosition" || name == "DamageForce" || name == "ReportedPosition" )
			return new LuaVec( 0, 0, 0 );
		if ( name == "Angles" ) return new LuaAng( 0, 0, 0 );
		if ( name == "MaterialIndex" || name == "Color" ) return 0.0;
		return 0.0;
	}
	static object[] R( object a, object b, object c ) => new object[] { a, b, c };

	static bool Truthy( object v ) => !( v is null || ( v is bool b && !b ) );

	public static object[] Dispatch( GmcNative f, object[] a )
	{
		int id = f.Id;
		if ( id < 50 ) return VecFn( f, id, a );
		if ( id < 80 ) return AngFn( f, id, a );
		if ( id < 100 ) return ColFn( f, id, a );
		if ( id < 150 ) return GlobalFn( f, id, a );
		if ( id < 180 ) return TimerFn( f, id, a );
		if ( id < 200 ) return ConVarFn( f, id, a );
		return GmcWorld.Dispatch( f, id, a );
	}

	// ---- Vector ----------------------------------------------------------------------------

	static object[] VecFn( GmcNative f, int id, object[] a )
	{
		switch ( id )
		{
			case 1 /*VecNew*/:
			{
				if ( LuaOps.At( a, 0 ) is LuaVec c ) return R( c.Copy() );
				if ( LuaOps.At( a, 0 ) is string s )
				{
					var p = s.Split( ' ', GmcK.NoEmpty );
					return R( new LuaVec( GmcMath.ParseAt( p, 0 ), GmcMath.ParseAt( p, 1 ), GmcMath.ParseAt( p, 2 ) ) );
				}
				return R( new LuaVec( GmcMath.Num( a, 0 ), GmcMath.Num( a, 1 ), GmcMath.Num( a, 2 ) ) );
			}
			case 2 /*VecIndex*/:
			{
				var v = (LuaVec)a[0];
				var k = LuaOps.At( a, 1 );
				if ( k is string ks )
				{
					if ( ks == "x" ) return R( v.X );
					if ( ks == "y" ) return R( v.Y );
					if ( ks == "z" ) return R( v.Z );
					return R( VecMethods.RawGetStr( ks ) );
				}
				if ( k is double kd ) return R( kd == 1 ? v.X : kd == 2 ? v.Y : kd == 3 ? v.Z : null );
				return R( null );
			}
			case 3 /*VecNewIndex*/:
			{
				var v = (LuaVec)a[0];
				var k = LuaOps.At( a, 1 );
				double x = GmcMath.Num( a, 2 );
				if ( ( k is string ks && ks == "x" ) || ( k is double d1 && d1 == 1 ) ) v.X = x;
				else if ( ( k is string ks2 && ks2 == "y" ) || ( k is double d2 && d2 == 2 ) ) v.Y = x;
				else if ( ( k is string ks3 && ks3 == "z" ) || ( k is double d3 && d3 == 3 ) ) v.Z = x;
				else throw new LuaError( "attempt to set an unknown key on a Vector" );
				return LuaOps.Empty;
			}
			case 4 /*VecAdd*/: { var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); return R( new LuaVec( x.X + y.X, x.Y + y.Y, x.Z + y.Z ) ); }
			case 5 /*VecSub*/: { var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); return R( new LuaVec( x.X - y.X, x.Y - y.Y, x.Z - y.Z ) ); }
			case 6 /*VecMul*/:
			{
				if ( a[0] is LuaVec x )
				{
					if ( LuaOps.At( a, 1 ) is LuaVec y ) return R( new LuaVec( x.X * y.X, x.Y * y.Y, x.Z * y.Z ) );
					double n = GmcMath.Num( a, 1 );
					return R( new LuaVec( x.X * n, x.Y * n, x.Z * n ) );
				}
				var v = GmcMath.Vec( a, 1 );
				double m = GmcMath.Num( a, 0 );
				return R( new LuaVec( v.X * m, v.Y * m, v.Z * m ) );
			}
			case 7 /*VecDiv*/:
			{
				var x = GmcMath.Vec( a, 0 );
				if ( LuaOps.At( a, 1 ) is LuaVec y ) return R( new LuaVec( x.X / y.X, x.Y / y.Y, x.Z / y.Z ) );
				double n = GmcMath.Num( a, 1 );
				return R( new LuaVec( x.X / n, x.Y / n, x.Z / n ) );
			}
			case 8 /*VecUnm*/: { var x = GmcMath.Vec( a, 0 ); return R( new LuaVec( -x.X, -x.Y, -x.Z ) ); }
			case 9 /*VecEq*/:
			{
				var x = (LuaVec)a[0]; var y = (LuaVec)a[1];
				return R( LuaOps.Bool( x.X == y.X && x.Y == y.Y && x.Z == y.Z ) );
			}
			case 10 /*VecToString*/: { var x = GmcMath.Vec( a, 0 ); return R( GmcMath.F( x.X ) + " " + GmcMath.F( x.Y ) + " " + GmcMath.F( x.Z ) ); }
			case 11 /*VecLength*/: { var x = GmcMath.Vec( a, 0 ); return R( Math.Sqrt( x.X * x.X + x.Y * x.Y + x.Z * x.Z ) ); }
			case 12 /*VecLengthSqr*/: { var x = GmcMath.Vec( a, 0 ); return R( x.X * x.X + x.Y * x.Y + x.Z * x.Z ); }
			case 13 /*VecLength2D*/: { var x = GmcMath.Vec( a, 0 ); return R( Math.Sqrt( x.X * x.X + x.Y * x.Y ) ); }
			case 32 /*VecLengthSqr2D*/: { var x = GmcMath.Vec( a, 0 ); return R( x.X * x.X + x.Y * x.Y ); }
			case 14 /*VecNormalize*/:
			{
				var x = GmcMath.Vec( a, 0 );
				double l = Math.Sqrt( x.X * x.X + x.Y * x.Y + x.Z * x.Z );
				if ( l > 0 ) { x.X /= l; x.Y /= l; x.Z /= l; } else { x.X = 0; x.Y = 0; x.Z = 0; }
				return LuaOps.Empty;
			}
			case 15 /*VecGetNormalized*/:
			{
				var x = GmcMath.Vec( a, 0 );
				double l = Math.Sqrt( x.X * x.X + x.Y * x.Y + x.Z * x.Z );
				return R( l > 0 ? new LuaVec( x.X / l, x.Y / l, x.Z / l ) : new LuaVec( 0, 0, 0 ) );
			}
			case 16 /*VecDot*/: { var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); return R( x.X * y.X + x.Y * y.Y + x.Z * y.Z ); }
			case 31 /*VecDot2D*/: { var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); return R( x.X * y.X + x.Y * y.Y ); }
			case 17 /*VecCross*/:
			{
				var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 );
				return R( new LuaVec( x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X ) );
			}
			case 18 /*VecDistance*/:
			{
				var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 );
				double dx = x.X - y.X, dy = x.Y - y.Y, dz = x.Z - y.Z;
				return R( Math.Sqrt( dx * dx + dy * dy + dz * dz ) );
			}
			case 37 /*VecDistance2D*/:
			{
				var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 );
				double dx = x.X - y.X, dy = x.Y - y.Y;
				return R( Math.Sqrt( dx * dx + dy * dy ) );
			}
			case 19 /*VecDistToSqr*/:
			{
				var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 );
				double dx = x.X - y.X, dy = x.Y - y.Y, dz = x.Z - y.Z;
				return R( dx * dx + dy * dy + dz * dz );
			}
			case 20 /*VecSet*/: { var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); x.X = y.X; x.Y = y.Y; x.Z = y.Z; return LuaOps.Empty; }
			case 21 /*VecZero*/: { var x = GmcMath.Vec( a, 0 ); x.X = 0; x.Y = 0; x.Z = 0; return LuaOps.Empty; }
			case 22 /*VecIsZero*/: { var x = GmcMath.Vec( a, 0 ); return R( LuaOps.Bool( x.X == 0 && x.Y == 0 && x.Z == 0 ) ); }
			case 23 /*VecAngle*/: { var x = GmcMath.Vec( a, 0 ); return R( GmcMath.AngleOf( x.X, x.Y, x.Z ) ); }
			case 24 /*VecUnpack*/: { var x = GmcMath.Vec( a, 0 ); return new object[] { x.X, x.Y, x.Z }; }
			case 25 /*VecLerp*/:
			{
				double t = GmcMath.Num( a, 1 );
				var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 2 );
				return R( new LuaVec( x.X + ( y.X - x.X ) * t, x.Y + ( y.Y - x.Y ) * t, x.Z + ( y.Z - x.Z ) * t ) );
			}
			case 26 /*VecAddM*/: { var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); x.X += y.X; x.Y += y.Y; x.Z += y.Z; return LuaOps.Empty; }
			case 27 /*VecSubM*/: { var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); x.X -= y.X; x.Y -= y.Y; x.Z -= y.Z; return LuaOps.Empty; }
			case 28 /*VecMulM*/: { var x = GmcMath.Vec( a, 0 ); double n = GmcMath.Num( a, 1 ); x.X *= n; x.Y *= n; x.Z *= n; return LuaOps.Empty; }
			case 29 /*VecDivM*/: { var x = GmcMath.Vec( a, 0 ); double n = GmcMath.Num( a, 1 ); x.X /= n; x.Y /= n; x.Z /= n; return LuaOps.Empty; }
			case 30 /*VecRotate*/:
			{
				var x = GmcMath.Vec( a, 0 ); var an = GmcMath.Ang( a, 1 );
				GmcMath.Forward( an, out var fx, out var fy, out var fz );
				GmcMath.Right( an, out var rx, out var ry, out var rz );
				GmcMath.Up( an, out var ux, out var uy, out var uz );
				double nx = fx * x.X - rx * x.Y + ux * x.Z, ny = fy * x.X - ry * x.Y + uy * x.Z, nz = fz * x.X - rz * x.Y + uz * x.Z;
				x.X = nx; x.Y = ny; x.Z = nz;
				return LuaOps.Empty;
			}
			case 33 /*VecIsEqualTol*/:
			{
				var x = GmcMath.Vec( a, 0 ); var y = GmcMath.Vec( a, 1 ); double tol = GmcMath.Num( a, 2 );
				return R( LuaOps.Bool( Math.Abs( x.X - y.X ) <= tol && Math.Abs( x.Y - y.Y ) <= tol && Math.Abs( x.Z - y.Z ) <= tol ) );
			}
			case 34 /*VecWithinAABox*/:
			{
				var x = GmcMath.Vec( a, 0 ); var lo = GmcMath.Vec( a, 1 ); var hi = GmcMath.Vec( a, 2 );
				return R( LuaOps.Bool( x.X >= lo.X && x.X <= hi.X && x.Y >= lo.Y && x.Y <= hi.Y && x.Z >= lo.Z && x.Z <= hi.Z ) );
			}
			case 35 /*VecSetUnpacked*/: { var x = GmcMath.Vec( a, 0 ); x.X = GmcMath.Num( a, 1 ); x.Y = GmcMath.Num( a, 2 ); x.Z = GmcMath.Num( a, 3 ); return LuaOps.Empty; }
			case 36 /*VecToColor*/: { var x = GmcMath.Vec( a, 0 ); return R( GmcMath.NewColor( x.X * 255, x.Y * 255, x.Z * 255, 255 ) ); }
		}
		throw new LuaError( "unknown Vector function " + id );
	}

	// ---- Angle -----------------------------------------------------------------------------

	static object[] AngFn( GmcNative f, int id, object[] a )
	{
		switch ( id )
		{
			case 50 /*AngNew*/:
			{
				if ( LuaOps.At( a, 0 ) is LuaAng c ) return R( c.Copy() );
				return R( new LuaAng( GmcMath.Num( a, 0 ), GmcMath.Num( a, 1 ), GmcMath.Num( a, 2 ) ) );
			}
			case 51 /*AngIndex*/:
			{
				var v = (LuaAng)a[0];
				var k = LuaOps.At( a, 1 );
				if ( k is string ks )
				{
					if ( ks == "p" || ks == "pitch" || ks == "x" ) return R( v.P );
					if ( ks == "y" || ks == "yaw" ) return R( v.Y );
					if ( ks == "r" || ks == "roll" || ks == "z" ) return R( v.R );
					return R( AngMethods.RawGetStr( ks ) );
				}
				if ( k is double kd ) return R( kd == 1 ? v.P : kd == 2 ? v.Y : kd == 3 ? v.R : null );
				return R( null );
			}
			case 52 /*AngNewIndex*/:
			{
				var v = (LuaAng)a[0];
				var k = LuaOps.At( a, 1 );
				double x = GmcMath.Num( a, 2 );
				if ( k is string ks )
				{
					if ( ks == "p" || ks == "pitch" || ks == "x" ) { v.P = x; return LuaOps.Empty; }
					if ( ks == "y" || ks == "yaw" ) { v.Y = x; return LuaOps.Empty; }
					if ( ks == "r" || ks == "roll" || ks == "z" ) { v.R = x; return LuaOps.Empty; }
				}
				else if ( k is double kd )
				{
					if ( kd == 1 ) { v.P = x; return LuaOps.Empty; }
					if ( kd == 2 ) { v.Y = x; return LuaOps.Empty; }
					if ( kd == 3 ) { v.R = x; return LuaOps.Empty; }
				}
				throw new LuaError( "attempt to set an unknown key on an Angle" );
			}
			case 53 /*AngAdd*/: { var x = GmcMath.Ang( a, 0 ); var y = GmcMath.Ang( a, 1 ); return R( new LuaAng( x.P + y.P, x.Y + y.Y, x.R + y.R ) ); }
			case 54 /*AngSub*/: { var x = GmcMath.Ang( a, 0 ); var y = GmcMath.Ang( a, 1 ); return R( new LuaAng( x.P - y.P, x.Y - y.Y, x.R - y.R ) ); }
			case 55 /*AngMul*/:
			{
				if ( a[0] is LuaAng x ) { double n = GmcMath.Num( a, 1 ); if ( f.FnName == "__div" ) n = 1 / n; return R( new LuaAng( x.P * n, x.Y * n, x.R * n ) ); }
				var v = GmcMath.Ang( a, 1 ); double m = GmcMath.Num( a, 0 );
				return R( new LuaAng( v.P * m, v.Y * m, v.R * m ) );
			}
			case 71 /*AngUnm*/: { var x = GmcMath.Ang( a, 0 ); return R( new LuaAng( -x.P, -x.Y, -x.R ) ); }
			case 56 /*AngEq*/: { var x = (LuaAng)a[0]; var y = (LuaAng)a[1]; return R( LuaOps.Bool( x.P == y.P && x.Y == y.Y && x.R == y.R ) ); }
			case 57 /*AngToString*/: { var x = GmcMath.Ang( a, 0 ); return R( GmcMath.F( x.P ) + " " + GmcMath.F( x.Y ) + " " + GmcMath.F( x.R ) ); }
			case 58 /*AngForward*/: { GmcMath.Forward( GmcMath.Ang( a, 0 ), out var x, out var y, out var z ); return R( new LuaVec( x, y, z ) ); }
			case 59 /*AngRight*/: { GmcMath.Right( GmcMath.Ang( a, 0 ), out var x, out var y, out var z ); return R( new LuaVec( x, y, z ) ); }
			case 60 /*AngUp*/: { GmcMath.Up( GmcMath.Ang( a, 0 ), out var x, out var y, out var z ); return R( new LuaVec( x, y, z ) ); }
			case 61 /*AngNormalize*/: { var x = GmcMath.Ang( a, 0 ); x.P = GmcMath.NormAngle( x.P ); x.Y = GmcMath.NormAngle( x.Y ); x.R = GmcMath.NormAngle( x.R ); return LuaOps.Empty; }
			case 62 /*AngSet*/: { var x = GmcMath.Ang( a, 0 ); var y = GmcMath.Ang( a, 1 ); x.P = y.P; x.Y = y.Y; x.R = y.R; return LuaOps.Empty; }
			case 63 /*AngZero*/: { var x = GmcMath.Ang( a, 0 ); x.P = 0; x.Y = 0; x.R = 0; return LuaOps.Empty; }
			case 64 /*AngIsZero*/: { var x = GmcMath.Ang( a, 0 ); return R( LuaOps.Bool( x.P == 0 && x.Y == 0 && x.R == 0 ) ); }
			case 65 /*AngUnpack*/: { var x = GmcMath.Ang( a, 0 ); return new object[] { x.P, x.Y, x.R }; }
			case 66 /*AngAddM*/: { var x = GmcMath.Ang( a, 0 ); var y = GmcMath.Ang( a, 1 ); x.P += y.P; x.Y += y.Y; x.R += y.R; return LuaOps.Empty; }
			case 67 /*AngSubM*/: { var x = GmcMath.Ang( a, 0 ); var y = GmcMath.Ang( a, 1 ); x.P -= y.P; x.Y -= y.Y; x.R -= y.R; return LuaOps.Empty; }
			case 68 /*AngMulM*/: { var x = GmcMath.Ang( a, 0 ); double n = GmcMath.Num( a, 1 ); x.P *= n; x.Y *= n; x.R *= n; return LuaOps.Empty; }
			case 70 /*AngSetUnpacked*/: { var x = GmcMath.Ang( a, 0 ); x.P = GmcMath.Num( a, 1 ); x.Y = GmcMath.Num( a, 2 ); x.R = GmcMath.Num( a, 3 ); return LuaOps.Empty; }
			case 69 /*AngRotateAroundAxis*/:
			{
				GmcMath.Rotate( GmcMath.Ang( a, 0 ), GmcMath.Vec( a, 1 ), GmcMath.Num( a, 2 ) );
				return LuaOps.Empty;
			}
		}
		throw new LuaError( "unknown Angle function " + id );
	}

	// ---- Color -----------------------------------------------------------------------------

	static double Chan( LuaTable t, string k, double def ) => t.RawGetStr( k ) is double d ? d : def;

	static object[] ColFn( GmcNative f, int id, object[] a )
	{
		switch ( id )
		{
			case 80 /*ColNew*/:
			{
				if ( LuaOps.At( a, 0 ) is LuaTable t )
					return R( GmcMath.NewColor( Chan( t, "r", 255 ), Chan( t, "g", 255 ), Chan( t, "b", 255 ), Chan( t, "a", 255 ) ) );
				return R( GmcMath.NewColor( GmcMath.Num( a, 0, 255 ), GmcMath.Num( a, 1, 255 ), GmcMath.Num( a, 2, 255 ), GmcMath.Num( a, 3, 255 ) ) );
			}
			case 81 /*ColAlpha*/:
			{
				var t = (LuaTable)a[0];
				return R( GmcMath.NewColor( Chan( t, "r", 255 ), Chan( t, "g", 255 ), Chan( t, "b", 255 ), GmcMath.Num( a, 1, 255 ) ) );
			}
			case 82 /*ColToString*/:
			{
				var t = (LuaTable)a[0];
				return R( LuaOps.NumberToString( Chan( t, "r", 0 ) ) + " " + LuaOps.NumberToString( Chan( t, "g", 0 ) ) + " " +
					LuaOps.NumberToString( Chan( t, "b", 0 ) ) + " " + LuaOps.NumberToString( Chan( t, "a", 0 ) ) );
			}
			case 83 /*ColEq*/:
			{
				var x = (LuaTable)a[0]; var y = (LuaTable)a[1];
				return R( LuaOps.Bool( Chan( x, "r", 0 ) == Chan( y, "r", 0 ) && Chan( x, "g", 0 ) == Chan( y, "g", 0 ) && Chan( x, "b", 0 ) == Chan( y, "b", 0 ) && Chan( x, "a", 0 ) == Chan( y, "a", 0 ) ) );
			}
			case 84 /*ColToVector*/: { var t = (LuaTable)a[0]; return R( new LuaVec( Chan( t, "r", 0 ) / 255, Chan( t, "g", 0 ) / 255, Chan( t, "b", 0 ) / 255 ) ); }
			case 85 /*ColUnpack*/: { var t = (LuaTable)a[0]; return new object[] { Chan( t, "r", 0 ), Chan( t, "g", 0 ), Chan( t, "b", 0 ), Chan( t, "a", 0 ) }; }
			case 86 /*ColSet*/:
			{
				var t = (LuaTable)a[0]; var o = (LuaTable)a[1];
				foreach ( var k in new[] { "r", "g", "b", "a" } ) t.RawSet( k, Chan( o, k, 255 ) );
				return LuaOps.Empty;
			}
			case 87 /*ColToTable*/: { var t = (LuaTable)a[0]; return R( GmcMath.ArrayTable( Chan( t, "r", 0 ), Chan( t, "g", 0 ), Chan( t, "b", 0 ), Chan( t, "a", 0 ) ) ); }
		}
		throw new LuaError( "unknown Color function " + id );
	}

	// ---- globals ---------------------------------------------------------------------------

	public static string TypeNameOf( object v )
	{
		if ( v is LuaUserdata u ) return u.TypeName;
		var meta = v is LuaTable t ? t.Meta : null;
		if ( meta is not null && meta.RawGetStr( "MetaName" ) is string mn ) return mn == "Color" ? "table" : mn;
		return LuaOps.TypeName( v );
	}

	static object[] GlobalFn( GmcNative f, int id, object[] a )
	{
		var api = State.For( f.Env );
		switch ( id )
		{
			case 100 /*LerpFn*/: { double t = GmcMath.Num( a, 0 ), x = GmcMath.Num( a, 1 ), y = GmcMath.Num( a, 2 ); return R( x + ( y - x ) * t ); }
			case 101 /*LerpVec*/:
			{
				double t = GmcMath.Num( a, 0 ); var x = GmcMath.Vec( a, 1 ); var y = GmcMath.Vec( a, 2 );
				return R( new LuaVec( x.X + ( y.X - x.X ) * t, x.Y + ( y.Y - x.Y ) * t, x.Z + ( y.Z - x.Z ) * t ) );
			}
			case 102 /*LerpAng*/:
			{
				double t = GmcMath.Num( a, 0 ); var x = GmcMath.Ang( a, 1 ); var y = GmcMath.Ang( a, 2 );
				return R( new LuaAng( GmcMath.LerpDeg( x.P, y.P, t ), GmcMath.LerpDeg( x.Y, y.Y, t ), GmcMath.LerpDeg( x.R, y.R, t ) ) );
			}
			case 103 /*VecRand*/:
			{
				double lo = GmcMath.Num( a, 0, -1 ), hi = GmcMath.Num( a, 1, 1 );
				return R( new LuaVec( GmcMath.RandIn( lo, hi ), GmcMath.RandIn( lo, hi ), GmcMath.RandIn( lo, hi ) ) );
			}
			case 104 /*AngRand*/:
			{
				double lo = GmcMath.Num( a, 0, -90 ), hi = GmcMath.Num( a, 1, 90 );
				return R( new LuaAng( GmcMath.RandIn( lo, hi ), GmcMath.RandIn( lo, hi ), GmcMath.RandIn( lo, hi ) ) );
			}
			case 105 /*IsStringFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is string ) );
			case 106 /*IsNumberFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is double ) );
			case 107 /*IsBoolFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is bool ) );
			case 108 /*IsFunctionFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaFunction ) );
			case 109 /*IsTableFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaTable ) );
			case 110 /*IsVectorFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaVec ) );
			case 111 /*IsAngleFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaAng ) );
			case 112 /*IsEntityFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaEntity ) );
			case 113 /*IsColorFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaTable ct && ct.Meta == ColorMeta ) );
			case 134 /*IsMatrixFn*/: return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaMatrix ) );
			case 135 /*IsPanelFn*/: return R( LuaOps.False );
			case 114 /*CurTimeFn*/: return R( State.Now );
			case 115 /*RealTimeFn*/: return R( Sys.Elapsed.TotalSeconds );
			case 116 /*SysTimeFn*/: return R( Sys.Elapsed.TotalSeconds );
			case 117 /*FrameTimeFn*/: return R( State.Delta );
			case 126 /*EngineTickInterval*/: return R( 1.0 / 60.0 );
			case 127 /*EngineTickCount*/: return R( Math.Floor( State.Now * 60 ) );
			case 118 /*MsgFn*/: case 132 /*MsgCFn*/:
			{
				var sb = new System.Text.StringBuilder();
				for ( int i = id == 132 /*MsgCFn*/ ? 1 : 0; i < a.Length; i++ ) sb.Append( LuaOps.ToStringRaw( a[i] ) );
				f.Env.Print( sb.ToString() );
				return LuaOps.Empty;
			}
			case 119 /*MsgNFn*/:
			{
				var sb = new System.Text.StringBuilder();
				foreach ( var x in a ) sb.Append( LuaOps.ToStringRaw( x ) );
				f.Env.Print( sb.ToString() );
				return LuaOps.Empty;
			}
			case 120 /*ErrorNoHaltFn*/:
			{
				var sb = new System.Text.StringBuilder();
				foreach ( var x in a ) sb.Append( LuaOps.ToStringRaw( x ) );
				GmcState.Box.Errors.Add( "ErrorNoHalt: " + sb );
				Log.Warning( "[gmodcompat] ErrorNoHalt: " + LuaOps.FromBytes( sb.ToString() ) );
				return LuaOps.Empty;
			}
			case 121 /*ErrorFn*/: throw new LuaError( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) );
			case 122 /*IsValidFn*/:
			{
				var v = LuaOps.At( a, 0 );
				if ( v is null ) return R( LuaOps.False );
				if ( v is LuaEntity e ) return R( LuaOps.Bool( e.Alive ) );
				if ( v is LuaUserdata ) return R( LuaOps.True );
				if ( v is LuaTable t && LuaOps.IndexStr( t, "IsValid" ) is LuaFunction iv ) return R( LuaOps.Bool( Truthy( LuaOps.Call1( iv, t ) ) ) );
				return R( LuaOps.False );
			}
			case 123 /*NoopFn*/: return LuaOps.Empty;
			case 128 /*TrueFn*/: return R( LuaOps.True );
			case 129 /*FalseFn*/: return R( LuaOps.False );
			case 130 /*ZeroFn*/: return R( 0.0 );
			case 144 /*OneFn*/: return R( 1.0 );
			case 131 /*EmptyStringFn*/: return R( "" );
			case 124 /*StubFn*/:
			{
				if ( api.Warned.Add( f.FnName ) ) api.Unsupported.Add( f.FnName );
				return LuaOps.Empty;
			}
			case 133 /*TypeFn*/: return R( TypeNameOf( LuaOps.At( a, 0 ) ) );
			case 136 /*FindMetaTableFn*/:
			{
				var n = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				if ( State.RegisteredMetas.TryGetValue( n, out var reg ) ) return R( reg );
				if ( n == "Vector" ) return R( VecMethods );
				if ( n == "Angle" ) return R( AngMethods );
				if ( n == "Color" ) return R( ColorMethods );
				if ( n == "ConVar" ) { MakeConVar( f.Env, "", "" ); return R( State.ConVarMeta.RawGetStr( "__index" ) ); }
				if ( n == "VMatrix" || n == "IMaterial" || n == "ITexture" ) return R( GmcRender.MethodsOf( f.Env, n ) );
				if ( n == "Entity" || n == "Player" || n == "Weapon" || n == "NPC" || n == "Vehicle" ) return R( GmcWorld.MetaFor( f.Env, n ) );
				return R( null );
			}
			case 142 /*FileFindFn*/:
			{
				var fpath = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ).Replace( '\\', '/' ).ToLowerInvariant();
				var froot = LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ).ToUpperInvariant();
				// "LUA" (and the realm variants) is the set of Lua files our addons were packaged with; GAME "lua/..." too.
				while ( fpath.Contains( "//" ) ) fpath = fpath.Replace( "//", "/" );
				bool lua = froot == "LUA" || froot == "LSV" || froot == "LCL";
				if ( !lua && froot == "GAME" && fpath.StartsWith( "lua/" ) ) { lua = true; fpath = fpath.Substring( 4 ); }
				if ( f.FnName == "Find" ) return lua ? FindLua( fpath ) : new object[] { new LuaTable(), new LuaTable() };
				if ( f.FnName == "GetGames" || f.FnName == "GetAddons" || f.FnName == "GetUserContent" ) return R( new LuaTable() );
				if ( f.FnName == "Exists" ) return R( LuaOps.Bool( lua && ( State.LuaFiles.Contains( fpath ) || State.LuaDirs.Contains( fpath.TrimEnd( '/' ) ) ) ) );
				if ( f.FnName == "IsDir" ) return R( LuaOps.Bool( lua && State.LuaDirs.Contains( fpath.TrimEnd( '/' ) ) ) );
				return LuaOps.Empty;
			}
			case 143 /*ConVarExistsFn*/:
				return R( LuaOps.Bool( api.ConVars.ContainsKey( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) ) ) );
			case 141 /*RegisterMetaTableFn*/:
			{
				var n = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				var mt = (LuaTable)a[1];
				State.RegisteredMetas[n] = mt;
				if ( n == "Color" )
				{
					// Our Color tables use GMod's own definition from now on; natives fill in what it lacks.
					foreach ( var kv in new[] { "ToVector", "Unpack", "Set", "ToTable" } )
						if ( mt.RawGetStr( kv ) is null ) mt.RawSet( kv, ColorMethods.RawGetStr( kv ) );
					foreach ( var kv in new[] { "__tostring", "__eq" } )
						if ( mt.RawGetStr( kv ) is not null ) ColorMeta.RawSet( kv, mt.RawGetStr( kv ) );
					ColorMeta.RawSet( "__index", mt );
				}
				return LuaOps.Empty;
			}
			case 137 /*GetGamemodeFn*/: return R( f.Env.Root.G.RawGetStr( "GAMEMODE" ) );
			case 139 /*ReturnArg0*/: return R( LuaOps.At( a, 0 ) );
			case 138 /*StubIndexFn*/:
			{
				var tb = (LuaTable)a[0];
				var key = LuaOps.At( a, 1 );
				if ( key is not string ks ) return R( null );
				var stub = new GmcNative( f.Env, StubFn, ( tb.Meta.RawGetStr( "_lib" ) as string ) + "." + ks );
				tb.RawSet( ks, stub );
				return R( stub );
			}
			case 145 /*PropObjectFn*/:
			{
				// EffectData() is one shared object, as in GMod: addons fill it with "EffectData():SetOrigin( x )" call by call.
				if ( f.FnName != "EffectData" ) return R( PropObject( f.Env ) );
				if ( f.Env.G.RawGetStr( "\u0001effectdata" ) is LuaTable shared ) return R( shared );
				var made = PropObject( f.Env );
				f.Env.G.RawSet( "\u0001effectdata", made );
				return R( made );
			}
			case 146 /*PropIndexFn*/:
			{
				// obj.GetX / SetX / AddX / SubtractX / ScaleX: methods over the object's stored fields.
				var key = LuaOps.At( a, 1 ) as string;
				if ( key is null || key.Length < 4 ) return R( null );
				if ( key.StartsWith( "Is" ) ) return R( new GmcNative( f.Env, 896, key ) );   // dmginfo:IsExplosionDamage() ...
				int kind = key.StartsWith( "Get" ) ? PropGetFn : key.StartsWith( "Set" ) ? PropSetFn : 0;
				string field = kind != 0 ? key.Substring( 3 ) : null;
				if ( kind == 0 && key.StartsWith( "Add" ) ) { kind = PropAddFn; field = key.Substring( 3 ); }
				if ( kind == 0 && key.StartsWith( "Subtract" ) ) { kind = PropAddFn; field = "-" + key.Substring( 8 ); }
				if ( kind == 0 && key.StartsWith( "Scale" ) ) { kind = PropAddFn; field = "*" + key.Substring( 5 ); }
				if ( kind == 0 ) { kind = NoopFn; field = key; }
				var fn = new GmcNative( f.Env, kind, field );
				( (LuaTable)a[0] ).Meta.RawSet( key, fn );
				return R( fn );
			}
			case 147 /*PropGetFn*/:
			{
				var o = (LuaTable)a[0];
				var v = o.RawGetStr( "\u0001" + f.FnName );
				return R( v ?? PropDefault( f.FnName ) );
			}
			case 148 /*PropSetFn*/:
				( (LuaTable)a[0] ).RawSet( "\u0001" + f.FnName, LuaOps.At( a, 1 ) );
				return LuaOps.Empty;
			case 149 /*PropAddFn*/:
			{
				var o = (LuaTable)a[0];
				var name = f.FnName;
				char op = name[0] == '-' || name[0] == '*' ? name[0] : '+';
				if ( op != '+' ) name = name.Substring( 1 );
				if ( name == "" ) name = "Damage";
				var cur = o.RawGetStr( "\u0001" + name ) ?? PropDefault( name );
				var by = LuaOps.At( a, 1 );
				if ( cur is double cd && by is double bd ) o.RawSet( "\u0001" + name, op == '+' ? cd + bd : op == '-' ? cd - bd : cd * bd );
				else if ( cur is LuaVec cv && by is LuaVec bv ) o.RawSet( "\u0001" + name, op == '-' ? new LuaVec( cv.X - bv.X, cv.Y - bv.Y, cv.Z - bv.Z ) : new LuaVec( cv.X + bv.X, cv.Y + bv.Y, cv.Z + bv.Z ) );
				return LuaOps.Empty;
			}
			case 140 /*StubObjectFn*/: return R( StubObject( f ) );
		}
		throw new LuaError( "unknown global function " + id );
	}

	// ---- timers ----------------------------------------------------------------------------

	static object[] TimerFn( GmcNative f, int id, object[] a )
	{
		var api = State.For( f.Env );
		switch ( id )
		{
			case 150 /*TimerSimple*/:
				api.Timers.Add( new GmcTimer { Delay = GmcMath.Num( a, 0 ), Next = State.Now + GmcMath.Num( a, 0 ), Reps = 1, Fn = LuaOps.At( a, 1 ) } );
				return LuaOps.Empty;
			case 151 /*TimerCreate*/:
			{
				var name = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				if ( api.Named.TryGetValue( name, out var old ) ) old.Dead = true;
				var t = new GmcTimer { Name = name, Delay = GmcMath.Num( a, 1 ), Next = State.Now + GmcMath.Num( a, 1 ), Reps = (int)GmcMath.Num( a, 2 ), Fn = LuaOps.At( a, 3 ) };
				api.Named[name] = t;
				api.Timers.Add( t );
				return LuaOps.Empty;
			}
			case 152 /*TimerRemove*/:
			{
				var name = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				if ( api.Named.TryGetValue( name, out var t ) ) { t.Dead = true; api.Named.Remove( name ); }
				return LuaOps.Empty;
			}
			case 153 /*TimerExists*/: return R( LuaOps.Bool( api.Named.ContainsKey( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) ) ) );
			case 154 /*TimerAdjust*/:
			{
				if ( !api.Named.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var t ) ) return R( LuaOps.False );
				t.Delay = GmcMath.Num( a, 1 );
				if ( LuaOps.At( a, 2 ) is double reps ) t.Reps = (int)reps;
				if ( LuaOps.At( a, 3 ) is LuaFunction ) t.Fn = a[3];
				return R( LuaOps.True );
			}
			case 155 /*TimerPause*/:
			case 159 /*TimerStop*/:
			{
				if ( !api.Named.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var t ) || t.Paused ) return R( LuaOps.False );
				t.Paused = true; t.PausedLeft = Math.Max( 0, t.Next - State.Now );
				return R( LuaOps.True );
			}
			case 156 /*TimerUnPause*/:
			case 158 /*TimerStart*/:
			{
				if ( !api.Named.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var t ) || !t.Paused ) return R( LuaOps.False );
				t.Paused = false; t.Next = State.Now + t.PausedLeft;
				return R( LuaOps.True );
			}
			case 157 /*TimerToggle*/:
			{
				if ( !api.Named.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var t ) ) return R( LuaOps.False );
				if ( t.Paused ) { t.Paused = false; t.Next = State.Now + t.PausedLeft; }
				else { t.Paused = true; t.PausedLeft = Math.Max( 0, t.Next - State.Now ); }
				return R( LuaOps.Bool( !t.Paused ) );
			}
			case 160 /*TimerTimeLeft*/:
			{
				if ( !api.Named.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var t ) ) return R( null );
				return R( t.Paused ? t.PausedLeft : Math.Max( 0, t.Next - State.Now ) );
			}
			case 161 /*TimerRepsLeft*/:
			{
				if ( !api.Named.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var t ) ) return R( null );
				return R( (double)t.Reps );
			}
		}
		throw new LuaError( "unknown timer function " + id );
	}

	/// <summary>Runs due timers of a state. Called every frame by the driver.</summary>
	public static void RunTimers( LuaEnv env )
	{
		var api = State.For( env );
		for ( int i = api.Timers.Count - 1; i >= 0; i-- )
			if ( api.Timers[i].Dead ) api.Timers.RemoveAt( i );
		// Timers added while running land after Count: they wait for the next frame.
		int n = api.Timers.Count;
		for ( int i = 0; i < n; i++ )
		{
			var t = api.Timers[i];
			if ( t.Dead || t.Paused || State.Now < t.Next ) continue;
			if ( t.Reps > 0 && --t.Reps == 0 ) t.Dead = true;
			t.Next = State.Now + t.Delay;
			GmcWeapons.State.Client = t.Client;
			try { LuaOps.Call0( t.Fn ); }
			catch ( LuaError e )
			{
				GmcState.Box.Errors.Add( "timer: " + e.Traceback() );
				Log.Warning( "[gmodcompat] timer: " + e.Traceback() );
			}
			finally { GmcWeapons.State.Client = false; }
			if ( t.Dead && t.Name is not null && api.Named.TryGetValue( t.Name, out var cur ) && cur == t ) api.Named.Remove( t.Name );
		}
	}

	// ---- convars ---------------------------------------------------------------------------

	static object[] ConVarFn( GmcNative f, int id, object[] a )
	{
		var api = State.For( f.Env );
		switch ( id )
		{
			case 180 /*ConVarCreate*/:
			{
				var name = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				if ( api.ConVars.TryGetValue( name, out var have ) ) return R( have );
				var cv = MakeConVar( f.Env, name, LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ) );
				api.ConVars[name] = cv;
				return R( cv );
			}
			case 181 /*ConVarGet*/:
			{
				var name = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				return R( api.ConVars.TryGetValue( name, out var cv ) ? cv : null );
			}
			case 189 /*GetConVarNumber*/:
				return R( api.ConVars.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var c1 ) ? ToNum( c1 ) : 0.0 );
			case 190 /*GetConVarString*/:
				return R( api.ConVars.TryGetValue( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), out var c2 ) ? c2.RawGetStr( "_v" ) : "" );
			case 182 /*CvGetInt*/: return R( Math.Truncate( ToNum( (LuaTable)a[0] ) ) );
			case 183 /*CvGetFloat*/: return R( ToNum( (LuaTable)a[0] ) );
			case 184 /*CvGetBool*/: { var n = ToNum( (LuaTable)a[0] ); return R( LuaOps.Bool( n != 0 ) ); }
			case 185 /*CvGetString*/: return R( ( (LuaTable)a[0] ).RawGetStr( "_v" ) );
			case 186 /*CvSetValue*/:
			{
				var v = LuaOps.At( a, 1 );
				( (LuaTable)a[0] ).RawSet( "_v", v is bool ? ( Truthy( v ) ? "1" : "0" ) : LuaOps.ToStringRaw( v ) );
				return LuaOps.Empty;
			}
			case 191 /*RunConsoleCommandFn*/:
			{
				// RunConsoleCommand( name, arg, ... ): the arguments are taken as they are, never split.
				if ( LuaOps.At( a, 0 ) is null ) return LuaOps.Empty;
				var c = new GmcCommand();
				c.Name = LuaOps.ToStringRaw( a[0] );
				for ( int i = 1; i < a.Length; i++ ) c.Args.Add( LuaOps.ToStringRaw( a[i] ) );
				Queue( f.Env.Root, c, null );
				return LuaOps.Empty;
			}
			case 192 /*ConsoleCommandFn*/: QueueLine( f.Env.Root, LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), null ); return LuaOps.Empty;
			case 193 /*PlayerConCommandFn*/: QueueLine( f.Env.Root, LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ), LuaOps.At( a, 0 ) as LuaEntity ); return LuaOps.Empty;
			case 194 /*CvRevert*/: ( (LuaTable)a[0] ).RawSet( "_v", ( (LuaTable)a[0] ).RawGetStr( "_default" ) ); return LuaOps.Empty;
			case 187 /*CvGetName*/: return R( ( (LuaTable)a[0] ).RawGetStr( "_name" ) );
			case 188 /*CvGetDefault*/: return R( ( (LuaTable)a[0] ).RawGetStr( "_default" ) );
		}
		throw new LuaError( "unknown convar function " + id );
	}

	// ---- console commands ------------------------------------------------------------------
	// Only commands addons registered with concommand.Add and the convars of the Lua states exist here. Nothing an addon
	// asks for ever reaches s&box's own console.

	static void Queue( LuaEnv env, GmcCommand c, LuaEntity player )
	{
		var box = GmcState.Box;
		bool fromClient = env == box.ClientEnv && env != box.ServerEnv;
		c.Env = env;
		// ply:ConCommand types it on that player's own machine: the client state, wherever it was called.
		if ( player is not null && box.ClientEnv is not null ) c.Env = box.ClientEnv;
		c.Player = player ?? ( fromClient ? LocalPlayer() : GmcWorld.State.Null );
		if ( State.Commands.Count < 1000 ) State.Commands.Add( c );
	}

	static LuaEntity LocalPlayer()
	{
		if ( Game.ActiveScene is not null )
			foreach ( var p in Game.ActiveScene.GetAllComponents<Player>() ) if ( !p.IsProxy ) return GmcWorld.Wrap( p.GameObject );
		return GmcWorld.State.Null;
	}

	/// <summary>A console line: commands separated by ; or a line break, arguments by spaces, "quoted ones" kept whole.</summary>
	static void QueueLine( LuaEnv env, string line, LuaEntity player )
	{
		GmcCommand c = null;
		var word = new System.Text.StringBuilder();
		bool quoted = false, have = false;
		for ( int i = 0; i <= line.Length; i++ )
		{
			char ch = i < line.Length ? line[i] : '\n';
			if ( ch == '"' && i < line.Length ) { quoted = !quoted; have = true; continue; }
			bool end = ch == '\n' || ch == '\r' || ( !quoted && ch == ';' );      // a line break ends an open quote too
			if ( end ) quoted = false;
			if ( !end && ( quoted || !LuaOps.IsSpace( ch ) ) ) { word.Append( ch ); have = true; continue; }
			if ( have )
			{
				if ( c is null ) { c = new GmcCommand(); c.Name = word.ToString(); }
				else c.Args.Add( word.ToString() );
				word.Clear();
				have = false;
			}
			if ( end && c is not null ) { Queue( env, c, player ); c = null; }
		}
	}

	/// <summary>Runs what addons queued since the last frame. Commands these queue in turn wait for the next one.</summary>
	public static void RunCommands()
	{
		if ( State.Commands.Count == 0 ) return;
		var batch = new List<GmcCommand>( State.Commands );
		State.Commands.Clear();
		foreach ( var c in batch )
		{
			try { RunCommand( c ); }
			catch ( LuaError e )
			{
				GmcState.Box.Errors.Add( "command " + c.Name + ": " + e.Traceback() );
				Log.Warning( "[gmodcompat] command " + c.Name + ": " + e.Traceback() );
			}
			catch ( Exception e )
			{
				GmcState.Box.Errors.Add( "command " + c.Name + ": " + e.Message );
				Log.Warning( "[gmodcompat] command " + c.Name + ": " + e.Message );
			}
		}
	}

	static void RunCommand( GmcCommand c )
	{
		var box = GmcState.Box;
		if ( RunIn( c.Env, c ) ) return;
		// The client passes what it doesn't know on to the server.
		if ( c.Env == box.ClientEnv && box.ServerEnv is not null && box.ServerEnv != c.Env && RunIn( box.ServerEnv, c ) ) return;
		bool found = SetConVar( c.Env, c );
		if ( box.ServerEnv is not null && box.ServerEnv != c.Env ) found = SetConVar( box.ServerEnv, c ) || found;
		if ( box.ClientEnv is not null && box.ClientEnv != c.Env ) found = SetConVar( box.ClientEnv, c ) || found;
		if ( found ) return;
		var api = State.For( c.Env );
		if ( api.Warned.Add( "command " + c.Name ) ) api.Unsupported.Add( "console command " + c.Name );
	}

	/// <summary>Runs a command registered with concommand.Add in this state; false when there is none.</summary>
	static bool RunIn( LuaEnv env, GmcCommand c )
	{
		var lib = env.G.RawGetStr( "concommand" ) as LuaTable;
		if ( lib?.RawGetStr( "GetTable" ) is not LuaFunction list || lib.RawGetStr( "Run" ) is not LuaFunction run ) return false;
		if ( LuaOps.Call0( list ) is not LuaTable known || known.RawGetStr( c.Name.ToLowerInvariant() ) is null ) return false;
		var args = new LuaTable();
		var text = "";
		for ( int i = 0; i < c.Args.Count; i++ )
		{
			args.RawSet( i + 1.0, c.Args[i] );
			var w = c.Args[i];
			text += ( i > 0 ? " " : "" ) + ( w == "" || w.Contains( " " ) ? "\"" + w + "\"" : w );
		}
		LuaOps.CallN( run, new object[] { c.Player, c.Name, args, text } );
		return true;
	}

	static bool SetConVar( LuaEnv env, GmcCommand c )
	{
		var vars = State.For( env ).ConVars;
		if ( !vars.TryGetValue( c.Name, out var cv ) && !vars.TryGetValue( c.Name.ToLowerInvariant(), out cv ) ) return false;
		if ( c.Args.Count > 0 ) cv.RawSet( "_v", c.Args[0] );
		return true;
	}

	static double ToNum( LuaTable cv ) => LuaOps.ToNumberObj( cv.RawGetStr( "_v" ) ) is double d ? d : 0;

	static LuaTable MakeConVar( LuaEnv env, string name, string def )
	{
		// ARC9's HUD and key hints are part of its menus, which this layer leaves out. By name, as nothing general tells
		// an addon's status display from the scope or crosshair it draws in the same hooks.
		if ( name == "arc9_hud_arc9" || name == "arc9_hud_hints" ) def = "0";
		if ( State.ConVarMeta is null )
		{
			var methods = new LuaTable();
			F( methods, env, "GetInt", CvGetInt ); F( methods, env, "GetFloat", CvGetFloat ); F( methods, env, "GetBool", CvGetBool );
			F( methods, env, "GetString", CvGetString ); F( methods, env, "SetInt", CvSetValue ); F( methods, env, "SetFloat", CvSetValue );
			F( methods, env, "SetBool", CvSetValue ); F( methods, env, "SetString", CvSetValue ); F( methods, env, "GetName", CvGetName );
			F( methods, env, "GetDefault", CvGetDefault );
			foreach ( var n in new[] { "GetMin", "GetMax" } ) F( methods, env, n, NoopFn );
			F( methods, env, "GetHelpText", EmptyStringFn ); F( methods, env, "GetFlags", ZeroFn ); F( methods, env, "IsFlagSet", FalseFn ); F( methods, env, "Revert", CvRevert );
			State.ConVarMeta = new LuaTable();
			State.ConVarMeta.RawSet( "__index", methods );
			State.ConVarMeta.RawSet( "MetaName", "ConVar" );
		}
		var cv = new LuaTable();
		cv.RawSet( "_name", name );
		cv.RawSet( "_v", def );
		cv.RawSet( "_default", def );
		cv.Meta = State.ConVarMeta;
		return cv;
	}
}

