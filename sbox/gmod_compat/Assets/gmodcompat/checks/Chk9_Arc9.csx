//
// Compares api/ApiArc9.csx with the Lua it replaces, on the ARC9 weapon in hand.
//   GmcArcCheck.Installed()       whether the C# versions are in use, else why not
//   GmcArcCheck.Compare( state )  every statistic of the weapon worked out both ways, first with empty caches and again with
//                                 filled ones, while the weapon is in one of States ("" lists them)
//   GmcArcCheck.Aim( state )      the same for the shooting direction, the sway, turning around a point and what DoBodygroups
//                                 leaves on the view model
//   GmcArcCheck.Lua( true )       ARC9's own Lua for the weapon in hand (false: C# again), to time one against the other
//

public static class GmcArcCheck
{
	public static readonly string States = "hip,half,aim,reload,empty,shot,recoil,hot,burning,melee,bipod,ubgl,toss,sprint,duck";

	static readonly string[] Caches = { "StatCache", "HasNoAffectors", "HookCache", "PV_Cache", "PV_CacheLong" };
	static readonly string[] Names = { "GetProcessedValue", "GetValue", "RunHook", "GetFinalAttTable", "GetVM", "RotateAroundPoint2", "RotateAroundPoint", "GetFreeSwayAngles", "GetFreeSwayAmount", "GetShootDir", "GetShootPos", "DoBodygroups" };

	public static string Installed() => GmcArc9.State.Installed + " functions in C#" + ( GmcArc9.State.Skipped is null ? "" : "; " + GmcArc9.State.Skipped );

	static GmcSwepInst Held()
	{
		foreach ( var x in GmcWeapons.State.Insts.Values ) if ( x.Deployed && x.Client is not null ) return x;
		return null;
	}

	public static string Lua( bool on )
	{
		var s = Held();
		if ( s is null ) return "no Lua weapon in hand";
		return Swap( s.Client, on ) + " client, " + Swap( s.Ent, on ) + " server functions " + ( on ? "in Lua" : "in C#" );
	}

	static int Swap( LuaEntity e, bool lua )
	{
		int n = 0;
		foreach ( var name in Names )
		{
			if ( lua && e.Fields.RawGetStr( name ) is GmcArcFn fast ) { e.Fields.RawSet( name, fast.Stock ); e.Fields.RawSet( "GmcArc" + name, fast ); n++; }
			else if ( !lua && e.Fields.RawGetStr( "GmcArc" + name ) is GmcArcFn kept ) { e.Fields.RawSet( name, kept ); e.Fields.RawSet( "GmcArc" + name, null ); n++; }
		}
		return n;
	}

	static void Empty( LuaEntity e )
	{
		foreach ( var c in Caches ) e.Fields.RawSet( c, new LuaTable() );
		e.Fields.RawSet( "PV_Tick", 0.0 );
		if ( e.Notes is GmcArcNotes n ) n.At = -1;      // the holder is asked again: this check has just changed what they do
	}

	static void Again( LuaEntity e )
	{
		e.Fields.RawSet( "PV_Cache", new LuaTable() ); e.Fields.RawSet( "PV_CacheLong", new LuaTable() );
		e.Fields.RawSet( "PV_Tick", 0.0 );
	}

	static void Dt( LuaEntity e, string name, object v )
	{
		Dictionary<string, string> slots = e.DtSlots;
		if ( slots.TryGetValue( name, out var slot ) ) e.Fields.RawSet( slot, v );
	}

	static void Enter( GmcSwepInst s, string state )
	{
		double now = GmcApi.State.Now;
		var e = s.Ent;
		foreach ( var n in "SightAmount,HeatAmount,RecoilAmount,LastMeleeTime,BurstCount,NthShot,NthReload".Split( ',' ) ) Dt( e, n, 0.0 );
		foreach ( var n in "Reloading,Bipod,UBGL,GrenadeTossing,HeatLockout,Jammed".Split( ',' ) ) Dt( e, n, LuaOps.False );
		s.Clip1 = 5; s.Next1 = 0;
		if ( state == "half" ) Dt( e, "SightAmount", 0.4 );
		if ( state == "aim" ) Dt( e, "SightAmount", 1.0 );
		if ( state == "reload" ) Dt( e, "Reloading", LuaOps.True );
		if ( state == "empty" ) s.Clip1 = 0;
		if ( state == "shot" ) { s.Next1 = now + 0.03; Dt( e, "NthShot", 1.0 ); Dt( e, "BurstCount", 1.0 ); Dt( e, "NthReload", 1.0 ); }
		if ( state == "recoil" ) Dt( e, "RecoilAmount", 2.5 );
		if ( state == "hot" ) Dt( e, "HeatAmount", 1.0 );
		if ( state == "burning" ) Dt( e, "HeatAmount", 100000.0 );
		if ( state == "melee" ) Dt( e, "LastMeleeTime", now - 0.05 );
		if ( state == "bipod" ) Dt( e, "Bipod", LuaOps.True );
		if ( state == "ubgl" ) Dt( e, "UBGL", LuaOps.True );
		if ( state == "toss" ) Dt( e, "GrenadeTossing", LuaOps.True );
		GmcWeapons.State.TestDown = state == "sprint" ? ",Run," : state == "duck" ? ",Duck," : "";
	}

