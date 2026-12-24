//
// The busiest functions of ARC9's weapon base in C#: its statistics (GetProcessedValue, GetValue, RunHook,
// GetFinalAttTable), where a shot goes (GetShootPos, GetShootDir, the sway, turning around a point) and DoBodygroups.
//
// This file is for one addon on purpose. ARC9 is the base of hundreds of weapons, and it works out about 50 statistics a
// frame from its attachments, each from up to a dozen conditions. In translated Lua these functions took half of the
// frame, spent on joining names, asking tables and small calls, which no general change makes much cheaper. Everything
// here follows ARC9's files step by step and keeps its results in the same tables of the weapon, so the addon's own
// resets work as before. A function is only replaced when the file it is in is exactly the one this was written from
// (GmcArcState.Files, compared with what the packager wrote on top of the translated file): after an update of ARC9 its
// own Lua runs again, until this file is checked against the new one. Check: GmcArcCheck.
//

/// <summary>The names ARC9 joins from a statistic and a condition.</summary>
public sealed class GmcArcKey
{
	public string Val, Condition, Plain, Priority, Over, OverPriority, Add, Mult, Hook, Event;
}

/// <summary>A statistic's names under the conditions GetProcessedValue goes through.</summary>
public sealed class GmcArcVal
{
	public GmcArcKey Plain, First, Even, Odd, Empty, EmptyUbgl, Reload, EvenReload, OddReload, Bipod, Sighted, Sights, HipFire, Hot, Heated, Melee, Shooting,
		Recoil, MidAir, Sprint, Crouch, Move, Toss, Silenced, Ubgl;
}

/// <summary>An attachment table that GetFinalAttTable handed out, while what it was made from stays the same.</summary>
public sealed class GmcArcAtt
{
	public LuaTable From, Made;
	public object Toggle;
}

/// <summary>The attachments, elements... that have a statistic under one of its names, in ARC9's order. The weapon itself is always asked.</summary>
public sealed class GmcArcHits
{
	public readonly List<LuaTable> Raw = new(), Over = new(), Add = new(), Mult = new();
}

/// <summary>What is remembered with one weapon; each part is dropped when ARC9 replaces the table it belongs to.</summary>
public sealed class GmcArcNotes
{
	public LuaTable Stats, Atts, All;
	public readonly Dictionary<GmcArcKey, GmcArcHits> Hits = new();      // for the tables in All (AffectorsCache)
	public readonly Dictionary<string, Dictionary<double, object>> ByBase = new();   // StatCache for a number as base, without turning it into text
	public int Bases;
	public readonly Dictionary<LuaTable, GmcArcAtt> Finals = new();
	// The holder as last asked: the same for a whole frame.
	public double At = -1;
	public LuaEntity Holder;
	public bool Valid, Npc, Walks, Runs, Ducks;
	public double Speed;
}

public sealed class GmcArcState
{
	public readonly Dictionary<string, Dictionary<string, GmcArcKey>> Keys = new();
	public readonly Dictionary<string, string> Quick = new()
	{
		["DamageMin"] = "arc9_mod_damage", ["DamageMax"] = "arc9_mod_damage", ["Spread"] = "arc9_mod_spread", ["DispersionSpread"] = "arc9_mod_dispersionspread",
		["Recoil"] = "arc9_mod_recoil", ["VisualRecoil"] = "arc9_mod_visualrecoil", ["AimDownSightsTime"] = "arc9_mod_adstime", ["SprintToFireTime"] = "arc9_mod_sprinttime",
		["DamageRand"] = "arc9_mod_damagerand", ["PhysBulletMuzzleVelocity"] = "arc9_mod_muzzlevelocity", ["RPM"] = "arc9_mod_rpm",
		["HeadshotDamage"] = "arc9_mod_headshotdamage", ["MalfunctionMeanShotsToFail"] = "arc9_mod_malfunction"
	};
	/// <summary>The files this was written from: their SHA-1 and the functions replaced when each has run.</summary>
	public readonly Dictionary<string, string> Files = new()
	{
		["sh_0_stats"] = "0c33bc57c353b05050430191b3524398d3d07773 GetProcessedValue=1 GetValue=2 RunHook=3 GetFinalAttTable=4",
		["sh_util"] = "deadfe619b6f85c2361538f80fe3fa6f8fb9de77 GetVM=5 RotateAroundPoint2=6 RotateAroundPoint=7",
		["sh_freeaim"] = "bd6517cd0e315fb675d900c5746e89957f969196 GetFreeSwayAngles=8",
		["sh_sway"] = "d08416fe5ad60371b214156c408edfcbfb14b8bf GetFreeSwayAmount=9",
		["sh_shoot"] = "6a873d33cad5a49987accb96334f27030d32ea2f GetShootDir=10 GetShootPos=11",
		["sh_bodygroups"] = "0599af2d19aa4a9ff31810309cd6096384d30653 DoBodygroups=12"
	};
	public readonly Dictionary<LuaEnv, GmcArc9> Libs = new();
	public readonly Dictionary<string, GmcArcVal> Vals = new();
	public int Installed;
	public string Skipped;           // why ARC9's own Lua runs instead
}

/// <summary>One of the functions, in front of ARC9's own.</summary>
public sealed class GmcArcFn : LuaFunction
{
	public readonly int Kind;        // the numbers in GmcArcState.Files
	public readonly LuaFunction Stock;
	public readonly GmcArc9 Lib;
	public GmcArcFn( int kind, LuaFunction stock, GmcArc9 lib ) { Kind = kind; Stock = stock; Lib = lib; }
	public override string Name => Stock.Name;
	public override string Source => Stock.Source;
	public override int Line => Stock.Line;

	public override object Invoke0() => Stock.Invoke0();
	public override object Invoke1( object a ) => Invoke3( a, null, null );
	public override object Invoke2( object a, object b ) => Invoke3( a, b, null );

