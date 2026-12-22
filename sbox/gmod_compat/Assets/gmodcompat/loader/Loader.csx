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
// guests get is the spawn menu's contents, as a small script (menu.csx, see GmcMenu).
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
	public string MenuText;                               // set by menu.csx, on every machine: the spawn menu's contents (GmcMenu)
	public string MenuApplied;                            // the MenuText the slots were last filled from
	public readonly Dictionary<string, string[]> MenuRows = new();   // weapon slot path -> its row of MenuText
	public readonly List<string> Log = new();             // what happened, for tests and reports
	public readonly List<string> Errors = new();
	public LuaEnv ServerEnv, ClientEnv;
	public readonly Dictionary<string, string> ChunkByPath = new();   // "weapons/x/shared.lua" -> chunk name
	public readonly List<string> ChunkStack = new();      // chunks being run, innermost last (for include)
	public string Phase = "idle";                         // host: idle, loading, running, done; on a guest: guest
	public int Ran;
	// Loading progress. Lives here, not in the driver: a Component's private fields are reset when
	// scripts reload, and every LoadFile reloads.
	public List<GmcFileEntry> Files;
	public List<GmcRunStep> Steps;
	public int LoadIndex, RunIndex;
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
}

public static class GmcState
{
	public static readonly GmcBox Box = new();
}

public static class GmcLoaderConfig
{
	public const string IndexPath = "gmodcompat/index.txt";
	public const int LoadBytesPerFrame = 200000;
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
		var env = new LuaEnv();
		env.Realm = realm;
		env.G.RawSet( "SERVER", LuaOps.Bool( realm == "server" ) );
		env.G.RawSet( "CLIENT", LuaOps.Bool( realm != "server" ) );
		env.G.RawSet( "MENU_DLL", LuaOps.False );
		GmcApi.Install( env );
		env.G.RawSet( "include", new GmcIncludeFn( env ) );
		env.G.RawSet( "require", new GmcRequireFn( env ) );
		return env;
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