	static bool Same( object a, object b )
	{
		if ( a is double x && b is double y ) return x == y || Math.Abs( x - y ) <= 1e-9 * Math.Max( Math.Abs( x ), Math.Abs( y ) );
		if ( a is LuaVec v && b is LuaVec w ) return v.X == w.X && v.Y == w.Y && v.Z == w.Z;
		if ( a is LuaAng p && b is LuaAng q ) return p.P == q.P && p.Y == q.Y && p.R == q.R;
		return LuaOps.RawEquals( a, b );
	}

	public static string Compare( string state )
	{
		if ( state == "" ) return States;
		var s = Held();
		if ( s?.Client is null || s.Client.Fields.RawGetStr( "GetProcessedValue" ) is not GmcArcFn fast ) return "no ARC9 weapon with the C# versions in hand; " + Installed();
		var e = s.Client;
		var was = new Dictionary<string, object>();
		foreach ( var slot in s.Ent.DtSlots.Values ) was[slot] = s.Ent.Fields.RawGetStr( slot );
		double clip = s.Clip1, next = s.Next1;
		var down = GmcWeapons.State.TestDown;
		var names = new List<string>();
		for ( int pos = e.Fields.NextPosition( -1 ); pos >= 0; pos = e.Fields.NextPosition( pos ) )
			if ( e.Fields.KeyAt( pos ) is string k && e.Fields.ValueAt( pos ) is not LuaFunction && !Caches.Contains( k ) ) names.Add( k );
		var ours = new List<object>(); var lua = new List<object>();
		GmcWeapons.State.Client = true;
		try
		{
			Enter( s, state );
			GmcArcFn f = fast;
			All( e, names, f, ours );
			Swap( e, true );
			All( e, names, f.Stock, lua );
		}
		catch ( LuaError err ) { return state + " ERROR " + err.Traceback(); }
		finally
		{
			Swap( e, false );
			GmcWeapons.State.Client = false;
			GmcWeapons.State.TestDown = down;
			foreach ( var p in was ) s.Ent.Fields.RawSet( p.Key, p.Value );
			s.Clip1 = clip; s.Next1 = next;
			Empty( e );
		}
		int bad = 0;
		var text = "";
		for ( int i = 0; i < ours.Count; i++ )
			if ( !Same( ours[i], lua[i] ) && ++bad <= 8 ) text += "\n  " + names[i / 3] + " (" + ( i % 3 == 0 ? "empty caches" : i % 3 == 1 ? "filled caches" : "fixed" ) + "): C# " + LuaOps.ToStringRaw( ours[i] ) + ", Lua " + LuaOps.ToStringRaw( lua[i] );
		return s.ClassName + " " + state + ": " + ours.Count + " values, " + bad + " differ" + text;
	}

	static void All( LuaEntity e, List<string> names, LuaFunction f, List<object> into )
	{
		Empty( e );
		foreach ( var n in names ) One( e, n, f, into );
	}

	static void One( LuaEntity e, string n, LuaFunction f, List<object> into )
	{
		into.Add( f.Invoke2( e, n ) );
		Again( e );
		into.Add( f.Invoke2( e, n ) );
		into.Add( f.Invoke3( e, n, LuaOps.True ) );
	}

	static void Add( List<string> names, List<object> into, string name, object value )
	{
		foreach ( var v in LuaOps.All( value ) ) { names.Add( name ); into.Add( v ); }
	}