	public override object Invoke3( object a, object b, object c )
	{
		if ( a is not LuaEntity e ) return Stock.Invoke3( a, b, c );
		if ( Kind > 4 ) return More( e, b, c );
		if ( Kind == 4 ) return One( b is LuaTable slot ? Lib.Final( e, slot, Stock ) : Stock.Invoke2( a, b ) );
		if ( b is not string name ) return Stock.Invoke3( a, b, c );
		if ( Kind == 1 ) return One( Lib.Processed( e, name, LuaOps.Truthy( c ), null ) );
		if ( Kind == 2 ) return One( Lib.Value( e, name, c, "", 1, false ) );
		var data = Lib.Run( e, Lib.Key( name, "" ).Plain, "ARC9_" + name, c );
		return LuaOps.Ret( new object[] { data, LuaOps.Bool( Lib.Any ) } );
	}

	object More( LuaEntity e, object b, object c )
	{
		if ( Kind == 5 ) return One( Lib.ViewModel( e ) );
		object[] two = null;
		if ( Kind == 8 ) { var sway = Lib.Sway( e ); LuaOps.S.Multi = sway is null ? LuaOps.Empty : null; return sway; }
		if ( Kind == 9 ) return One( Lib.SwayAmount( e ) );
		if ( Kind == 10 ) { var dir = Lib.ShootDir( e, LuaOps.Truthy( b ) ); return dir is null ? Stock.Invoke2( e, b ) : One( dir ); }
		if ( Kind == 11 ) two = Lib.ShootPos( e );
		if ( Kind == 12 && !LuaOps.Truthy( b ) && !LuaOps.Truthy( c ) && Lib.Bodygroups( e ) ) { LuaOps.S.Multi = LuaOps.Empty; return null; }
		return two is null ? Stock.Invoke3( e, b, c ) : LuaOps.Ret( two );
	}

	public override object InvokeN( object[] args )
	{
		if ( args.Length <= 3 ) return Invoke3( LuaOps.At( args, 0 ), LuaOps.At( args, 1 ), LuaOps.At( args, 2 ) );
		if ( Kind == 6 || Kind == 7 )
		{
			if ( args.Length < 6 || args[1] is not LuaVec pos || args[2] is not LuaAng ang || args[3] is not LuaVec point || args[4] is not LuaVec offset || args[5] is not LuaAng turn ) return Stock.InvokeN( args );
			return LuaOps.Ret( Kind == 6 ? GmcArc9.Around2( pos, ang, point, offset, turn ) : GmcArc9.Around( pos, ang, point, offset, turn ) );
		}
		if ( Kind > 4 || args[0] is not LuaEntity e || args[1] is not string name ) return Stock.InvokeN( args );
		if ( Kind == 1 ) return One( Lib.Processed( e, name, LuaOps.Truthy( args[2] ), args[3] ) );
		var how = args[3] is null || args[3] is false ? "" : args[3];
		var amount = LuaOps.At( args, 4 ) ?? 1.0;
		if ( Kind != 2 || how is not string condition || amount is not double n ) return Stock.InvokeN( args );
		return One( Lib.Value( e, name, args[2], condition, n, LuaOps.Truthy( LuaOps.At( args, 5 ) ) ) );
	}

	static object One( object v ) { LuaOps.S.Multi = null; return v; }
}

public sealed class GmcArc9
{
	public static readonly GmcArcState State = new GmcArcState();
	readonly LuaEnv _env;
	readonly LuaSlot _hook;
	/// <summary>Whether the last Run found a hook of an attachment (RunHook's second result).</summary>
	public bool Any;
	bool _inHeat;

	GmcArc9( LuaEnv env ) { _env = env; _hook = env.G.SlotFor( "hook" ); }

	/// <summary>
	/// Called when a file of the base has run, while the class is still being put together: the files after it keep
	/// SWEP.GetProcessedValue and others in locals, and they are to get these.
	/// </summary>
	public static void Install( LuaEnv env, string chunk )
	{
		var file = chunk.Substring( chunk.LastIndexOf( '/' ) + 1 );
		file = file.Substring( 0, file.Length - 4 );
		if ( !State.Files.TryGetValue( file, out var known ) || env.G.RawGetStr( "SWEP" ) is not LuaTable cls ) return;
		// The first file of a new state: nothing of an earlier play session counts any more.
		if ( file == "sh_0_stats" ) Forget( env.Root.Realm );
		var parts = known.Split( ' ' );
		var path = "gmodcompat/addons/" + chunk.Substring( 0, chunk.Length - 4 ) + ".csx";
		var text = FileSystem.Data.FileExists( path ) ? FileSystem.Data.ReadAllText( path ) : null;
		if ( text is null || !text.StartsWith( "// Lua sha1 " + parts[0] ) )
		{
			State.Skipped = text is null ? path + " is missing" : "another version of " + chunk;
			Log.Info( "[gmodcompat] Part of ARC9 runs in Lua (slower): " + State.Skipped );
			return;
		}
		// The others work with the statistics: without those (sh_0_stats, the first file, has changed) they stay in Lua too.
		if ( file != "sh_0_stats" && !State.Libs.ContainsKey( env.Root ) ) return;
		if ( !State.Libs.TryGetValue( env.Root, out var lib ) ) { lib = new GmcArc9( env.Root ); State.Libs[env.Root] = lib; }
		for ( int i = 1; i < parts.Length; i++ )
		{
			int eq = parts[i].IndexOf( '=' );
			if ( cls.RawGetStr( parts[i].Substring( 0, eq ) ) is not LuaFunction f || f is GmcArcFn ) continue;
			cls.RawSet( parts[i].Substring( 0, eq ), new GmcArcFn( int.Parse( parts[i].Substring( eq + 1 ) ), f, lib ) );
			State.Installed++;
		}
	}

	static void Forget( string realm )
	{
		if ( realm == "server" ) { State.Installed = 0; State.Skipped = null; }      // it loads first
		foreach ( var old in State.Libs.Keys.ToList() ) if ( old.Realm == realm ) State.Libs.Remove( old );
	}

	// ---- helpers ---------------------------------------------------------------------------

	static LuaTable Tab( LuaEntity e, string name ) => e.Fields.RawGetStr( name ) as LuaTable;

	static object Get( LuaTable t, string key ) => t.Meta is null ? t.RawGetStr( key ) : LuaOps.IndexStr( t, key );

	static bool True( LuaTable t, string key ) => t is not null && LuaOps.Truthy( t.RawGetStr( key ) );