	/// <summary>The C# the host loads so guests get the spawn menu's contents.</summary>
	public static string MenuSource( string menuText )
	{
		var sb = new System.Text.StringBuilder();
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
		box.ServerEnv = null;      // a new start means fresh Lua states
		GmcApi.State.Commands.Clear();
		box.ClientEnv = null;
		box.Files = null;
		box.Steps = null;
		box.LoadIndex = 0;
		box.RunIndex = 0;
		box.MenuApplied = null;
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

		int bytes = 0;
		while ( box.LoadIndex < box.Files.Count && bytes < GmcLoaderConfig.LoadBytesPerFrame )
		{
			var f = box.Files[box.LoadIndex++];
			var src = FileSystem.Data.ReadAllText( "gmodcompat/addons/" + f.Addon + "/" + f.Csx );
			bytes += src.Length;
			var r = Game.Scripting.LoadFile( GmcLoader.HostName( f ), src );
			if ( !r.Success )
			{
				// No lambda here: LoadFile has just ended the generation it would belong to.
				var why = "";
				foreach ( var d in r.Diagnostics ) { var line = "" + d; if ( line.IndexOf( "gmodcompat/" ) >= 0 ) why += ( why == "" ? "" : " | " ) + line; }
				if ( why != "" ) box.Errors.Add( f.Chunk + ": " + why );
			}
		}
		if ( box.LoadIndex < box.Files.Count ) return;
		box.Log.Add( "loaded " + box.Files.Count + " files" );

		box.Phase = "running";
		try { BuildSteps( box ); }
		catch ( Exception e )
		{
			box.Errors.Add( "BuildSteps failed: " + e.Message );
			box.Phase = "done";
		}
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
		if ( box.ServerEnv is null ) box.ServerEnv = GmcLoader.NewEnv( "server" );
		if ( box.ClientEnv is null ) box.ClientEnv = GmcLoader.NewEnv( "client" );

		// GMod's own Lua first, in the order the packager lists it (kind "base").
		foreach ( var f in box.Files.Where( f => f.Kind == "base" ).OrderBy( f => f.Order ) )
		{
			box.Steps.Add( new GmcRunStep { Realm = "server", Chunk = f.Chunk, Lua = f.Lua, Group = "", Kind = "base", Name = "" } );
			box.Steps.Add( new GmcRunStep { Realm = "client", Chunk = f.Chunk, Lua = f.Lua, Group = "", Kind = "base", Name = "" } );
		}

		var run = box.Files.Where( f => f.Run && f.Kind != "base" ).OrderBy( f => f.Order ).ThenBy( f => f.Addon ).ThenBy( f => f.Lua ).ToList();
		foreach ( var f in run )
		{
			GroupOf( f, out var group, out var kind, out var name );
			if ( f.Realm != "client" ) box.Steps.Add( new GmcRunStep { Realm = "server", Chunk = f.Chunk, Lua = f.Lua, Group = group, Kind = kind, Name = name } );
			if ( f.Realm != "server" ) box.Steps.Add( new GmcRunStep { Realm = "client", Chunk = f.Chunk, Lua = f.Lua, Group = group, Kind = kind, Name = name } );
		}
		box.Log.Add( "run plan: " + box.Steps.Count + " steps" );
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
		if ( box.RunIndex >= box.Steps.Count )
		{
			LeaveGroup( box, box.ServerEnv, box.ServerGroup );
			LeaveGroup( box, box.ClientEnv, box.ClientGroup );
			box.ServerGroup = "";
			box.ClientGroup = "";
			box.Log.Add( "done: ran " + box.Ran + ", errors " + box.Errors.Count + ", registered " + box.Registered.Count );
			box.Phase = "done";
			CallLibrary( box.ServerEnv, "weapons", "OnLoaded" );
			CallLibrary( box.ClientEnv, "weapons", "OnLoaded" );
			CallLibrary( box.ServerEnv, "scripted_ents", "OnLoaded" );
			CallLibrary( box.ClientEnv, "scripted_ents", "OnLoaded" );
			try
			{
				var menu = GmcMenu.Build( box );
				// The script sets MenuText on every guest, also those who join later. The slots are filled from it in
				// the next frame (GmcMenu.Update), here too: what this method writes after LoadFile can get lost.
				box.MenuText = menu;
				var sent = Game.Scripting.LoadFile( "gmodcompat/menu.csx", GmcLoader.MenuSource( menu ) );
				foreach ( var d in sent.Diagnostics ) { var line = "" + d; if ( line.IndexOf( "gmodcompat/menu" ) >= 0 ) box.Errors.Add( "menu.csx: " + line ); }
			}
			catch ( Exception e ) { box.Errors.Add( "filling spawn slots: " + e.Message ); }
			WriteReport( box );
			return;
		}

		var step = box.Steps[box.RunIndex];
		box.RunIndex++;
		bool server = step.Realm == "server";
		var env = server ? box.ServerEnv : box.ClientEnv;

		var current = server ? box.ServerGroup : box.ClientGroup;
		if ( current != step.Group )
		{
			LeaveGroup( box, env, current );
			if ( step.Group != "" ) EnterGroup( env, step );
			if ( step.Kind != "base" ) WatchRegister( env );
			if ( server ) box.ServerGroup = step.Group; else box.ClientGroup = step.Group;
		}

		if ( step.Kind == "weapon" ) box.WeaponAddon[step.Name.ToLowerInvariant()] = GmcLoader.AddonOf( step.Chunk );

		try
		{
			GmcLoader.RunChunk( env, step.Chunk );
			box.Ran++;
		}
		catch ( LuaError e )
		{
			box.Errors.Add( step.Realm + " " + step.Lua + ": " + e.Traceback() );
			Log.Warning( "[gmodcompat] " + step.Lua + ": " + e.Traceback() );
		}
		catch ( Exception e )
		{
			box.Errors.Add( step.Realm + " " + step.Lua + ": host exception " + e.Message );
			Log.Warning( "[gmodcompat] " + step.Lua + ": " + e.Message );
		}
	}

	/// <summary>Puts GmcRegisterFn in front of weapons.Register, once GMod's module has defined it.</summary>
	static void WatchRegister( LuaEnv env )
	{
		var lib = env.GetGlobal( "weapons" ) as LuaTable;
		if ( lib?.RawGetStr( "Register" ) is LuaFunction reg && reg is not GmcRegisterFn )
			lib.RawSet( "Register", new GmcRegisterFn( reg ) );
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


