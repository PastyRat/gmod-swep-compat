//
// The in-game loader: reads what the picker wrote (index.txt in Sandbox's data folder), loads the
// translated addon scripts with Game.Scripting.LoadFile, and runs each Lua file in GMod's order.
//
// Scripts can't register scene systems or console commands, and don't get a callback at game
// start, so the loader's engine is a Component (GmcDriver) carried by the spawnable
// "GMod Compat Loader" entity (loader/gmc_loader.sent). Spawn it once per game session.
//
// Rules this file lives by (Breen): no lambdas kept anywhere (each LoadFile kills the ones from
// earlier script generations), process-wide state only in class instances reached through
// static readonly fields, no structs / own generics.
//
// Multiplayer: only the host loads and runs Lua: a "server" state, and a "client" state for its own player.
// A file runs once per state it belongs to (shared files run in both, as in GMod). LoadFile names replicate
// to guests except *.server.csx, so every addon file is loaded under such a name: nothing on a guest needs
// the Lua (looks, shots, sounds and ammo are synced), and it would cost them gigabytes of memory. What
// guests get is the spawn menu's contents, as a small script (menu_NNNN.csx, see GmcMenu).
//
// Loading must not freeze the game. Scripts run on the game's main thread only (LoadFile refuses any other), so
// the work is spread over frames instead:
//  - every LoadFile publishes a new script generation, which costs 30-60 ms however small the file is, so files
//    are joined into units (up to 400,000 characters or 50 files of one addon); if a unit is rejected, its files are loaded one by one;
//    Never load a file that declares no new class, or a changed one, when it can be avoided (3 s, see MenuSource);
//  - Lua files run until the frame's time budget is used up;
//  - what weapons.OnLoaded and scripted_ents.OnLoaded do in one go (25 s of Lua for 340 weapons) is done
//    class by class, with weapons.Get and table.Copy in C# (GmcWeaponGetFn, GmcTableCopyFn).
// GmcLoaderCheck.Timing() says how long each phase of the last load took and its worst frame.
//

/// <summary>One Lua file to run: which state, which chunk.</summary>
public sealed class GmcRunStep
{
	public string Realm;     // "server" or "client": which Lua state runs it
	public string Chunk;
	public string Lua;       // virtual path, for messages
	public string Group;     // "weapon:foo" / "entity:foo": files that share one SWEP / ENT table ("" for none)
	public string Kind;
	public string Name;
}

/// <summary>One entry of index.txt.</summary>
public sealed class GmcFileEntry
{
	public string Addon, Csx, Chunk, Realm, Kind, Lua;
	public bool Run;
	public int Order;
}

/// <summary>Everything the loader remembers. Reached through GmcState.Box (survives script reloads).</summary>
public sealed class GmcBox
{
	public string MenuText;                               // set by menu_NNNN.csx, on every machine: the spawn menu's contents (GmcMenu)
	public string MenuApplied;                            // the MenuText the slots were last filled from
	public readonly Dictionary<string, string[]> MenuRows = new();   // weapon slot path -> its row of MenuText
	public readonly List<string> Log = new();             // what happened, for tests and reports
	public readonly List<string> Errors = new();
	public LuaEnv ServerEnv, ClientEnv;
	public LuaEnv NewEnv;                                 // the state being made, a part per frame
	public int NewEnvPart;
	public readonly Dictionary<string, string> ChunkByPath = new();   // "weapons/x/shared.lua" -> chunk name
	public readonly List<string> ChunkStack = new();      // chunks being run, innermost last (for include)
	public string Phase = "idle";                         // host: idle, loading, running, done; on a guest: guest
	public int Ran;
	// Loading progress. Lives here, not in the driver: a Component's private fields are reset when
	// scripts reload, and every LoadFile reloads.
	public List<GmcFileEntry> Files;
	public List<GmcRunStep> Steps;
	public int LoadIndex, RunIndex;
	public LuaFunction PartFn;                          // the split main chunk that is being run part by part
	public int PartIndex;
	public readonly List<string> Registered = new();
	public string ServerGroup = "", ClientGroup = "";   // the SWEP/ENT group each state is in the middle of
	public GameObject Driver;                           // the object whose GmcDriver is loading
	public bool Started;                                // Initialize hooks fired
	public double LastThink;
	public readonly Dictionary<string, string> AddonTitles = new();   // addon id -> Workshop title, from the index
	public readonly Dictionary<string, string> WeaponAddon = new();   // lower-case weapon class -> id of the addon that defines it
	// The addon folders in the spawn menu's Weapons tab (GmcSpawnMenu).
	public WeaponsPage MenuPage;
	public BaseSpawnMenu.SpawnMenuOption MenuHeader;
	public double MenuNext;
	public bool IconsPending;                           // the slots still need their icons (waits for the mount)
	public string IconReport = "";
	// Joining files into units (GmcDriver.LoadUnit).
	public readonly List<GmcFileEntry> UnitFiles = new();   // the files read for the next unit...
	public System.Text.StringBuilder UnitText = new();      // ...and their joined source
	public string Carry;                                 // a file that was read but didn't fit in that unit any more
	public int UnitCount, UnitIndex;                     // units loaded; the next one's number within its addon
	public string UnitAddon;
	public bool UnitPublished;
	public string UnitName, UnitMark;                    // the unit that was just loaded, to be checked in the next frame
	public readonly Dictionary<string, string> UnitMarks = new();   // unit name -> the mark its last statement left: it ran to its end
	public readonly Dictionary<string, string> UnitOf = new();      // chunk -> the unit its classes are in now (stays, as loaded scripts do)
	public readonly List<GmcFileEntry> Singles = new();  // files of a rejected unit, to be loaded one by one
	public readonly HashSet<string> Rejected = new();    // marks of units that were rejected (stays: their files are still loaded singly)
	public readonly List<string> Blank = new();          // units to empty, because their classes are about to come from another one
	// Finishing: the work after the last Lua file, in slices.
	public int Stage;                                    // 0 not finishing yet
	public readonly List<GmcClassStep> Classes = new();
	public int ClassIndex, SlotIndex;
	public readonly Dictionary<string, LuaFunction> StockOnLoaded = new();   // "server weapons" -> GMod's own OnLoaded
	public bool KeepClasses;                             // while finishing: weapons.Get may answer from MergedClasses
	public readonly Dictionary<string, LuaTable> MergedClasses = new();      // "server m9k_ak47" -> the merged table
	public string MenuSent;                              // the MenuText in the newest menu_NNNN.csx (stays, as loaded scripts do)
	public int MenuCount;                                // that file's number
	public readonly GmcLoadClock Clock = new();
	public readonly List<string> Timing = new();         // one line per finished phase (GmcLoaderCheck.Timing)
}

/// <summary>One class whose merged table the finishing stage gives to baseclass (Name null: call the library's OnLoaded).</summary>
public sealed class GmcClassStep
{
	public LuaEnv Env;
	public string Lib, Name;
}