	static object Ask( object e, string method ) => LuaOps.MethodTarget( e, method ).Invoke1( e );

	/// <summary>v1 + a * ( v2 - v1 ), the file's own Lerp.</summary>
	static object Lerp( object a, object v1, object v2 )
	{
		if ( a is double t && v1 is double x && v2 is double y ) return x + t * ( y - x );
		return LuaOps.Add( v1, LuaOps.Mul( a, LuaOps.Sub( v2, v1 ) ) );
	}

	static double Num( object v, double def ) => v is double d ? d : def;

	static GmcArcNotes Notes( LuaEntity e )
	{
		if ( e.Notes is GmcArcNotes n ) return n;
		n = new GmcArcNotes();
		e.Notes = n;
		return n;
	}

	public GmcArcKey Key( string val, string condition )
	{
		var keys = State.Keys;
		if ( !keys.TryGetValue( condition, out var byVal ) ) { byVal = new Dictionary<string, GmcArcKey>(); keys[condition] = byVal; }
		if ( byVal.TryGetValue( val, out var k ) ) return k;
		k = new GmcArcKey { Val = val, Condition = condition, Plain = val + condition, Over = val + "Override" + condition, Add = val + "Add" + condition, Mult = val + "Mult" + condition, Hook = val + "Hook" + condition };
		k.Priority = k.Plain + "_Priority"; k.OverPriority = k.Over + "_Priority"; k.Event = "ARC9_" + k.Hook;
		byVal[val] = k;
		return k;
	}

	GmcArcVal ValOf( string val )
	{
		if ( State.Vals.TryGetValue( val, out var v ) ) return v;
		v = new GmcArcVal { Plain = Key( val, "" ), First = Key( val, "FirstShot" ), Even = Key( val, "EvenShot" ), Odd = Key( val, "OddShot" ), Empty = Key( val, "Empty" ), EmptyUbgl = Key( val, "EmptyUBGL" ),
			Reload = Key( val, "Reload" ), EvenReload = Key( val, "EvenReload" ), OddReload = Key( val, "OddReload" ), Bipod = Key( val, "Bipod" ), Sighted = Key( val, "Sighted" ), Sights = Key( val, "Sights" ),
			HipFire = Key( val, "HipFire" ), Hot = Key( val, "Hot" ), Heated = Key( val, "Heated" ), Melee = Key( val, "Melee" ), Shooting = Key( val, "Shooting" ), Recoil = Key( val, "Recoil" ), MidAir = Key( val, "MidAir" ),
			Sprint = Key( val, "Sprint" ), Crouch = Key( val, "Crouch" ), Move = Key( val, "Move" ), Toss = Key( val, "Toss" ), Silenced = Key( val, "Silenced" ), Ubgl = Key( val, "UBGL" ) };
		State.Vals[val] = v;
		return v;
	}

	/// <summary>quickmodifiers: the server's multiplier for a statistic.</summary>
	object Quick( string val, object stat )
	{
		if ( stat is not double n || !State.Quick.TryGetValue( val, out var name ) || !GmcApi.State.For( _env ).ConVars.TryGetValue( name, out var cv ) ) return stat;
		double by = GmcFast.ConVar( cv );
		return val == "MalfunctionMeanShotsToFail" ? n / Math.Max( 0.00000001, by ) : n * by;
	}

	static LuaTable Affectors( LuaEntity e )
	{
		if ( Tab( e, "AffectorsCache" ) is { } have ) return have;
		return LuaOps.Call1( e.Field( "GetAllAffectors" ), e ) as LuaTable ?? new LuaTable();
	}

	// ---- getFinalAttTable --------------------------------------------------------------------

	/// <summary>
	/// ARC9 makes a fresh copy on every call, so nobody changes its cache. The few places that write into what they get
	/// write the same constant each time, so one copy does until the cache is emptied or the attachment is toggled.
	/// </summary>
	public object Final( LuaEntity e, LuaTable slot, LuaFunction stock )
	{
		if ( !LuaOps.Truthy( Get( slot, "Installed" ) ) ) return new LuaTable();
		var cache = Tab( e, "AttTableCache" );
		var from = cache?.RawGet( slot ) as LuaTable;
		if ( from is null ) return stock.Invoke2( e, slot );
		var notes = Notes( e );
		if ( notes.Atts != cache ) { notes.Finals.Clear(); notes.Atts = cache; }
		var toggle = Get( slot, "ToggleNum" );
		if ( notes.Finals.TryGetValue( slot, out var have ) && have.From == from && LuaOps.RawEquals( have.Toggle, toggle ) ) return have.Made;
		var made = stock.Invoke2( e, slot );
		if ( made is LuaTable t ) notes.Finals[slot] = new GmcArcAtt { From = from, Toggle = toggle, Made = t };
		return made;
	}

	// ---- runHook -----------------------------------------------------------------------------

	/// <summary>What the attachments' functions of this name and the hook of that name make of data; null when all leave it nil.</summary>
	public object Run( LuaEntity e, string name, string hook, object data )
	{
		bool any = false;
		if ( Tab( e, "HookCache" ) is { } cache )
		{
			var list = cache.RawGetStr( name ) as LuaTable;
			if ( list is null )
			{
				// ARC9 calls them while it collects them, and keeps the list afterwards.
				list = new LuaTable();
				var all = Affectors( e );
				int n = all.Length();
				for ( int i = 1; i <= n; i++ )
				{
					if ( all.RawGetInt( i ) is not LuaTable elem || Get( elem, name ) is not LuaFunction f ) continue;
					list.SetInt( list.Count + 1, f );
					any = true;
					data = f.Invoke2( e, data ) ?? data;
				}
				Tab( e, "HookCache" )?.RawSet( name, list );
			}
			else
			{
				int n = list.Count;
				for ( int i = 1; i <= n; i++ )
				{
					any = true;
					data = LuaOps.Call2( list.RawGetInt( i ), e, data ) ?? data;
				}
			}
		}
		if ( _hook.Value is LuaTable lib )
		{
			var run = lib.RawGetStr( "Run" );
			if ( run is not GmcHookRun quick || !quick.Unheard( hook ) ) data = LuaOps.Call3( run, hook, e, data ) ?? data;
		}
		Any = any;
		return data;
	}

