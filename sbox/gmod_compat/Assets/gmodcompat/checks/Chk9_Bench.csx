//
// Times single operations without the profiler's wrappers: microseconds each, over n calls in one go.
//   GmcBench.Ops( n )                     the runtime's own building blocks, on the weapon in hand
//   GmcBench.Method( "Name arg arg", n )  a method of the held weapon's client side ("sv:Name": the server's); "true" is a boolean
//

public static class GmcBench
{
	static double Now() => GmcApi.Sys.Elapsed.TotalMilliseconds * 1000;

	static LuaEntity Held( bool server )
	{
		foreach ( var x in GmcWeapons.State.Insts.Values ) if ( x.Deployed && x.Client is not null ) return server ? x.Ent : x.Client;
		return null;
	}

	static void Calls( LuaFunction f, object[] args, int n )
	{
		for ( int i = 0; i < n; i++ )
			if ( args.Length == 0 ) f.Invoke0();
			else if ( args.Length == 1 ) f.Invoke1( args[0] );
			else if ( args.Length == 2 ) f.Invoke2( args[0], args[1] );
			else if ( args.Length == 3 ) f.Invoke3( args[0], args[1], args[2] );
			else f.InvokeN( args );
	}
	static void Gets( object e, string k, int n ) { for ( int i = 0; i < n; i++ ) LuaOps.IndexStr( e, k ); }
	static void Sets( object e, string k, int n ) { for ( int i = 0; i < n; i++ ) LuaOps.SetIndexStr( e, k, LuaOps.True ); }
	static void Texts( string a, string b, int n ) { for ( int i = 0; i < n; i++ ) LuaOps.Concat( a, b ); }
	static void Tables( int n ) { for ( int i = 0; i < n; i++ ) new LuaTable().RawSet( "a", LuaOps.True ); }
	static void Boxes( double d, int n ) { object o = d; for ( int i = 0; i < n; i++ ) o = LuaOps.Add( o, o ); }

	static string Per( string name, double from, int n ) => name + " " + Math.Round( ( Now() - from ) / n, 2 ) + "\n";

	public static string Ops( int n )
	{
		var e = Held( false );
		if ( e is null ) return "no Lua weapon in hand";
		var env = GmcState.Box.ClientEnv;
		var text = "";
		GmcWeapons.State.Client = true;
		try
		{
			double t = Now(); Gets( e, "Primary", n ); text += Per( "own field", t, n );
			t = Now(); Gets( e, "Clip1", n ); text += Per( "engine method lookup", t, n );
			t = Now(); Gets( e, "NoSuchField", n ); text += Per( "missing field", t, n );
			t = Now(); Gets( e.Fields.RawGetStr( "dt" ), "Reloading", n ); text += Per( "dt field", t, n );
			t = Now(); Sets( e, "GmcBenchField", n ); text += Per( "set field", t, n );
			t = Now(); Texts( "GetProcessed", "Value", n ); text += Per( "join two strings", t, n );
			t = Now(); Tables( n ); text += Per( "new table with a field", t, n );
			t = Now(); Boxes( 1.5, n ); text += Per( "add", t, n );
			text += Call( env, "CurTime", new object[0], n ) + Call( env, "isfunction", new object[] { 1.0 }, n ) + Call( env, "IsValid", new object[] { e }, n ) + Call( env, "LocalPlayer", new object[0], n );
			text += Call( env, "Vector", new object[] { 1.0, 2.0, 3.0 }, n ) + Call( env, "Matrix", new object[0], n );
			text += Call( env, "hook.Run", new object[] { "GmcNobodyListens", e }, n ) + Call( env, "engine.TickCount", new object[0], n );
			foreach ( var m in "GetOwner,Clip1,IsValid,GetNextPrimaryFire,GetTable".Split( ',' ) ) text += Timed( "self:" + m, e.Field( m ) as LuaFunction, new object[] { e }, n );
			var ply = LuaOps.Call1( e.Field( "GetOwner" ), e );
			foreach ( var m in "IsValid,IsNPC,OnGround,IsSprinting,Crouching,GetMoveType,GetAbsVelocity,EyeAngles,GetViewModel,GetWalkSpeed".Split( ',' ) ) text += Timed( "owner:" + m, LuaOps.IndexStr( ply, m ) as LuaFunction, new object[] { ply }, n );
			var vm = LuaOps.Call1( LuaOps.IndexStr( ply, "GetViewModel" ), ply );
			foreach ( var m in "GetBoneCount,SetupBones,GetModel".Split( ',' ) ) text += Timed( "vm:" + m, LuaOps.IndexStr( vm, m ) as LuaFunction, new object[] { vm }, n );
			foreach ( var m in "GetBoneMatrix,GetBoneName,GetManipulateBoneScale".Split( ',' ) ) text += Timed( "vm:" + m, LuaOps.IndexStr( vm, m ) as LuaFunction, new object[] { vm, 1.0 }, n );
			text += Timed( "vm:LookupBone", LuaOps.IndexStr( vm, "LookupBone" ) as LuaFunction, new object[] { vm, "ValveBiped.Bip01_R_Hand" }, n );
			text += Timed( "vm:ManipulateBoneScale", LuaOps.IndexStr( vm, "ManipulateBoneScale" ) as LuaFunction, new object[] { vm, 1.0, new LuaVec( 1, 1, 1 ) }, n );
		}
		finally { GmcWeapons.State.Client = false; e.Fields.RawSet( "GmcBenchField", null ); }
		return text;
	}

	static string Call( LuaEnv env, string path, object[] args, int n )
	{
		object v = env.G;
		foreach ( var k in path.Split( '.' ) ) v = LuaOps.Index( v, k );
		return Timed( path, v as LuaFunction, args, n );
	}

	static string Timed( string name, LuaFunction f, object[] args, int n )
	{
		if ( f is null ) return name + " is missing\n";
		try { double t = Now(); Calls( f, args, n ); return Per( name, t, n ); }
		catch ( LuaError e ) { return name + " ERROR " + e.Message + "\n"; }
	}

	public static string Method( string call, int n )
	{
		bool server = call.StartsWith( "sv:" );
		var e = Held( server );
		if ( e is null ) return "no Lua weapon in hand";
		var parts = ( server ? call.Substring( 3 ) : call ).Split( ' ' );
		var args = new object[parts.Length];
		args[0] = e;
		for ( int i = 1; i < parts.Length; i++ ) args[i] = parts[i] == "true" ? LuaOps.True : (object)parts[i];
		GmcWeapons.State.Client = !server;
		try { return Timed( call, e.Field( parts[0] ) as LuaFunction, args, n ); }
		finally { GmcWeapons.State.Client = false; }
	}

	/// <summary>Runs a loaded chunk in the client state and gives back the text it returns.</summary>
	public static string Lua( string chunk )
	{
		GmcWeapons.State.Client = true;
		try { return LuaOps.ToStringRaw( LuaOps.At( GmcState.Box.ClientEnv.RunChunk( chunk, null ), 0 ) ); }
		catch ( LuaError e ) { return "ERROR " + e.Traceback(); }
		finally { GmcWeapons.State.Client = false; }
	}
}