/// <summary>Wall time and worst frames per loading phase.</summary>
public sealed class GmcLoadClock
{
	public readonly System.Diagnostics.Stopwatch Watch = System.Diagnostics.Stopwatch.StartNew();
	public string Phase = "";
	public double PhaseStart, LastFrame, FrameStart, Worst;
	public int Frames, Slow;
	public string What = "", WorstWhat = "";             // the frame's longest piece of work; the worst frame's
	public double WhatMs;
	public readonly List<string> Slowest = new();        // single steps over 50 ms

	/// <summary>Called at the start of every loading frame.</summary>
	public void Frame( string phase, List<string> log )
	{
		var now = Watch.Elapsed.TotalMilliseconds;
		if ( Phase != "" )
		{
			var ms = now - LastFrame;
			Frames++;
			if ( ms > 50 ) Slow++;
			if ( ms > Worst ) { Worst = ms; WorstWhat = What; }
		}
		LastFrame = now;
		FrameStart = now;
		What = "";
		WhatMs = 0;
		if ( phase == Phase ) return;
		if ( Phase != "" )
			log.Add( Phase + ": " + ( ( now - PhaseStart ) / 1000 ).ToString( "F1" ) + " s, " + Frames + " frames, worst " + Worst.ToString( "F0" ) + " ms (" + WorstWhat + "), " + Slow + " over 50 ms" );
		Phase = phase; PhaseStart = now; Frames = 0; Slow = 0; Worst = 0; WorstWhat = "";
	}

	/// <summary>Whether this frame's share of loading work (8 ms) is used up.</summary>
	public bool Spent() => Watch.Elapsed.TotalMilliseconds - FrameStart > 8;

	/// <summary>Notes a piece of work that started at `since` (Watch milliseconds).</summary>
	public void Note( string what, double since )
	{
		var ms = Watch.Elapsed.TotalMilliseconds - since;
		if ( ms > WhatMs ) { WhatMs = ms; What = what; }
		if ( ms > 50 && Slowest.Count < 200 ) Slowest.Add( ms.ToString( "F0" ) + " ms " + what );
	}
}

public static class GmcState
{
	public static readonly GmcBox Box = new();
}

public static class GmcLoaderConfig
{
	public const string IndexPath = "gmodcompat/index.txt";
}

/// <summary>include( "file.lua" ): runs another translated file of the same addon set.</summary>
public sealed class GmcIncludeFn : LuaFunction
{
	readonly LuaEnv _env;
	public GmcIncludeFn( LuaEnv env ) { _env = env; }
	public override string Name => "include";

	public override object Invoke1( object a )
	{
		var box = GmcState.Box;
		var path = LuaOps.ToStr( a ).Replace( '\\', '/' ).ToLowerInvariant();
		string chunk = null;

		// Relative to the including file first, then from lua/.
		if ( box.ChunkStack.Count > 0 )
		{
			var cur = box.ChunkStack[box.ChunkStack.Count - 1];
			var slash = cur.LastIndexOf( '/' );
			if ( slash > 0 )
				box.ChunkByPath.TryGetValue( GmcLoader.Normalize( cur.Substring( cur.IndexOf( "/lua/" ) + 5, Math.Max( 0, slash - cur.IndexOf( "/lua/" ) - 5 ) ) + "/" + path ), out chunk );
		}
		if ( chunk is null ) box.ChunkByPath.TryGetValue( GmcLoader.Normalize( path ), out chunk );
		if ( chunk is null ) throw new LuaError( "Couldn't include file '" + path + "' (File not found)" );

		return GmcLoader.RunChunk( _env, chunk );
	}
}

/// <summary>require( "name" ): GMod's own modules (includes/modules/name.lua) from the translated base.</summary>
public sealed class GmcRequireFn : LuaFunction
{
	readonly LuaEnv _env;
	public GmcRequireFn( LuaEnv env ) { _env = env; }
	public override string Name => "require";

	public override object Invoke1( object a )
	{
		var name = LuaOps.ToStr( a );
		var loaded = (LuaTable)( (LuaTable)_env.G.RawGetStr( "package" ) ).RawGetStr( "loaded" );
		var have = loaded.RawGetStr( name );
		if ( have is not null ) return have;
		if ( GmcState.Box.ChunkByPath.TryGetValue( "includes/modules/" + name + ".lua", out var chunk ) )
		{
			GmcLoader.RunChunk( _env, chunk );
			return loaded.RawGetStr( name ) ?? LuaOps.True;
		}
		throw new LuaError( "module '" + name + "' not found" );
	}
}

/// <summary>
/// weapons.Register for addon code that makes weapons in a loop (CS:GO Knives' TFA skins) instead of one file
/// each: notes which addon the class came from, then calls GMod's own function.
/// </summary>
public sealed class GmcRegisterFn : LuaFunction
{
	readonly LuaFunction _inner;
	public GmcRegisterFn( LuaFunction inner ) { _inner = inner; }
	public override string Name => "Register";

	public override object InvokeN( object[] args )
	{
		var box = GmcState.Box;
		if ( args.Length >= 2 && args[1] is string cls && box.ChunkStack.Count > 0 )
			box.WeaponAddon[cls.ToLowerInvariant()] = GmcLoader.AddonOf( box.ChunkStack[0] );
		return _inner.InvokeN( args );
	}
}

/// <summary>
/// table.Copy, in C#: the same result as GMod's Lua version (metatables kept, a table met twice is copied once
/// where GMod's does), about 50 times faster. Anything unusual (a lookup table, no table) goes to GMod's own.
/// </summary>
public sealed class GmcTableCopyFn : LuaFunction
{
	readonly LuaFunction _inner;
	public GmcTableCopyFn( LuaFunction inner ) { _inner = inner; }
	/// <summary>GMod's own version, for GmcLoaderCheck.CompareClasses.</summary>
	public LuaFunction Stock() => _inner;
	public override string Name => "Copy";
	public override object Invoke0() => _inner.Invoke0();
	public override object Invoke3( object a, object b, object c ) => Invoke2( a, b );
	public override object InvokeN( object[] args ) => Invoke2( LuaOps.At( args, 0 ), LuaOps.At( args, 1 ) );
	public override object Invoke2( object a, object b ) => b is null ? Invoke1( a ) : _inner.Invoke2( a, b );

	public override object Invoke1( object a )
	{
		if ( a is not LuaTable t ) return _inner.Invoke1( a );
		var copy = GmcClasses.Copy( t, null, 0 );
		LuaOps.S.Multi = null;
		return copy;
	}
}