	// ---- getValue ----------------------------------------------------------------------------

	object Kept( GmcArcNotes notes, LuaTable stats, GmcArcKey k, object based )
	{
		if ( based is not double b ) return stats.RawGetStr( LuaOps.Truthy( based ) ? LuaOps.ToStr( based ) + k.Plain : k.Plain );
		if ( notes.Stats != stats ) { notes.ByBase.Clear(); notes.Bases = 0; notes.Stats = stats; }
		return notes.ByBase.TryGetValue( k.Plain, out var by ) && by.TryGetValue( b, out var v ) ? v : null;
	}

	void Keep( GmcArcNotes notes, LuaTable stats, GmcArcKey k, object based, object value )
	{
		if ( based is not double b ) { stats.RawSet( LuaOps.Truthy( based ) ? LuaOps.ToStr( based ) + k.Plain : k.Plain, value ); return; }
		if ( value is null ) return;
		if ( notes.Stats != stats || notes.Bases > 5000 ) { notes.ByBase.Clear(); notes.Bases = 0; notes.Stats = stats; }     // a base that changes every frame never comes back
		if ( !notes.ByBase.TryGetValue( k.Plain, out var by ) ) { by = new Dictionary<double, object>(); notes.ByBase[k.Plain] = by; }
		by[b] = value;
		notes.Bases++;
	}

	static void NoBase( object stat ) { if ( stat is LuaTable t && t.RawGetStr( "BaseClass" ) is not null ) t.RawSet( "BaseClass", null ); }

	/// <summary>A priority as a number: 1 when there is none.</summary>
	static double PriorityOf( LuaTable elem, string key )
	{
		var p = Get( elem, key );
		if ( p is double d ) return d;
		if ( !LuaOps.Truthy( p ) ) return 1;
		throw new LuaError( "attempt to compare " + LuaOps.TypeName( p ) + " with number" );
	}

	GmcArcHits HitsOf( LuaEntity e, GmcArcNotes notes, GmcArcKey k, out LuaTable own )
	{
		var all = Affectors( e );
		own = all.RawGetInt( 1 ) as LuaTable ?? e.Fields;
		// While ARC9 is still collecting them it hands out unfinished lists; only the one it keeps is remembered here.
		bool kept = Tab( e, "AffectorsCache" ) == all;
		if ( kept && notes.All != all ) { notes.Hits.Clear(); notes.All = all; }
		if ( kept && notes.Hits.TryGetValue( k, out var have ) ) return have;
		have = new GmcArcHits();
		int n = all.Length();
		for ( int i = 2; i <= n; i++ ) if ( all.RawGetInt( i ) is LuaTable elem ) Sort( have, elem, k );
		if ( kept ) notes.Hits[k] = have;
		return have;
	}

	static void Sort( GmcArcHits into, LuaTable elem, GmcArcKey k )
	{
		if ( Get( elem, k.Plain ) is not null ) into.Raw.Add( elem );
		if ( Get( elem, k.Over ) is not null ) into.Over.Add( elem );
		if ( Get( elem, k.Add ) is not null ) into.Add.Add( elem );
		if ( Get( elem, k.Mult ) is not null ) into.Mult.Add( elem );
	}

	public object Value( LuaEntity e, string val, object based, string condition, double amount, bool dont ) => Value( e, Key( val, condition ), based, amount, dont );

	object Value( LuaEntity e, GmcArcKey k, object based, double amount, bool dont )
	{
		var val = k.Val;
		var condition = k.Condition;
		var stat = based ?? LuaOps.IndexStr( e, val );
		bool plain = condition == "";
		if ( True( Tab( e, "HasNoAffectors" ), k.Plain ) ) return plain ? Quick( val, stat ) : stat;

		bool keep = !dont && !True( Tab( e, "DynamicConditions" ), condition );
		var notes = Notes( e );
		if ( keep && Tab( e, "StatCache" ) is { } stats && Kept( notes, stats, k, based ) is { } kept )
		{
			kept = Run( e, k.Hook, k.Event, kept );
			return plain ? Quick( val, kept ) : kept;
		}

		NoBase( stat );
		var hits = HitsOf( e, notes, k, out var own );
		double priority = 0;
		bool same = true;
		if ( !True( Tab( e, "ExcludeFromRawStats" ), val ) )
		{
			if ( Get( own, k.Plain ) is { } mine )
			{
				double p = PriorityOf( own, k.Priority );
				// The weapon's own value for a condition counts relative to its plain one when a changed base was passed.
				if ( p >= priority )
				{
					stat = !plain && based is double b && stat is double && mine is double m && Get( own, val ) is double whole && whole != 0 ? b * ( m / whole ) : mine;
					priority = p;
					same = false;
				}
			}
			var raw = hits.Raw;
			for ( int i = 0; i < raw.Count; i++ )
			{
				double p = PriorityOf( raw[i], k.Priority );
				if ( p < priority ) continue;
				stat = Get( raw[i], k.Plain );
				priority = p;
				same = false;
			}
		}
		if ( Get( own, k.Over ) is { } forced )
		{
			double p = PriorityOf( own, k.OverPriority );
			if ( p >= priority ) { stat = forced; priority = p; same = false; }
		}
		var over = hits.Over;
		for ( int i = 0; i < over.Count; i++ )
		{
			double p = PriorityOf( over[i], k.OverPriority );
			if ( p < priority ) continue;
			stat = Get( over[i], k.Over );
			priority = p;
			same = false;
		}
		if ( stat is double num )
		{
			if ( Get( own, k.Add ) is double more ) { num += more * amount; same = false; }
			var adds = hits.Add;
			for ( int i = 0; i < adds.Count; i++ ) if ( Get( adds[i], k.Add ) is double add ) { num += add * amount; same = false; }
			if ( Get( own, k.Mult ) is double times ) { num *= amount == 1 ? times : 1 + ( times - 1 ) * amount; same = false; }
			var mults = hits.Mult;
			for ( int i = 0; i < mults.Count; i++ ) if ( Get( mults[i], k.Mult ) is double mult ) { num *= amount == 1 ? mult : 1 + ( mult - 1 ) * amount; same = false; }
			stat = num;
		}
		NoBase( stat );

