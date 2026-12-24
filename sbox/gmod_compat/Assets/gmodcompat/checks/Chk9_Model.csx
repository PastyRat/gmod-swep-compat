//
// Profiler for a held Lua weapon: every function of its client and server tables is wrapped, so the time each takes
// (own time, without the wrapped functions it calls) can be listed.
//   GmcProf.Start()      wraps the held weapon's functions and the listeners of every hook
//   GmcProf.Report( n )  the n functions with the most own time since Start, per frame, and puts everything back
//

public sealed class GmcTimedFn : LuaFunction
{
	public readonly LuaFunction Inner;
	readonly string _name;
	public int Calls;
	public double Own, All;
	public GmcTimedFn( LuaFunction inner, string name ) { Inner = inner; _name = name; }
	public override string Name => _name;
	public override object InvokeN( object[] args )
	{
		double t = GmcApi.Sys.Elapsed.TotalMilliseconds, outer = GmcProf.Data.Inner;
		GmcProf.Data.Inner = 0;
		try { return Inner.InvokeN( args ); }
		finally
		{
			double ms = GmcApi.Sys.Elapsed.TotalMilliseconds - t;
			Calls++; All += ms; Own += ms - GmcProf.Data.Inner;
			GmcProf.Data.Inner = outer + ms;
		}
	}
}

public sealed class GmcProfData
{
	public double Inner;
	public double From;
	public double Frame;
	public readonly List<GmcTimedFn> Fns = new();
	public readonly List<LuaTable> Tables = new();
}

public static class GmcProf
{
	public static readonly GmcProfData Data = new GmcProfData();

	static void Wrap( LuaTable t, string pre )
	{
		if ( t is null ) return;
		Data.Tables.Add( t );
		var keys = new List<object>();
		for ( int p = t.NextPosition( -1 ); p >= 0; p = t.NextPosition( p ) ) if ( t.ValueAt( p ) is LuaFunction && t.ValueAt( p ) is not GmcTimedFn ) keys.Add( t.KeyAt( p ) );
		foreach ( var k in keys )
		{
			var fn = new GmcTimedFn( (LuaFunction)t.RawGet( k ), pre + LuaOps.ToStringRaw( k ) );
			Data.Fns.Add( fn );
			t.RawSet( k, fn );
		}
	}

	static void Hooks( LuaEnv env, string pre )
	{
		var all = LuaOps.Call0( ( env.GetGlobal( "hook" ) as LuaTable ).RawGetStr( "GetTable" ) ) as LuaTable;
		for ( int p = all.NextPosition( -1 ); p >= 0; p = all.NextPosition( p ) ) Wrap( all.ValueAt( p ) as LuaTable, pre + LuaOps.ToStringRaw( all.KeyAt( p ) ) + "/" );
	}

	public static string Start()
	{
		Stop();
		var box = GmcState.Box;
		foreach ( var s in GmcWeapons.State.Insts.Values )
		{
			if ( !s.Deployed ) continue;
			Wrap( s.Ent.Fields, "sv:" );
			Wrap( s.Client?.Fields, "cl:" );
		}
		Hooks( box.ServerEnv, "sv hook " );
		Hooks( box.ClientEnv, "cl hook " );
		Data.From = GmcApi.Sys.Elapsed.TotalMilliseconds;
		Data.Frame = GmcModels.State.Frame;
		return Data.Fns.Count + " functions";
	}

	static void Stop()
	{
		foreach ( var t in Data.Tables )
		{
			var keys = new List<object>();
			for ( int p = t.NextPosition( -1 ); p >= 0; p = t.NextPosition( p ) ) if ( t.ValueAt( p ) is GmcTimedFn ) keys.Add( t.KeyAt( p ) );
			foreach ( var k in keys ) t.RawSet( k, ( (GmcTimedFn)t.RawGet( k ) ).Inner );
		}
		Data.Tables.Clear(); Data.Fns.Clear(); Data.Inner = 0;
	}

	public static string Report( int n )
	{
		double frames = Math.Max( 1, GmcModels.State.Frame - Data.Frame );
		double wall = GmcApi.Sys.Elapsed.TotalMilliseconds - Data.From, sum = 0;
		var list = new List<GmcTimedFn>( Data.Fns );
		list.Sort( ( a, b ) => b.Own.CompareTo( a.Own ) );
		foreach ( var f in list ) sum += f.Own;
		var text = frames + " frames of " + Math.Round( wall / frames, 1 ) + " ms, wrapped Lua " + Math.Round( sum / frames, 1 ) + " ms\n";
		for ( int i = 0; i < n && i < list.Count; i++ )
			text += list[i].Name + "  own " + Math.Round( list[i].Own / frames, 2 ) + "  all " + Math.Round( list[i].All / frames, 2 ) + "  calls " + Math.Round( (double)list[i].Calls / frames, 1 ) + "\n";
		Stop();
		return text;
	}
}