/// <summary>
/// weapons.Get, in C#: a copy of the registered table with everything it lacks taken from its bases. GMod's own
/// does this in Lua, 10-20 ms a class here. Unknown classes and missing bases go to GMod's own (it reports them).
/// </summary>
public sealed class GmcWeaponGetFn : LuaFunction
{
	readonly LuaEnv _env;
	readonly LuaTable _lib;
	readonly LuaFunction _inner;
	public GmcWeaponGetFn( LuaEnv env, LuaTable lib, LuaFunction inner ) { _env = env; _lib = lib; _inner = inner; }
	public LuaFunction Stock() => _inner;
	public override string Name => "Get";
	public override object Invoke0() => _inner.Invoke0();
	public override object Invoke3( object a, object b, object c ) => Invoke2( a, b );
	public override object InvokeN( object[] args ) => Invoke2( LuaOps.At( args, 0 ), LuaOps.At( args, 1 ) );
	public override object Invoke2( object a, object b ) => b is null ? Invoke1( a ) : _inner.Invoke2( a, b );

	public override object Invoke1( object a )
	{
		if ( a is not string name ) return _inner.Invoke1( a );
		var box = GmcState.Box;
		if ( box.KeepClasses && box.MergedClasses.TryGetValue( _env.Realm + " " + name, out var kept ) ) { LuaOps.S.Multi = null; return kept; }
		var made = Build( name, 0 );
		if ( made is null ) return _inner.Invoke1( a );
		LuaOps.S.Multi = null;
		return made;
	}

	LuaTable Build( string name, int depth )
	{
		if ( depth > 40 ) throw new LuaError( "stack overflow (weapon base classes)" );
		if ( LuaOps.Call1( _lib.RawGetStr( "GetStored" ), name ) is not LuaTable stored ) return null;
		var made = new LuaTable( 0, stored.OrderCount + 8 );
		int pos = -1;
		while ( ( pos = stored.NextPosition( pos ) ) >= 0 )
		{
			var v = stored.ValueAt( pos );
			made.RawSet( stored.KeyAt( pos ), v is LuaTable sub ? GmcClasses.Copy( sub, null, 0 ) : v );
		}
		var bas = made.RawGetStr( "Base" );
		if ( !LuaOps.Truthy( bas ) ) { bas = "weapon_base"; made.RawSet( "Base", bas ); }
		if ( bas is string baseName )
		{
			if ( baseName == name ) return made;
			var from = Build( baseName, depth + 1 );
			if ( from is null ) return null;
			GmcClasses.Inherit( made, from, 0 );
			return made;
		}
		return null;
	}
}

/// <summary>The table work of GmcTableCopyFn and GmcWeaponGetFn, as GMod's Lua does it.</summary>
public static class GmcClasses
{
	public static LuaTable Copy( LuaTable t, Dictionary<object, LuaTable> seen, int depth )
	{
		if ( depth > 80 ) throw new LuaError( "stack overflow (table.Copy)" );
		var copy = new LuaTable( t.Count, t.Hash is null ? 0 : t.OrderCount );
		copy.Meta = t.Meta;
		bool raw = t.Meta is null || t.Meta.RawGetStr( "__newindex" ) is null;
		int pos = -1;
		while ( ( pos = t.NextPosition( pos ) ) >= 0 )
		{
			var k = t.KeyAt( pos );
			var v = t.ValueAt( pos );
			if ( v is LuaTable sub )
			{
				seen ??= new Dictionary<object, LuaTable>();
				seen[t] = copy;
				if ( seen.TryGetValue( sub, out var have ) ) v = have;
				else v = Copy( sub, seen, depth + 1 );
			}
			if ( raw ) copy.RawSet( k, v ); else LuaOps.SetIndex( copy, k, v );
		}
		return copy;
	}

	/// <summary>The module's local TableInherit: copies what t lacks from its base.</summary>
	public static void Inherit( LuaTable t, LuaTable from, int depth )
	{
		if ( depth > 80 ) throw new LuaError( "stack overflow (TableInherit)" );
		int pos = -1;
		while ( ( pos = from.NextPosition( pos ) ) >= 0 )
		{
			var k = from.KeyAt( pos );
			var have = t.RawGet( k );
			if ( have is null && t.Meta is not null ) have = LuaOps.Index( t, k );
			if ( have is null )
			{
				if ( t.Meta is null ) t.RawSet( k, from.ValueAt( pos ) ); else LuaOps.SetIndex( t, k, from.ValueAt( pos ) );
			}
			else if ( have is LuaTable a && from.ValueAt( pos ) is LuaTable b && !( k is string s && s == "BaseClass" ) ) Inherit( a, b, depth + 1 );
		}
		if ( t.Meta is null ) t.RawSet( "BaseClass", from ); else LuaOps.SetIndex( t, "BaseClass", from );
	}
}

/// <summary>AddCSLuaFile and friends that need no behaviour yet.</summary>
public sealed class GmcNoopFn : LuaFunction
{
	readonly string _name;
	public GmcNoopFn( string name ) { _name = name; }
	public override string Name => _name;
	public override object Invoke0() { LuaOps.S.Multi = LuaOps.Empty; return null; }
	public override object Invoke1( object a ) { LuaOps.S.Multi = LuaOps.Empty; return null; }
	public override object InvokeN( object[] args ) { LuaOps.S.Multi = LuaOps.Empty; return null; }
}

public static class GmcLoader
{
	/// <summary>Collapses "a/./b/../c" and doubled slashes.</summary>
	public static string Normalize( string path )
	{
		var parts = new List<string>();
		foreach ( var p in path.Split( '/' ) )
		{
			if ( p == "" || p == "." ) continue;
			if ( p == ".." ) { if ( parts.Count > 0 ) parts.RemoveAt( parts.Count - 1 ); continue; }
			parts.Add( p );
		}
		return string.Join( "/", parts );
	}

	/// <summary>The addon id a chunk name ("128089118/lua/weapons/x.lua") starts with.</summary>
	public static string AddonOf( string chunk )
	{
		var slash = chunk.IndexOf( '/' );
		return slash < 0 ? chunk : chunk.Substring( 0, slash );
	}

	public static List<GmcFileEntry> ParseIndex( string text )
	{
		GmcState.Box.AddonTitles.Clear();
		var files = new List<GmcFileEntry>();
		var enabled = new HashSet<string>();
		var lines = text.Split( '\n' );
		if ( lines.Length == 0 || lines[0].Trim() != "GMC1" ) return files;
		foreach ( var line in lines )
		{
			var f = line.Split( '\t' );
			if ( f[0] == "A" && f.Length >= 4 && f[2] == "1" ) { enabled.Add( f[1] ); GmcState.Box.AddonTitles[f[1]] = f[3].Trim(); }
			else if ( f[0] == "F" && f.Length >= 9 && enabled.Contains( f[1] ) )
			{
				files.Add( new GmcFileEntry
				{
					Addon = f[1], Csx = f[2], Chunk = f[3], Realm = f[4], Run = f[5] == "1",
					Order = int.Parse( f[6] ), Kind = f[7], Lua = f[8]
				} );
			}
		}
		return files;
	}

	public static LuaEnv NewEnv( string realm )
	{
		var env = EmptyEnv( realm );
		GmcApi.Install( env );
		AddFileFunctions( env );
		return env;
	}