		var before = stat;
		stat = Run( e, k.Hook, k.Event, stat );
		if ( Any ) same = false;
		if ( keep )
		{
			Tab( e, "HasNoAffectors" )?.RawSet( k.Plain, LuaOps.Bool( same ) );
			if ( Tab( e, "StatCache" ) is { } into ) Keep( notes, into, k, based, before );
		}
		return plain ? Quick( val, stat ) : stat;
	}

	// ---- GetProcessedValue -------------------------------------------------------------------

	object With( LuaEntity e, LuaTable none, GmcArcKey k, object stat ) => none is not null && True( none, k.Plain ) ? stat : Value( e, k, stat, 1, false );

	/// <summary>What the holder is doing, asked once a frame.</summary>
	void Look( LuaEntity e, GmcArcNotes notes )
	{
		notes.At = GmcApi.State.Now;
		var owner = Ask( e, "GetOwner" );
		notes.Valid = LuaOps.Truthy( Ask( owner, "IsValid" ) );
		notes.Npc = LuaOps.Truthy( Ask( owner, "IsNPC" ) );
		notes.Holder = owner as LuaEntity;
		notes.Walks = notes.Runs = notes.Ducks = false;
		notes.Speed = 0;
		if ( !notes.Valid || notes.Npc ) return;
		notes.Walks = LuaOps.Truthy( Ask( owner, "OnGround" ) ) && !LuaOps.RawEquals( Ask( owner, "GetMoveType" ), 8.0 );      // MOVETYPE_NOCLIP
		notes.Runs = LuaOps.Truthy( Ask( owner, "IsSprinting" ) );
		notes.Ducks = LuaOps.Truthy( Ask( owner, "Crouching" ) );
		double top = LuaOps.Truthy( Ask( owner, "IsPlayer" ) ) ? Num( Ask( owner, "GetWalkSpeed" ), 250 ) : 250;
		if ( Ask( owner, "GetAbsVelocity" ) is LuaVec v ) notes.Speed = Math.Min( Math.Sqrt( v.X * v.X + v.Y * v.Y ), top ) / top;
	}

	public object Processed( LuaEntity e, string val, bool fixedStat, object based )
	{
		var dt = Tab( e, "dt" )?.Source;
		if ( dt is null ) throw new LuaError( "attempt to index field 'dt' (a nil value)" );
		if ( val == "Malfunction" && LuaOps.Truthy( dt.Field( "Jammed" ) ) ) return LuaOps.True;
		if ( val == "Overheat" && LuaOps.Truthy( dt.Field( "HeatLockout" ) ) ) return LuaOps.True;

		var name = LuaOps.Truthy( based ) ? val + LuaOps.ToStr( based ) : val;
		bool forLong = fixedStat && !True( Tab( e, "DynamicConditions" ), val );
		double ticks = 0;
		if ( forLong )
		{
			if ( Tab( e, "PV_CacheLong" )?.RawGetStr( name ) is { } cached ) return cached;
		}
		else
		{
			ticks = Math.Floor( GmcApi.State.Now * 60 );      // engine.TickCount()
			var cache = Tab( e, "PV_Cache" );
			if ( Num( e.Fields.RawGetStr( "PV_Tick" ), 0 ) >= ticks ) { if ( cache?.RawGetStr( name ) is { } cached ) return cached; }
			else if ( cache is null || cache.NextPosition( -1 ) >= 0 ) e.Fields.RawSet( "PV_Cache", new LuaTable() );
		}

		var notes = Notes( e );
		if ( notes.At != GmcApi.State.Now ) Look( e, notes );
		var v = ValOf( val );
		var none = Tab( e, "HasNoAffectors" );
		var stat = Value( e, v.Plain, based, 1, false );
		if ( notes.Npc ) stat = Value( e, val, stat, "NPC", 1, fixedStat );
		if ( GmcApi.State.For( _env ).ConVars.TryGetValue( "arc9_truenames", out var names ) && GmcFast.ConVar( names ) != 0 ) stat = Value( e, val, stat, "True", 1, fixedStat );
		if ( LuaOps.Truthy( dt.Field( "UBGL" ) ) ) stat = Value( e, v.Ubgl, stat, 1, fixedStat );
		else if ( LuaOps.Truthy( Value( e, "Silencer", null, "", 1, false ) ) ) stat = Value( e, v.Silenced, stat, 1, fixedStat );
		if ( !fixedStat && !notes.Npc ) stat = Moment( e, v, none, stat, based, dt, notes );

		if ( forLong ) Tab( e, "PV_CacheLong" )?.RawSet( name, stat );
		else
		{
			Tab( e, "PV_Cache" )?.RawSet( name, stat );
			if ( Num( e.Fields.RawGetStr( "PV_Tick" ), 0 ) < ticks ) e.Fields.RawSet( "PV_Tick", ticks + ( notes.Npc ? 16 : 0 ) );
		}
		return stat;
	}

	/// <summary>The conditions that change from moment to moment.</summary>
	object Moment( LuaEntity e, GmcArcVal v, LuaTable none, object stat, object based, LuaUserdata dt, GmcArcNotes notes )
	{
		if ( dt.Field( "BurstCount" ) is double burst && burst == 0 ) stat = With( e, none, v.First, stat );
		stat = With( e, none, LuaOps.ModNum( Num( dt.Field( "NthShot" ), 0 ), 2 ) == 0 ? v.Even : v.Odd, stat );
		if ( LuaOps.RawEquals( Ask( e, "Clip1" ), 0.0 ) ) stat = With( e, none, v.Empty, stat );
		if ( LuaOps.Truthy( dt.Field( "UBGL" ) ) && LuaOps.RawEquals( Ask( e, "Clip2" ), 0.0 ) ) stat = With( e, none, v.EmptyUbgl, stat );
		if ( LuaOps.Truthy( dt.Field( "Reloading" ) ) ) stat = With( e, none, v.Reload, stat );
		stat = With( e, none, LuaOps.ModNum( Num( dt.Field( "NthReload" ), 0 ), 2 ) == 0 ? v.EvenReload : v.OddReload, stat );
		if ( LuaOps.Truthy( dt.Field( "Bipod" ) ) ) stat = With( e, none, v.Bipod, stat );