	static void AimAll( GmcSwepInst s, LuaEntity e, List<string> names, List<object> into )
	{
		Empty( e );
		var sway = e.Fields.RawGetStr( "GetFreeSwayAngles" ) as LuaFunction;
		for ( int i = 0; i < 1500; i++ ) Settle( e, sway );      // it follows its target a bit on every call
		foreach ( var n in "GetVM,GetFreeSwayAmount,GetFreeSwayAngles,GetShootDir,GetShootPos".Split( ',' ) ) Add( names, into, n, LuaOps.Call1( e.Fields.RawGetStr( n ), e ) );
		foreach ( var n in "RotateAroundPoint,RotateAroundPoint2".Split( ',' ) )
			Add( names, into, n, LuaOps.CallN( e.Fields.RawGetStr( n ), new object[] { e, new LuaVec( 10, -20, 30 ), new LuaAng( 12, 130, 4 ), new LuaVec( 1, 2, -3 ), new LuaVec( 0.5, -1, 2 ), new LuaAng( 3, -7, 11 ) } ) );
		var view = GmcModels.ViewOf( s );
		view.BoneScale[3] = new Vector3( 2, 2, 2 );
		s.VmBody = 0; s.VmBody2 = 0; s.VmSkin = 5;
		LuaOps.Call1( e.Fields.RawGetStr( "DoBodygroups" ), e );
		var bones = new List<int>( view.BoneScale.Keys );
		bones.Sort();
		var text = "";
		foreach ( var b in bones ) text += b + "=" + view.BoneScale[b] + " ";
		names.Add( "bones" ); into.Add( text );
		names.Add( "body groups" ); into.Add( s.VmBody + " " + s.VmBody2 + " skin " + s.VmSkin );
	}

	static void Settle( LuaEntity e, LuaFunction sway ) { sway.Invoke1( e ); if ( LuaOps.S.Depth == 0 ) GmcApi.State.Calls = 0; }

	static bool Near( object a, object b )
	{
		if ( a is double x && b is double y ) return Math.Abs( x - y ) < 0.002;
		if ( a is LuaVec v && b is LuaVec w ) return Math.Abs( v.X - w.X ) + Math.Abs( v.Y - w.Y ) + Math.Abs( v.Z - w.Z ) < 0.01;
		if ( a is LuaAng p && b is LuaAng q ) return Math.Abs( GmcMath.NormAngle( p.P - q.P ) ) + Math.Abs( GmcMath.NormAngle( p.Y - q.Y ) ) + Math.Abs( GmcMath.NormAngle( p.R - q.R ) ) < 0.01;
		return LuaOps.RawEquals( a, b );
	}

	static string Show( object v ) => v is LuaVec p ? p.X + " " + p.Y + " " + p.Z : v is LuaAng a ? a.P + " " + a.Y + " " + a.R : LuaOps.ToStringRaw( v );

	public static string Aim( string state )
	{
		var s = Held();
		if ( s?.Client is null || s.Client.Fields.RawGetStr( "GetShootDir" ) is not GmcArcFn ) return "no ARC9 weapon with the C# versions in hand; " + Installed();
		var e = s.Client;
		var was = new Dictionary<string, object>();
		foreach ( var slot in s.Ent.DtSlots.Values ) was[slot] = s.Ent.Fields.RawGetStr( slot );
		double clip = s.Clip1, next = s.Next1;
		var down = GmcWeapons.State.TestDown;
		var names = new List<string>(); var ours = new List<object>(); var again = new List<string>(); var lua = new List<object>();
		GmcWeapons.State.Client = true;
		try
		{
			Enter( s, state );
			Dt( s.Ent, "VisualRecoilPos", new LuaVec( 0.1, -0.4, 0.2 ) );
			AimAll( s, e, names, ours );
			Swap( e, true );
			AimAll( s, e, again, lua );
		}
		catch ( LuaError err ) { return state + " ERROR " + err.Traceback(); }
		finally
		{
			Swap( e, false );
			GmcWeapons.State.Client = false;
			GmcWeapons.State.TestDown = down;
			foreach ( var p in was ) s.Ent.Fields.RawSet( p.Key, p.Value );
			s.Clip1 = clip; s.Next1 = next;
			Empty( e );
		}
		int bad = ours.Count == lua.Count ? 0 : 1;
		var text = bad > 0 ? "\n  C# gave " + ours.Count + " values, Lua " + lua.Count : "";
		for ( int i = 0; i < ours.Count && i < lua.Count; i++ ) if ( !Near( ours[i], lua[i] ) ) { bad++; text += "\n  " + names[i] + ": C# " + Show( ours[i] ) + ", Lua " + Show( lua[i] ); }
		return s.ClassName + " " + state + ": aim and body groups, " + ours.Count + " values, " + bad + " differ" + text;
	}
}