	public static LuaEnv EmptyEnv( string realm )
	{
		var env = new LuaEnv();
		env.Realm = realm;
		env.G.RawSet( "SERVER", LuaOps.Bool( realm == "server" ) );
		env.G.RawSet( "CLIENT", LuaOps.Bool( realm != "server" ) );
		env.G.RawSet( "MENU_DLL", LuaOps.False );
		return env;
	}

	public static void AddFileFunctions( LuaEnv env )
	{
		env.G.RawSet( "include", new GmcIncludeFn( env ) );
		env.G.RawSet( "require", new GmcRequireFn( env ) );
	}

	/// <summary>Runs one chunk in a Lua state, tracking it for include(). Throws LuaError.</summary>
	public static object RunChunk( LuaEnv env, string chunkName )
	{
		var box = GmcState.Box;
		var chunk = LuaRegistry.Get( chunkName );
		if ( chunk is null ) throw new LuaError( "chunk '" + chunkName + "' is not loaded" );
		box.ChunkStack.Add( chunkName );
		try
		{
			var fn = chunk.Load( env );
			var first = LuaOps.Call0( fn );
			return first;
		}
		finally
		{
			box.ChunkStack.RemoveAt( box.ChunkStack.Count - 1 );
		}
	}

	/// <summary>The name an addon file is loaded under: always *.server.csx, which the engine doesn't send to guests.</summary>
	public static string HostName( GmcFileEntry f )
	{
		var name = "gmodcompat/addons/" + f.Addon + "/" + f.Csx;
		return name.EndsWith( ".server.csx" ) ? name : name.Substring( 0, name.Length - 4 ) + ".host.server.csx";
	}

	/// <summary>
	/// The C# the host loads so guests get the spawn menu's contents. It declares a class although it needs none:
	/// a file that adds a class is published next to the others (30 ms), one that only has statements, or that
	/// replaces a loaded file, makes the engine rebuild every script and migrate every object (3 s here).
	/// </summary>
	public static string MenuSource( string menuText, int number )
	{
		var sb = new System.Text.StringBuilder();
		sb.Append( "public sealed class GmcMenuData" + number + " { }\n" );
		sb.Append( "GmcState.Box.MenuText = \"" );
		foreach ( var ch in menuText )
		{
			if ( ch == '\\' ) sb.Append( "\\\\" );
			else if ( ch == '"' ) sb.Append( "\\\"" );
			else if ( ch < ' ' || ch > '~' ) sb.Append( "\\u" + ( (int)ch ).ToString( "X4" ) );   // some (U+0085) would end the literal
			else sb.Append( ch );
		}
		sb.Append( "\";\n" );
		return sb.ToString();
	}
}

/// <summary>
/// The loader's engine. One per scene; spawn "GMod Compat Loader" to add it. Does at most one
/// step per frame so a big addon set never freezes the game.
/// </summary>
public sealed class GmcDriver : Component, Global.IPlayerEvents, Global.IConnectionEvents, Global.ISpawnEvents
{
	protected override void OnStart()
	{
		var box = GmcState.Box;
		// Only a live driver that is still working keeps a new one out. The box outlives a play session, so a
		// phase left at "failed", or at "loading" by stopping play half way, must not block the next start.
		if ( ( box.Phase == "loading" || box.Phase == "running" ) && box.Driver.IsValid() && box.Driver != GameObject ) return;
		box.Driver = GameObject;
		box.Phase = "loading";
		box.Errors.Clear();
		box.Log.Clear();
		box.Ran = 0;
		box.Started = false;
		box.Registered.Clear();
		box.WeaponAddon.Clear();
		GmcSpawnMenu.Clear( box );
		box.IconsPending = false;
		box.ServerGroup = "";
		box.ClientGroup = "";
		box.NewEnv = null;
		box.ServerEnv = null;      // a new start means fresh Lua states
		GmcApi.State.Commands.Clear();
		box.ClientEnv = null;
		box.Files = null;
		box.Steps = null;
		box.LoadIndex = 0;
		box.RunIndex = 0;
		box.PartFn = null;
		box.MenuApplied = null;
		box.UnitFiles.Clear();
		box.UnitText.Clear();
		box.Carry = null;
		box.UnitCount = 0;
		box.UnitAddon = null;
		box.UnitName = null;
		box.Singles.Clear();
		box.Blank.Clear();
		box.Stage = 0;
		box.Classes.Clear();
		box.StockOnLoaded.Clear();
		box.KeepClasses = false;
		box.MergedClasses.Clear();
		box.Clock.Phase = "";
		box.Clock.Slowest.Clear();
		box.Timing.Clear();
		if ( !Networking.IsHost ) box.Phase = "guest";
		box.Log.Add( "driver started, host=" + Networking.IsHost );
		// GMod's models and sounds are reached through the mount. Started here so they are ready by the time a weapon is used.
		var mounting = Sandbox.Mounting.Directory.Mount( "gmod" );
	}

	protected override void OnUpdate()
	{
		var box = GmcState.Box;
		try
		{
			if ( box.Phase == "loading" || box.Phase == "running" || box.Clock.Phase != "" )
				box.Clock.Frame( box.Phase == "loading" ? ( box.Files is not null && box.LoadIndex >= box.Files.Count && box.Steps is null && box.UnitFiles.Count == 0 && box.UnitName is null ? "preparing" : "loading" )
					: box.Phase == "running" ? ( box.Stage == 0 ? "running" : "finishing" ) : box.Phase == "done" && !box.Started ? "starting" : "", box.Timing );
			if ( box.Phase == "loading" ) Load( box );
			else if ( box.Phase == "running" ) Run( box );
			else if ( box.Phase == "guest" ) GuestTick( box );
			else if ( box.Phase == "done" && ( box.ServerEnv is not null || box.ClientEnv is not null ) ) Tick( box );
		}
		catch ( Exception e )
		{
			// A bug in the loader itself must never repeat every frame.
			box.Errors.Add( "driver failed in phase " + box.Phase + ": " + e.Message );
			Log.Error( "[gmodcompat] driver: " + e );
			box.Phase = "failed";
		}
	}

