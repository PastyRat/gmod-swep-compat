//
// Phase 3 loader check, driven by tests/test_loader.py: starts the loader's driver and reports.
//

public static class GmcLoaderCheck
{
	public static string Start()
	{
		var go = new GameObject( true, "gmc loader check" );
		go.Components.Create<GmcDriver>();
		return "started";
	}

	/// <summary>Counts and the first few error lines, for runs on real addons.</summary>
	public static string Errors( int max )
	{
		var b = GmcState.Box;
		var lines = b.Errors.Take( max ).Select( e => e.Replace( "\n", " | " ) );
		return "phase=" + b.Phase + " ran=" + b.Ran + " errors=" + b.Errors.Count + " registered=" + b.Registered.Count + " log=" + string.Join( " / ", b.Log ) + "\n" + string.Join( "\n", lines );
	}

	/// <summary>How long each loading phase took, its worst frame, and every single step over 50 ms.</summary>
	public static string Timing()
	{
		var b = GmcState.Box;
		return string.Join( "\n", b.Timing ) + "\nsteps over 50 ms:\n" + string.Join( "\n", b.Clock.Slowest );
	}

	/// <summary>Compares the C# weapons.Get and table.Copy with GMod's own Lua ones, for some of the registered classes.</summary>
	public static string CompareClasses( int start, int count )
	{
		var env = GmcState.Box.ServerEnv;
		if ( ( env.GetGlobal( "weapons" ) as LuaTable )?.RawGetStr( "Get" ) is not GmcWeaponGetFn get ) return "weapons.Get is not ours";
		if ( ( env.GetGlobal( "table" ) as LuaTable )?.RawGetStr( "Copy" ) is not GmcTableCopyFn copy ) return "table.Copy is not ours";
		int same = 0;
		var bad = "";
		for ( int i = start; i < start + count && i < GmcWeapons.State.AllClasses.Count; i++ )
		{
			var cls = GmcWeapons.State.AllClasses[i];
			var mine = LuaOps.Call1( get, cls );
			var d = Difference( mine, LuaOps.Call1( get.Stock(), cls ), 0 );
			if ( d == "" ) d = Difference( LuaOps.Call1( copy, mine ), LuaOps.Call1( copy.Stock(), mine ), 0 );
			if ( d == "" ) same++; else bad += "\n" + cls + ": " + d;
		}
		return same + " same" + bad;
	}

	/// <summary>The first difference between two values (tables by content, in order), or "".</summary>
	static string Difference( object a, object b, int depth )
	{
		if ( a is not LuaTable x || b is not LuaTable y ) return LuaOps.Eq( a, b ) || ( a is null && b is null ) ? "" : LuaOps.ToStringRaw( a ) + " / " + LuaOps.ToStringRaw( b );
		if ( x == y ) return "";
		if ( x.Meta != y.Meta ) return "metatable";
		if ( depth > 8 ) return "";
		int p = -1, q = -1;
		while ( true )
		{
			p = x.NextPosition( p );
			q = y.NextPosition( q );
			if ( p < 0 || q < 0 ) return p == q ? "" : "number of keys";
			if ( !LuaOps.Eq( x.KeyAt( p ), y.KeyAt( q ) ) ) return "key " + LuaOps.ToStringRaw( x.KeyAt( p ) ) + " / " + LuaOps.ToStringRaw( y.KeyAt( q ) );
			var d = Difference( x.ValueAt( p ), y.ValueAt( q ), depth + 1 );
			if ( d != "" ) return LuaOps.ToStringRaw( x.KeyAt( p ) ) + "." + d;
		}
	}

	public static string Status()
	{
		var b = GmcState.Box;
		return b.Phase + " idx=" + b.LoadIndex + " steps=" + ( b.Steps is null ? -1 : b.Steps.Count ) + " err=" + b.Errors.Count + " logn=" + b.Log.Count
			+ " | " + string.Join( " ## ", b.Errors.Take( 3 ).Select( e => e.Length > 700 ? e.Substring( 0, 700 ) : e ) );
	}

	public static string Slots()
	{
		var t = GameResource.Load<ScriptedEntity>( "gmodcompat/slots/weapon_000.sent" );
		return "slots=" + GmcWeapons.State.ClassBySlot.Count + " prefabs=" + GmcWeapons.State.PrefabIndex.Count + " slot0='" + t?.Title + "' dev=" + t?.Developer + " cat=" + t?.Category;
	}

	/// <summary>Weapons per spawn menu folder, and the entries the Weapons page's tab bar and sidebar really show.</summary>
	public static string Folders()
	{
		var counts = new Dictionary<string, int>();
		foreach ( var path in GmcWeapons.State.ClassBySlot.Keys )
		{
			var slot = GameResource.Load<ScriptedEntity>( path );
			var key = slot.Category;
			counts[key] = counts.TryGetValue( key, out var c ) ? c + 1 : 1;
		}
		var text = "";
		foreach ( var k in counts.Keys.OrderBy( k => k ) ) text += k + " = " + counts[k] + "\n";
		text += "icons: " + GmcState.Box.IconReport + "\n";
		text += "section=" + ( GmcState.Box.MenuHeader is not null ) + "\n";
		var host = Game.ActiveScene.Get<SpawnMenuHost>();
		if ( host is null || host.Panel is null ) return text + "no spawn menu";
		foreach ( var p in host.Panel.Descendants )
		{
			if ( p is TabPanel tp && tp.TabBar.Tabs.Any( t => t.UserData is WeaponsPage ) )
				foreach ( var t in tp.TabBar.Tabs ) text += "tab " + t.Text + ( t.Selected ? " *" : "" ) + "\n";
			if ( p is WeaponsPage )
				foreach ( var d in p.Descendants ) if ( d is Label l && l.Text is not null && l.Text != "" ) text += "  label " + l.Text + "\n";
		}
		return text;
	}

	public static string Weapons()
	{
		return string.Join( " ", GmcState.Box.Registered.Where( r => r.Contains( " weapon " ) && r.StartsWith( "server" ) ).Select( r => r.Substring( 14 ) ).Take( 40 ) );
	}

	public static string Report()
	{
		var b = GmcState.Box;
		string G( LuaEnv e, string k ) => e is null ? "<no env>" : LuaOps.ToStringRaw( e.GetGlobal( k ) );
		return "phase=" + b.Phase + "\nran=" + b.Ran + "\nerrors=" + b.Errors.Count +
			"\nserver_order=" + G( b.ServerEnv, "FX_ORDER" ) + "\nclient_order=" + G( b.ClientEnv, "FX_ORDER" ) +
			"\nserver_include=" + G( b.ServerEnv, "FX_INCLUDE" ) + "\nserver_helper=" + G( b.ServerEnv, "FX_HELPER" ) +
			"\nclient_helper=" + G( b.ClientEnv, "FX_HELPER" ) + "\nserver_side=" + G( b.ServerEnv, "FX_SIDE" ) +
			"\nclient_side=" + G( b.ClientEnv, "FX_SIDE" ) + "\nlog=" + string.Join( " / ", b.Log ) +
			"\nfirst_error=" + ( b.Errors.Count > 0 ? b.Errors[0] : "" );
	}
}