		bool sighted = True( none, v.Sighted.Plain );
		if ( !sighted || !True( none, v.Sights.Plain ) || !True( none, v.HipFire.Plain ) ) stat = Aimed( e, v, none, stat, dt.Field( "SightAmount" ), sighted );
		if ( !_inHeat && ( !True( none, v.Hot.Plain ) || !True( none, v.Heated.Plain ) ) ) stat = Heat( e, v, none, stat, based, Num( dt.Field( "HeatAmount" ), 0 ) );

		double now = GmcApi.State.Now;
		if ( !True( none, v.Melee.Plain ) && dt.Field( "LastMeleeTime" ) is double melee && melee < now )
		{
			double wait = Num( LuaOps.Add( Value( e, "PreBashTime", null, "", 1, false ), Value( e, "PostBashTime", null, "", 1, false ) ), 0 );
			double d = 1 - Within( ( now - melee ) / wait );
			if ( stat is double ) stat = Lerp( d, stat, With( e, none, v.Melee, stat ) );
			else if ( d > 0 ) stat = With( e, none, v.Melee, stat );
		}
		if ( !True( none, v.Shooting.Plain ) )
		{
			double until = Num( Ask( e, "GetNextPrimaryFire" ), 0 ) + 0.1;
			if ( until > now )
			{
				double d = Within( ( until - now ) / 0.1 );
				if ( stat is double ) stat = Lerp( d, stat, With( e, none, v.Shooting, stat ) );
				else if ( d > 0 ) stat = With( e, none, v.Shooting, stat );
			}
		}
		if ( v.Plain.Val != "RecoilModifierCap" && !True( none, v.Recoil.Plain ) )
		{
			double cap = Num( Processed( e, "RecoilModifierCap", false, null ), 0 );
			double recoil = Math.Min( cap, Num( dt.Field( "RecoilAmount" ), 0 ) );
			if ( recoil > 0 ) stat = Value( e, v.Recoil, stat, recoil, false );
		}
		if ( notes.Valid )
		{
			if ( !notes.Walks ) stat = With( e, none, v.MidAir, stat );
			else if ( notes.Runs && !LuaOps.Truthy( Ask( e, "StillWaiting" ) ) ) stat = With( e, none, v.Sprint, stat );
			else if ( notes.Ducks ) stat = With( e, none, v.Crouch, stat );
			if ( !True( none, v.Move.Plain ) )
			{
				e.Fields.RawSet( "PV_Move", notes.Speed );
				if ( stat is double ) stat = Lerp( notes.Speed, stat, With( e, none, v.Move, stat ) );
				else if ( notes.Speed > 0 ) stat = With( e, none, v.Move, stat );
			}
		}
		return LuaOps.Truthy( dt.Field( "GrenadeTossing" ) ) ? With( e, none, v.Toss, stat ) : stat;
	}

	/// <summary>math.Clamp( v, 0, 1 ).</summary>
	static double Within( double v ) => v < 0 ? 0 : v > 1 ? 1 : v;

	object Aimed( LuaEntity e, GmcArcVal v, LuaTable none, object stat, object amount, bool sighted )
	{
		double at = Num( amount, 0 );
		if ( stat is not double ) return With( e, none, at < 1 ? v.HipFire : sighted ? v.Sights : v.Sighted, stat );
		if ( at >= 1 && sighted ) return With( e, none, v.Sighted, stat );
		var hip = With( e, none, v.HipFire, stat );
		var sights = With( e, none, v.Sights, stat );
		return hip is double h && sights is double s ? h + at * ( s - h ) : stat;
	}

	object Heat( LuaEntity e, GmcArcVal v, LuaTable none, object stat, object based, double heat )
	{
		if ( heat <= 0 || based is string b && b == "HeatCapacity" ) return stat;
		_inHeat = true;
		double cap;
		try { cap = Num( Processed( e, "HeatCapacity", false, null ), 0 ); }
		finally { _inHeat = false; }
		if ( stat is not double ) return With( e, none, heat < cap ? v.Hot : v.Heated, stat );
		var hot = With( e, none, v.Hot, stat );
		if ( heat < cap ) return Lerp( heat / cap, stat, hot );
		var heated = With( e, none, v.Heated, stat );
		return LuaOps.Eq( heated, stat ) && !LuaOps.Eq( hot, stat ) && LuaOps.Truthy( hot ) ? hot : heated;
	}

	// ---- sh_util ------------------------------------------------------------------------------

	static bool Is( object owner, string what ) => LuaOps.Truthy( Ask( owner, what ) );

	bool Setting( string convar ) => GmcApi.State.For( _env ).ConVars.TryGetValue( convar, out var cv ) && GmcFast.ConVar( cv ) != 0;

	/// <summary>GetVM: the view model of the player who holds it.</summary>
	public object ViewModel( LuaEntity e )
	{
		var owner = Ask( e, "GetOwner" );
		if ( owner is LuaEntity p && p.IsPlayerEnt ) return p.Alive ? GmcWeapons.ViewModelOf( _env, p, 0 ) : null;
		return Is( owner, "IsValid" ) && Is( owner, "IsPlayer" ) ? Ask( owner, "GetViewModel" ) : null;
	}

	static Vector3 Float( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );

	public static object[] Around2( LuaVec pos, LuaAng ang, LuaVec point, LuaVec offset, LuaAng turn )
	{
		var m = new LuaMatrix();
		m.T = Float( pos );
		GmcRender.Turn( m, ang );
		var at = Float( point );
		m.T = m.Point( at );
		var by = new LuaMatrix();
		GmcRender.Turn( by, turn );
		by = GmcRender.Inverse( by ) ?? by;
		m = GmcRender.Mul( m, by );
		m.T = m.Point( -at );
		m.T = m.Point( Float( offset ) );
		var end = m.T;
		return new object[] { new LuaVec( end.x, end.y, end.z ), GmcRender.AnglesOf( m ) };
	}