	void Load( GmcBox box )
	{
		if ( box.Files is null )
		{
			if ( !FileSystem.Data.FileExists( GmcLoaderConfig.IndexPath ) )
			{
				box.Log.Add( "no index.txt: nothing to load (run the picker first)" );
				box.Phase = "done";
				return;
			}
			var text = FileSystem.Data.ReadAllText( GmcLoaderConfig.IndexPath );
			box.Files = GmcLoader.ParseIndex( text );
			box.Log.Add( "index read: " + box.Files.Count + " files" );
			return;
		}

		// One LoadFile per frame at most, and in frames that did nothing else: it can't be interrupted.
		if ( box.UnitName is not null ) { CheckUnit( box ); return; }
		if ( box.Blank.Count > 0 )
		{
			var old = box.Blank[box.Blank.Count - 1];
			box.Blank.RemoveAt( box.Blank.Count - 1 );
			box.UnitMarks.Remove( old );
			foreach ( var chunk in box.UnitOf.Keys.ToList() ) if ( box.UnitOf[chunk] == old ) box.UnitOf.Remove( chunk );
			box.Clock.What = "emptying " + old;
			Game.Scripting.LoadFile( old, "// replaced\n" );
			return;
		}
		if ( box.Singles.Count > 0 )
		{
			var f = box.Singles[0];
			box.Singles.RemoveAt( 0 );
			LoadSingle( box, f );
			return;
		}
		while ( !box.Clock.Spent() )
		{
			if ( box.Carry is null && box.LoadIndex < box.Files.Count )
			{
				var f = box.Files[box.LoadIndex];
				try { box.Carry = FileSystem.Data.ReadAllText( "gmodcompat/addons/" + f.Addon + "/" + f.Csx ); }
				catch ( Exception ) { box.Carry = null; }
				if ( box.Carry is null )             // ReadAllText gives null for a missing file
				{
					box.Errors.Add( f.Chunk + ": can't read " + f.Csx );
					box.Files.RemoveAt( box.LoadIndex );
					continue;
				}
			}
			// An addon's units hold only its own files, so changing the installed list leaves the other addons' alone.
			if ( box.Carry is null && box.LoadIndex < box.Files.Count ) continue;
			if ( box.UnitFiles.Count > 0 && ( box.Carry is null || box.UnitText.Length + box.Carry.Length > 400000 || box.UnitFiles.Count >= 50 || box.UnitFiles[0].Addon != box.Files[box.LoadIndex].Addon ) )
			{
				LoadUnit( box );
				return;
			}
			if ( box.Carry is null )
			{
				Prepare( box );
				return;
			}
			box.UnitFiles.Add( box.Files[box.LoadIndex++] );
			box.UnitText.Append( box.Carry );
			box.UnitText.Append( '\n' );
			box.Carry = null;
		}
	}

	/// <summary>
	/// Loads the joined files as one script. Its classes may still be in another unit of an earlier start (the
	/// installed list changed while the editor stayed open): those are emptied first, or the names would clash.
	/// </summary>
	static void LoadUnit( GmcBox box )
	{
		var addon = box.UnitFiles[0].Addon;
		if ( addon != box.UnitAddon ) { box.UnitAddon = addon; box.UnitIndex = 0; }
		var name = "gmodcompat/addons/" + addon + "/unit_" + box.UnitIndex.ToString( "D3" ) + ".server.csx";
		// The last statement tells CheckUnit that everything before it was accepted and ran.
		var mark = box.UnitText.Length + ":" + box.UnitText.ToString().GetHashCode();
		if ( box.Rejected.Contains( mark ) )
		{
			foreach ( var f in box.UnitFiles ) box.Singles.Add( f );
			box.UnitIndex++;
			box.UnitFiles.Clear();
			box.UnitText.Clear();
			return;
		}
		foreach ( var f in box.UnitFiles )
			if ( box.UnitOf.TryGetValue( f.Chunk, out var old ) && old != name && !box.Blank.Contains( old ) ) box.Blank.Add( old );
		if ( box.Blank.Count > 0 ) return;

		var src = box.UnitText.Append( "GmcState.Box.UnitMarks[\"" + name + "\"] = \"" + mark + "\";\n" ).ToString();
		// Everything is written down before LoadFile: what this method sets afterwards can get lost.
		foreach ( var f in box.UnitFiles ) box.UnitOf[f.Chunk] = name;
		box.UnitCount++;
		box.UnitIndex++;
		box.UnitText.Clear();
		box.UnitName = name;
		box.UnitMark = mark;
		box.Clock.What = name + ", " + box.UnitFiles.Count + " files, " + src.Length + " characters";
		box.UnitPublished = true;
		var r = Game.Scripting.LoadFile( name, src );
		if ( !r.Published ) box.UnitPublished = false;       // nothing was replaced, so this isn't lost
	}

	/// <summary>The frame after a unit: if it was rejected, or stopped half way, its files are loaded one by one, so only the broken one is lost.</summary>
	static void CheckUnit( GmcBox box )
	{
		var name = box.UnitName;
		box.UnitName = null;
		if ( !box.UnitMarks.TryGetValue( name, out var mark ) || mark != box.UnitMark )
		{
			box.Log.Add( name + " was rejected: loading its " + box.UnitFiles.Count + " files one by one" );
			box.Rejected.Add( box.UnitMark );
			if ( box.UnitPublished ) box.Blank.Add( name );
			foreach ( var f in box.UnitFiles ) { box.UnitOf.Remove( f.Chunk ); box.Singles.Add( f ); }
		}
		box.UnitFiles.Clear();
	}

	static void LoadSingle( GmcBox box, GmcFileEntry f )
	{
		var name = GmcLoader.HostName( f );
		box.UnitOf[f.Chunk] = name;
		box.Clock.What = name;
		var r = Game.Scripting.LoadFile( name, FileSystem.Data.ReadAllText( "gmodcompat/addons/" + f.Addon + "/" + f.Csx ) );
		if ( r.Success ) return;
		// No lambda here: LoadFile has just ended the generation it would belong to.
		var why = "";
		foreach ( var d in r.Diagnostics ) { var line = "" + d; if ( line.IndexOf( "gmodcompat/" ) >= 0 ) why += ( why == "" ? "" : " | " ) + line; }
		if ( why != "" ) box.Errors.Add( f.Chunk + ": " + why );
	}

	/// <summary>All files are loaded: makes the Lua states, one per frame, then the list of files to run.</summary>
	void Prepare( GmcBox box )
	{
		var t0 = box.Clock.Watch.Elapsed.TotalMilliseconds;
		if ( box.ClientEnv is null )
		{
			var realm = box.ServerEnv is null ? "server" : "client";
			if ( box.NewEnv is null ) { box.NewEnv = GmcLoader.EmptyEnv( realm ); box.NewEnvPart = 0; }
			else if ( box.NewEnvPart < 6 ) GmcApi.InstallPart( box.NewEnv, box.NewEnvPart++ );
			else
			{
				GmcLoader.AddFileFunctions( box.NewEnv );
				if ( box.ServerEnv is null ) box.ServerEnv = box.NewEnv; else box.ClientEnv = box.NewEnv;
				box.NewEnv = null;
			}
			box.Clock.Note( realm + " state part " + box.NewEnvPart, t0 );
			return;
		}
		box.Log.Add( "loaded " + box.Files.Count + " files in " + box.UnitCount + " units" );
		try { BuildSteps( box ); }
		catch ( Exception e )
		{
			box.Errors.Add( "BuildSteps failed: " + e.Message );
			box.Phase = "done";
			return;
		}
		box.Clock.Note( "run plan", t0 );
		box.Phase = "running";
	}

