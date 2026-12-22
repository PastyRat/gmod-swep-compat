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