	public static object[] Around( LuaVec pos, LuaAng ang, LuaVec point, LuaVec offset, LuaAng turn )
	{
		GmcMath.Right( ang, out var rx, out var ry, out var rz );
		GmcMath.Forward( ang, out var fx, out var fy, out var fz );
		GmcMath.Up( ang, out var ux, out var uy, out var uz );
		var to = ang.Copy();
		GmcMath.Rotate( to, new LuaVec( rx, ry, rz ), turn.P );
		GmcMath.Rotate( to, new LuaVec( fx, fy, fz ), turn.R );
		GmcMath.Rotate( to, new LuaVec( ux, uy, uz ), turn.Y );
		double x = point.X * rx + point.Y * fx + point.Z * ux, y = point.X * ry + point.Y * fy + point.Z * uy, z = point.X * rz + point.Y * fz + point.Z * uz;
		GmcMath.Right( to, out rx, out ry, out rz );
		GmcMath.Forward( to, out fx, out fy, out fz );
		GmcMath.Up( to, out ux, out uy, out uz );
		double a = offset.X - point.X, b = offset.Y - point.Y, c = offset.Z - point.Z;
		return new object[] { new LuaVec( pos.X + x + a * rx + b * fx + c * ux, pos.Y + y + a * ry + b * fy + c * uy, pos.Z + z + a * rz + b * fz + c * uz ), to };
	}

	// ---- sh_sway, sh_freeaim ------------------------------------------------------------------

	double _smooth;      // smoothswayamt, one for all weapons as in the file

	public object SwayAmount( LuaEntity e )
	{
		if ( !Setting( "arc9_mod_sway" ) || !Is( Ask( e, "GetOwner" ), "IsPlayer" ) ) return 0.0;
		double sway = Math.Max( Num( Processed( e, "Sway", false, null ), 0 ), 0 );
		if ( sway == 0 ) return 0.0;
		if ( Is( e, "HoldingBreath" ) ) return sway * 0.15;
		if ( Is( e, "GetOutOfBreath" ) ) sway += ( 1 - Num( Ask( e, "GetBreath" ), 0 ) / 100 ) * 0.75;
		return sway;
	}

	public LuaAng Sway( LuaEntity e )
	{
		if ( !Setting( "arc9_mod_sway" ) ) return null;
		double t = GmcApi.State.Now, amount = Num( Ask( e, "GetFreeSwayAmount" ), 0 ), speed = 1.5;
		if ( amount == 0 ) return null;
		amount = Is( e, "IsUsingRTScope" ) ? 0 : amount * ( 1 - Num( Ask( e, "GetSightAmount" ), 0 ) * 0.2 );
		double step = Within( GmcApi.State.Delta * 2 );
		_smooth = _env.Realm == "server" ? amount : _smooth + ( amount - _smooth ) * step;
		if ( Is( e, "GetOutOfBreath" ) ) speed = 2.25;
		double p = Math.Sin( t * 0.6 * speed ) + Math.Cos( t * 2 * speed ) * 0.5, y = Math.Sin( t * 0.4 * speed ) + Math.Cos( t * 1.6 * speed ) * 0.5;
		p += ( Math.Cos( t * 5 * speed ) + Math.Cos( t * 2 ) ) * -0.15;
		y += ( Math.Cos( t * 2.9 * speed ) + Math.Sin( t * 7.1 ) - Math.Sin( t * 4 ) * 2 ) * 0.1;
		p -= Math.Exp( Math.Exp( Math.Cos( t * 1.33 * speed ) ) ) * -0.07;
		y -= Math.Exp( Math.Exp( Math.Sin( t * 0.8 * speed ) ) ) * 0.07;
		return new LuaAng( p * _smooth * 0.75, y * _smooth * 0.75, 0 );
	}

	// ---- sh_shoot -----------------------------------------------------------------------------

	static double Part( object v, int i ) => v is LuaAng a ? ( i == 1 ? a.P : i == 2 ? a.Y : a.R ) : v is LuaVec p ? ( i == 1 ? p.X : i == 2 ? p.Y : p.Z ) : Num( LuaOps.IndexNum( v, i ), 0 );

	static void Plus( LuaAng to, object by ) { if ( by is LuaAng a ) { to.P += a.P; to.Y += a.Y; to.R += a.R; } }

	/// <summary>GetShootDir; null when nobody holds it.</summary>
	public LuaAng ShootDir( LuaEntity e, bool quick )
	{
		var owner = Ask( e, "GetOwner" );
		if ( !Is( owner, "IsValid" ) || Ask( owner, "EyeAngles" ) is not LuaAng dir ) return null;
		var by = Processed( e, "ShootAngOffset", !quick, null );
		double x, y, z;
		GmcMath.Right( dir, out x, out y, out z );
		GmcMath.Rotate( dir, new LuaVec( x, y, z ), Part( by, 1 ) );
		GmcMath.Up( dir, out x, out y, out z );
		GmcMath.Rotate( dir, new LuaVec( x, y, z ), Part( by, 2 ) );
		GmcMath.Forward( dir, out x, out y, out z );
		GmcMath.Rotate( dir, new LuaVec( x, y, z ), Part( by, 3 ) );
		Plus( dir, Ask( e, "GetFreeAimOffset" ) );
		Plus( dir, Ask( e, "GetFreeSwayAngles" ) );
		if ( LuaOps.Truthy( LuaOps.IndexStr( e, "InertiaEnabled" ) ) ) Plus( dir, Ask( e, "GetInertiaSwayAngles" ) );
		return dir;
	}

	/// <summary>GetShootPos: the place and the direction; null when nobody holds it, or an NPC does.</summary>
	public object[] ShootPos( LuaEntity e )
	{
		var owner = Ask( e, "GetOwner" );
		if ( !Is( owner, "IsValid" ) || Is( owner, "IsNPC" ) || Ask( owner, "EyePos" ) is not LuaVec pos || Ask( e, "GetShootDir" ) is not LuaAng ang ) return null;
		var by = Processed( e, "ShootPosOffset", true, null );
		double a = Part( by, 1 ), b = Part( by, 2 ), c = Part( by, 3 );
		GmcMath.Right( ang, out var rx, out var ry, out var rz );
		GmcMath.Forward( ang, out var fx, out var fy, out var fz );
		GmcMath.Up( ang, out var ux, out var uy, out var uz );
		pos.X += rx * a + fx * b + ux * c; pos.Y += ry * a + fy * b + uy * c; pos.Z += rz * a + fz * b + uz * c;
		var kicked = LuaOps.All( LuaOps.Call3( e.Field( "GetRecoilOffset" ), e, pos, ang ) );
		return new object[] { LuaOps.At( kicked, 0 ), LuaOps.At( kicked, 1 ) };
	}