	/// <summary>The SWEP/ENT group a file belongs to, e.g. lua/weapons/foo/init.lua and lua/weapons/foo.lua -> weapons/foo.</summary>
	static void GroupOf( GmcFileEntry f, out string group, out string kind, out string name )
	{
		group = ""; kind = f.Kind; name = "";
		if ( f.Kind != "weapon" && f.Kind != "entity" && f.Kind != "effect" && f.Kind != "stool" ) return;
		var parts = f.Lua.Split( '/' );          // lua / weapons / foo / init.lua
		if ( f.Kind == "stool" ) { group = "stool:" + f.Lua; name = parts[parts.Length - 1].Replace( ".lua", "" ); return; }
		name = parts.Length == 3 ? parts[2].Replace( ".lua", "" ) : parts[2];
		group = f.Kind + ":" + name;
	}

	void BuildSteps( GmcBox box )
	{
		box.ChunkByPath.Clear();
		foreach ( var f in box.Files )
			if ( f.Lua.StartsWith( "lua/" ) ) box.ChunkByPath[f.Lua.Substring( 4 )] = f.Chunk;   // later addons win

		box.Steps = new List<GmcRunStep>();

		// GMod's own Lua first, in the order the packager lists it (kind "base").
		foreach ( var f in box.Files.Where( f => f.Kind == "base" ).OrderBy( f => f.Order ) )
		{
			box.Steps.Add( new GmcRunStep { Realm = "server", Chunk = f.Chunk, Lua = f.Lua, Group = "", Kind = "base", Name = "" } );
			box.Steps.Add( new GmcRunStep { Realm = "client", Chunk = f.Chunk, Lua = f.Lua, Group = "", Kind = "base", Name = "" } );
		}

		var run = box.Files.Where( f => f.Run && f.Kind != "base" ).OrderBy( f => f.Order ).ThenBy( f => f.Addon ).ThenBy( f => f.Lua ).ToList();
		foreach ( var f in run ) AddSteps( box, f );
		box.Log.Add( "run plan: " + box.Steps.Count + " steps" );
	}

	static void AddSteps( GmcBox box, GmcFileEntry f )
	{
		GroupOf( f, out var group, out var kind, out var name );
		if ( f.Realm != "client" ) box.Steps.Add( new GmcRunStep { Realm = "server", Chunk = f.Chunk, Lua = f.Lua, Group = group, Kind = kind, Name = name } );
		if ( f.Realm != "server" ) box.Steps.Add( new GmcRunStep { Realm = "client", Chunk = f.Chunk, Lua = f.Lua, Group = group, Kind = kind, Name = name } );
	}

	// ---- SWEP / ENT scaffolding ------------------------------------------------------------

	/// <summary>GMod runs each weapon/entity folder with a global SWEP/ENT table, then registers it.</summary>
	static void EnterGroup( LuaEnv env, GmcRunStep step )
	{
		var t = new LuaTable();
		string global = null;
		if ( step.Kind == "weapon" )
		{
			global = "SWEP";
			t.RawSet( "Primary", new LuaTable() );
			t.RawSet( "Secondary", new LuaTable() );
			t.RawSet( "Folder", "weapons/" + step.Name );
		}
		else if ( step.Kind == "entity" ) { global = "ENT"; t.RawSet( "Folder", "entities/" + step.Name ); }
		else if ( step.Kind == "effect" ) global = "EFFECT";
		else if ( step.Kind == "stool" ) global = "TOOL";
		if ( global is null ) return;
		t.RawSet( "ClassName", step.Name );
		env.SetGlobal( global, t );
	}

	static void LeaveGroup( GmcBox box, LuaEnv env, string group )
	{
		if ( group == "" ) return;
		var kind = group.Substring( 0, group.IndexOf( ':' ) );
		var name = group.Substring( group.IndexOf( ':' ) + 1 );
		var global = kind == "weapon" ? "SWEP" : kind == "entity" ? "ENT" : kind == "effect" ? "EFFECT" : "TOOL";
		var t = env.GetGlobal( global ) as LuaTable;
		env.SetGlobal( global, null );
		if ( t is null ) return;
		try
		{
			var lib = env.GetGlobal( kind == "weapon" ? "weapons" : "scripted_ents" ) as LuaTable;
			var reg = lib?.RawGetStr( "Register" );
			if ( kind == "weapon" || kind == "entity" )
			{
				if ( reg is null ) throw new LuaError( ( kind == "weapon" ? "weapons" : "scripted_ents" ) + ".Register is not available" );
				LuaOps.Call2( reg, t, name );
			}
			if ( kind == "effect" && env.Realm == "client" ) GmcEngine.State.Effects[name.ToLowerInvariant()] = t;
			box.Registered.Add( ( env.Realm ) + " " + kind + " " + name );
		}
		catch ( LuaError e )
		{
			box.Errors.Add( env.Realm + " register " + kind + " " + name + ": " + e.Traceback() );
			Log.Warning( "[gmodcompat] register " + kind + " " + name + ": " + e.Traceback() );
		}
	}

	void Run( GmcBox box )
	{
		while ( box.RunIndex < box.Steps.Count )
		{
			var t0 = box.Clock.Watch.Elapsed.TotalMilliseconds;
			var step = box.Steps[box.RunIndex];
			var part = box.PartFn is null ? 0 : box.PartIndex;
			RunStep( box, step );
			if ( box.PartFn is null ) box.RunIndex++;
			box.Clock.Note( step.Realm + " " + step.Chunk + ( box.PartFn is null && part == 0 ? "" : " part " + ( part + 1 ) ), t0 );
			if ( box.Clock.Spent() ) return;
		}
		Finish( box );
	}

	/// <summary>After the last Lua file: base classes, spawn menu slots and rows, report. A slice per frame.</summary>
	void Finish( GmcBox box )
	{
		var t0 = box.Clock.Watch.Elapsed.TotalMilliseconds;
		if ( box.Stage == 0 )
		{
			LeaveGroup( box, box.ServerEnv, box.ServerGroup );
			LeaveGroup( box, box.ClientEnv, box.ClientGroup );
			box.ServerGroup = "";
			box.ClientGroup = "";
			box.Log.Add( "done: ran " + box.Ran + ", errors " + box.Errors.Count + ", registered " + box.Registered.Count );
			PlanClasses( box, box.ServerEnv, "weapons" );
			PlanClasses( box, box.ClientEnv, "weapons" );
			PlanClasses( box, box.ServerEnv, "scripted_ents" );
			PlanClasses( box, box.ClientEnv, "scripted_ents" );
			box.KeepClasses = true;
			box.Stage = 1;
			return;
		}
		if ( box.Stage == 1 )
		{
			while ( box.ClassIndex < box.Classes.Count )
			{
				t0 = box.Clock.Watch.Elapsed.TotalMilliseconds;
				var c = box.Classes[box.ClassIndex++];
				if ( c.Name is null ) CallLibrary( c.Env, c.Lib, "OnLoaded" ); else SetBaseClass( box, c );
				box.Clock.Note( c.Env.Realm + " " + c.Lib + " " + ( c.Name ?? "OnLoaded" ), t0 );
				if ( box.Clock.Spent() ) return;
			}
			box.Stage = 2;
			return;
		}
		if ( box.Stage == 2 )
		{
			// Reads the slot files ahead, a few per frame; filling them (GmcMenu.Update) then finds them in memory.
			while ( box.SlotIndex < 500 )
			{
				var i = box.SlotIndex++;
				GameResource.Load<ScriptedEntity>( i < 400 ? GmcSwep.SlotPath( i ) : GmcEnts.SlotPath( i - 400 ) );
				if ( box.Clock.Spent() ) return;
			}
			box.Stage = 3;
			return;
		}
		// The slots are filled from MenuText in the next frame (GmcMenu.Update).
		try { box.MenuText = GmcMenu.Build( box ); }
		catch ( Exception e ) { box.Errors.Add( "filling spawn slots: " + e.Message ); }
		box.KeepClasses = false;
		box.MergedClasses.Clear();
		box.Classes.Clear();
		box.Clock.Note( "spawn menu rows", t0 );
		WriteReport( box );
		box.Phase = "done";
		if ( box.MenuText is not null ) SendMenu( box );
	}

	/// <summary>Lists the classes a library's OnLoaded would go through (if an addon replaced OnLoaded, that is called instead).</summary>
	static void PlanClasses( GmcBox box, LuaEnv env, string lib )
	{
		box.ClassIndex = 0;
		box.SlotIndex = 0;
		var t = env.GetGlobal( lib ) as LuaTable;
		var now = t?.RawGetStr( "OnLoaded" );
		if ( now is null ) return;
		LuaTable all = null;
		if ( box.StockOnLoaded.TryGetValue( env.Realm + " " + lib, out var stock ) && stock == now )
		{
			try
			{
				all = lib == "weapons" ? LuaOps.Call1( ( env.GetGlobal( "list" ) as LuaTable )?.RawGetStr( "GetForEdit" ), "Weapon" ) as LuaTable
					: LuaOps.Call0( t.RawGetStr( "GetList" ) ) as LuaTable;
			}
			catch ( LuaError ) { all = null; }
		}
		if ( all is null ) { box.Classes.Add( new GmcClassStep { Env = env, Lib = lib } ); return; }
		int pos = -1;
		while ( ( pos = all.NextPosition( pos ) ) >= 0 )
			if ( all.KeyAt( pos ) is string name ) box.Classes.Add( new GmcClassStep { Env = env, Lib = lib, Name = name } );
	}

	/// <summary>baseclass.Set( name, lib.Get( name ) ), what OnLoaded does for every class.</summary>
	static void SetBaseClass( GmcBox box, GmcClassStep c )
	{
		try
		{
			var lib = c.Env.GetGlobal( c.Lib ) as LuaTable;
			if ( LuaOps.Call1( lib.RawGetStr( "GetStored" ), c.Name ) is null ) return;      // only in the spawn list
			var merged = LuaOps.Call1( lib.RawGetStr( "Get" ), c.Name ) as LuaTable;
			if ( merged is null ) return;
			LuaOps.Call2( ( c.Env.GetGlobal( "baseclass" ) as LuaTable )?.RawGetStr( "Set" ), c.Name, merged );
			// Only read from (GmcSwep.MenuRows), so sharing the table with baseclass is fine.
			if ( c.Lib == "weapons" ) box.MergedClasses[c.Env.Realm + " " + c.Name] = merged;
		}
		catch ( LuaError e )
		{
			box.Errors.Add( c.Lib + ".OnLoaded " + c.Name + ": " + e.Traceback() );
			Log.Warning( "[gmodcompat] " + c.Lib + ".OnLoaded " + c.Name + ": " + e.Traceback() );
		}
	}

	/// <summary>
	/// Hands the spawn menu's rows to the guests as a script, which also reaches those who join later. Nothing may
	/// follow the LoadFile: this method's own script generation can have ended with it.
	/// </summary>
	static void SendMenu( GmcBox box )
	{
		// A new file for a new text (the last one in name order wins on a guest): changing one is slow, see MenuSource.
		if ( box.MenuSent != box.MenuText ) { box.MenuSent = box.MenuText; box.MenuCount++; }
		Game.Scripting.LoadFile( "gmodcompat/menu_" + box.MenuCount.ToString( "D4" ) + ".csx", GmcLoader.MenuSource( box.MenuText, box.MenuCount ) );
	}

	/// <summary>Runs one file, or one part of a big one (then PartFn stays set until its last part).</summary>
	void RunStep( GmcBox box, GmcRunStep step )
	{
		if ( box.PartFn is not null ) { RunPart( box, step ); return; }
		bool server = step.Realm == "server";
		var env = server ? box.ServerEnv : box.ClientEnv;

		var current = server ? box.ServerGroup : box.ClientGroup;
		if ( current != step.Group )
		{
			LeaveGroup( box, env, current );
			if ( step.Group != "" ) EnterGroup( env, step );
			if ( server ) box.ServerGroup = step.Group; else box.ClientGroup = step.Group;
		}

		if ( step.Kind != "base" ) WatchLibraries( box, env );
		if ( step.Kind == "weapon" ) box.WeaponAddon[step.Name.ToLowerInvariant()] = GmcLoader.AddonOf( step.Chunk );

		try
		{
			var parts = LuaRegistry.Get( step.Chunk + "#parts" );
			if ( parts is not null )
			{
				box.PartFn = parts.Load( env );
				box.PartIndex = 0;
				RunPart( box, step );
				return;
			}
			GmcLoader.RunChunk( env, step.Chunk );
			box.Ran++;
		}
		catch ( Exception e ) { StepFailed( box, step, e ); }
	}

	static void RunPart( GmcBox box, GmcRunStep step )
	{
		var fn = box.PartFn;
		box.ChunkStack.Add( step.Chunk );
		try
		{
			box.PartIndex++;
			if ( LuaOps.Truthy( fn.Invoke0() ) ) return;      // runs the next part: true while there are more
			box.PartFn = null;
			box.Ran++;
		}
		catch ( Exception e )
		{
			box.PartFn = null;
			StepFailed( box, step, e );
		}
		finally { box.ChunkStack.RemoveAt( box.ChunkStack.Count - 1 ); }
	}

	static void StepFailed( GmcBox box, GmcRunStep step, Exception e )
	{
		var what = e is LuaError le ? le.Traceback() : "host exception " + e.Message;
		box.Errors.Add( step.Realm + " " + step.Lua + ": " + what );
		Log.Warning( "[gmodcompat] " + step.Lua + ": " + what );
	}