	// ---- sh_bodygroups ------------------------------------------------------------------------

	static void Hide( GmcCs view, object bone )
	{
		var id = bone is double ? bone : bone is string name ? GmcModels.FindBone( view, name ) : null;
		if ( id is double at ) view.BoneScale[(int)at] = Vector3.Zero;
	}

	/// <summary>Bullets and stripper clip rounds: hides the bones (one, or a table of them) after the first few.</summary>
	static void HideAfter( GmcCs view, LuaTable bones, double shown )
	{
		for ( int i = 1; bones.RawGetInt( i ) is { } bone; i++ )
		{
			if ( i <= shown ) continue;
			if ( bone is not LuaTable many ) { Hide( view, bone ); continue; }
			for ( int n = 1; many.RawGetInt( n ) is { } one; n++ ) Hide( view, one );
		}
	}

	static void Group( GmcSwepInst s, object group, object value ) { if ( group is double g ) GmcWeapons.SetVmGroup( s, (int)g, (int)Num( value, 0 ) ); }

	/// <summary>Whether RunHook would call anything; false only when the attachments were already asked and nobody listens.</summary>
	bool Heard( LuaEntity e, string name )
	{
		if ( Tab( e, "HookCache" )?.RawGetStr( name ) is not LuaTable list || list.Count > 0 ) return true;
		return ( _hook.Value as LuaTable )?.RawGetStr( "Run" ) is not GmcHookRun run || !run.Unheard( "ARC9_" + name );
	}

	/// <summary>DoBodygroups for the view model of the player at this screen; false: let the Lua do it (world models, NPCs, no view model).</summary>
	public bool Bodygroups( LuaEntity e )
	{
		if ( _env.Realm == "server" || Ask( e, "GetOwner" ) is not LuaEntity owner || !owner.IsPlayerEnt || !owner.Alive ) return false;
		if ( LuaOps.Call0( _env.G.RawGetStr( "LocalPlayer" ) ) != owner ) return false;
		var vm = GmcWeapons.ViewModelOf( _env, owner, 0 );
		var s = GmcWeapons.InstOfView( vm );
		if ( s?.Ent is null || !Is( vm, "IsValid" ) || Tab( e, "dt" )?.Source is not { } dt ) return false;
		var view = GmcModels.ViewOf( s );

		s.VmSkin = (int)Num( LuaOps.IndexStr( e, "DefaultSkin" ), 0 );
		if ( LuaOps.IndexStr( e, "DefaultBodygroups" ) is string groups )
			for ( int i = 0; i < groups.Length; i++ ) GmcWeapons.SetVmGroup( s, i, GmcModels.Digit( groups[i] ) );
		if ( Ask( e, "GetAttachmentElements" ) is LuaTable elements )
			for ( int i = 1; elements.RawGetInt( i ) is LuaTable ele; i++ ) Element( s, ele );

		view.BoneScale.Clear();
		var clip = LuaOps.Truthy( dt.Field( "Reloading" ) ) && dt.Field( "LoadedRounds" ) is { } left ? left : Ask( e, "Clip1" );
		if ( LuaOps.IndexStr( e, "BulletBodygroups" ) is LuaTable steps )
			for ( int i = 1; steps.RawGetInt( i ) is { } step; i++ )
				if ( Num( clip, 0 ) < i && step is LuaTable set ) { Group( s, set.RawGetInt( 1 ), set.RawGetInt( 2 ) ); break; }
		if ( LuaOps.IndexStr( e, "SoundTableBodygroups" ) is LuaTable sounds )
			for ( int at = sounds.NextPosition( -1 ); at >= 0; at = sounds.NextPosition( at ) ) Group( s, sounds.KeyAt( at ), sounds.ValueAt( at ) );

		if ( Ask( e, "GetHiddenBones" ) is LuaTable hidden )
			for ( int at = hidden.NextPosition( -1 ); at >= 0; at = hidden.NextPosition( at ) ) if ( LuaOps.Truthy( hidden.ValueAt( at ) ) ) Hide( view, hidden.KeyAt( at ) );
		if ( Processed( e, "BulletBones", true, null ) is LuaTable bullets )
		{
			var reserve = LuaOps.Truthy( Processed( e, "BottomlessClip", true, null ) ) ? Ask( e, "Ammo1" ) : null;
			HideAfter( view, bullets, reserve is double all ? all : Num( dt.Field( "LoadedRounds" ), 0 ) - ( LuaOps.Truthy( LuaOps.IndexStr( e, "BulletBonesSub1" ) ) ? 1 : 0 ) );
		}
		if ( Processed( e, "StripperClipBones", true, null ) is LuaTable strip ) HideAfter( view, strip, Num( Ask( e, "GetLoadingIntoClip" ), 0 ) );

		foreach ( var name in Camo ) vm.SetField( name, Processed( e, name, true, null ) );
		if ( Heard( e, "Hook_ModifyBodygroups" ) )
		{
			var data = new LuaTable();
			data.RawSet( "model", vm );
			data.RawSet( "elements", Ask( e, "GetElements" ) );
			Run( e, "Hook_ModifyBodygroups", "ARC9_Hook_ModifyBodygroups", data );
		}
		return true;      // view models have no pose parameters here, so the last step has nothing to do
	}

	static readonly string[] Camo = { "CustomCamoTexture", "CustomCamoScale", "CustomBlendFactor" };

	static void Element( GmcSwepInst s, LuaTable ele )
	{
		if ( Get( ele, "Bodygroups" ) is LuaTable groups )
			for ( int at = groups.NextPosition( -1 ); at >= 0; at = groups.NextPosition( at ) )
				if ( groups.ValueAt( at ) is LuaTable set ) Group( s, set.RawGetInt( 1 ), set.RawGetInt( 2 ) );
		var skin = Get( ele, "Skin" );
		if ( LuaOps.Truthy( skin ) ) s.VmSkin = (int)Num( skin, 0 );
	}
}