	/// <summary>Once GMod's modules have defined them: GmcRegisterFn in front of weapons.Register, and the C# versions of weapons.Get and table.Copy.</summary>
	static void WatchLibraries( GmcBox box, LuaEnv env )
	{
		var lib = env.GetGlobal( "weapons" ) as LuaTable;
		if ( lib?.RawGetStr( "Register" ) is LuaFunction reg && reg is not GmcRegisterFn )
			lib.RawSet( "Register", new GmcRegisterFn( reg ) );
		if ( box.StockOnLoaded.ContainsKey( env.Realm + " weapons" ) || lib is null ) return;
		if ( lib.RawGetStr( "OnLoaded" ) is not LuaFunction loaded ) return;
		box.StockOnLoaded[env.Realm + " weapons"] = loaded;
		if ( ( env.GetGlobal( "scripted_ents" ) as LuaTable )?.RawGetStr( "OnLoaded" ) is LuaFunction ents ) box.StockOnLoaded[env.Realm + " scripted_ents"] = ents;
		if ( lib.RawGetStr( "Get" ) is LuaFunction get ) lib.RawSet( "Get", new GmcWeaponGetFn( env, lib, get ) );
		if ( env.GetGlobal( "table" ) is LuaTable tab && tab.RawGetStr( "Copy" ) is LuaFunction copy ) tab.RawSet( "Copy", new GmcTableCopyFn( copy ) );
	}

	static void CallLibrary( LuaEnv env, string lib, string fn )
	{
		if ( env is null ) return;
		try
		{
			var f = ( env.GetGlobal( lib ) as LuaTable )?.RawGetStr( fn );
			if ( f is not null ) LuaOps.Call0( f );
		}
		catch ( LuaError e )
		{
			GmcState.Box.Errors.Add( lib + "." + fn + ": " + e.Traceback() );
			Log.Warning( "[gmodcompat] " + lib + "." + fn + ": " + e.Traceback() );
		}
	}

	/// <summary>gmodcompat/report.txt: what failed and which GMod functions are not supported (the picker reads it).</summary>
	static void WriteReport( GmcBox box )
	{
		try
		{
			var lines = new List<string>();
			lines.Add( "ran " + box.Ran + " files, " + box.Errors.Count + " errors, registered " + box.Registered.Count );
			foreach ( var env in new[] { box.ServerEnv, box.ClientEnv } )
			{
				if ( env is null ) continue;
				foreach ( var n in GmcApi.State.For( env ).Unsupported ) lines.Add( "unsupported\t" + env.Realm + "\t" + n );
			}
			foreach ( var e in box.Errors ) lines.Add( "error\t" + e.Replace( "\n", " | " ) );
			FileSystem.Data.WriteAllText( "gmodcompat/report.txt", string.Join( "\n", lines ) );
		}
		catch ( Exception e ) { Log.Warning( "[gmodcompat] could not write the report: " + e.Message ); }
	}

	// ---- running game: hooks, timers, net ---------------------------------------------------

	/// <summary>hook.Run( name, ... ) in one Lua state; errors are logged, never thrown.</summary>
	public static object RunHook( LuaEnv env, string name ) => RunHookN( env, name, LuaOps.Empty );
	public static object RunHook( LuaEnv env, string name, object a ) => RunHookN( env, name, new object[] { a } );

	public static object RunHookN( LuaEnv env, string name, object[] args )
	{
		if ( env is null ) return null;
		try
		{
			var hook = env.GetGlobal( "hook" ) as LuaTable;
			var run = hook?.RawGetStr( "Run" );
			if ( run is null ) return null;
			var full = new object[args.Length + 1];
			full[0] = name;
			Array.Copy( args, 0, full, 1, args.Length );
			return LuaOps.CallN( run, full );
		}
		catch ( LuaError e )
		{
			var api = GmcApi.State.For( env );
			if ( api.ThinkErrors++ < 20 )
			{
				GmcState.Box.Errors.Add( "hook " + name + ": " + e.Traceback() );
				Log.Warning( "[gmodcompat] hook " + name + ": " + e.Traceback() );
			}
			return null;
		}
	}

	/// <summary>A guest runs no Lua: it only fills its spawn menu from what the host sent (again if that changes).</summary>
	void GuestTick( GmcBox box )
	{
		GmcApi.State.Now = Time.Now;
		GmcApi.State.Delta = Time.Delta;
		GmcMenu.Update( box );
	}

	void Tick( GmcBox box )
	{
		GmcApi.State.Now = Time.Now;
		GmcApi.State.Delta = Time.Delta;
		GmcMenu.Update( box );
		if ( !box.Started )
		{
			box.Started = true;
			RunHook( box.ServerEnv, "Initialize" );
			RunHook( box.ClientEnv, "Initialize" );
			RunHook( box.ServerEnv, "InitPostEntity" );
			RunHook( box.ClientEnv, "InitPostEntity" );
			foreach ( var p in Game.ActiveScene.GetAllComponents<Player>() )
				RunHook( box.ServerEnv, "PlayerInitialSpawn", GmcWorld.Wrap( p.GameObject ) );
		}
		GmcWorld.PumpNet();
		GmcEngine.Update();
		GmcApi.RunCommands();
		if ( box.ServerEnv is not null ) { GmcApi.RunTimers( box.ServerEnv ); RunHook( box.ServerEnv, "Think" ); RunHook( box.ServerEnv, "Tick" ); }
		if ( box.ClientEnv is not null ) { GmcApi.RunTimers( box.ClientEnv ); RunHook( box.ClientEnv, "Think" ); }
		GmcWorld.PumpNet();
	}

	/// <summary>
	/// Sandbox gives spawned weapons straight to the inventory, so a GMod slot is handled here: cancel the
	/// normal spawn, give a LuaSwep and tell it which Lua class it is.
	/// </summary>
	public void OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		var path = e.Spawner is EntitySpawner es ? es.Path : null;
		if ( path is null ) return;
		if ( GmcWeapons.State.ClassBySlot.TryGetValue( path, out var luaClass ) )
		{
			e.Cancelled = true;
			GmcSwep.Give( Player.FindForConnection( e.Player ), luaClass );
		}
		else if ( GmcEnts.State.ClassBySlot.TryGetValue( path, out var entClass ) )
		{
			e.Cancelled = true;
			if ( Networking.IsHost ) GmcEnts.SpawnAt( GmcState.Box.ServerEnv, entClass, e.Transform );
		}
	}

	/// <summary>A sound the host played for a Lua addon, on the guests' machines.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void NetSound( string path, bool script, Vector3 at, float volume, float pitch )
	{
		if ( !Networking.IsHost ) GmcSound.PlayFile( path, script, at, volume, pitch );
	}

	public void OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
	}

	// Player events: public methods, because script components only receive interface calls through those.
	public void OnPlayerSpawned( Player player )
	{
		var box = GmcState.Box;
		if ( box.Phase != "done" ) return;
		RunHook( box.ServerEnv, "PlayerSpawn", GmcWorld.Wrap( player.GameObject ) );
	}

	public void OnPlayerJoined( PlayerData data )
	{
		var box = GmcState.Box;
		if ( box.Phase != "done" ) return;
		RunHook( box.ServerEnv, "PlayerConnect", "player" );
	}
}


