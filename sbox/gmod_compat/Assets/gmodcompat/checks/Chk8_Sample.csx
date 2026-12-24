//
// Picks a few weapons that stand for all of them: one (or n) of each type, so the slow checks needn't try every weapon.
// The type comes from GMod's own hold types and ammo names, never from an addon's names.
//

public static class GmcSample
{
	static readonly string[] Types = { "ar", "pistol", "shotgun", "sniper", "melee", "rocket", "grenade" };

	/// <summary>"" for a weapon that is none of the types (tools, mines, submachine guns, grenade launchers) or that players can't spawn (bases).</summary>
	static string TypeOf( LuaTable w )
	{
		if ( !LuaOps.Truthy( w.RawGetStr( "Spawnable" ) ) && !LuaOps.Truthy( w.RawGetStr( "AdminSpawnable" ) ) && !LuaOps.Truthy( w.RawGetStr( "AdminOnly" ) ) ) return "";
		var hold = ( w.RawGetStr( "HoldType" ) as string ?? "" ).ToLowerInvariant();
		var ammo = ( ( w.RawGetStr( "Primary" ) as LuaTable )?.RawGetStr( "Ammo" ) as string ?? "" ).ToLowerInvariant();
		if ( ammo == "" ) ammo = ( w.RawGetStr( "Ammo" ) as string ?? "" ).ToLowerInvariant();      // some bases fill in Primary only when the weapon is made
		if ( hold == "melee" || hold == "melee2" || hold == "knife" || hold == "fist" ) return "melee";
		if ( hold == "grenade" ) return "grenade";
		if ( ammo.StartsWith( "rpg" ) ) return "rocket";
		if ( ammo == "buckshot" ) return "shotgun";
		if ( ammo.StartsWith( "sniper" ) || ammo == "xbowbolt" ) return "sniper";
		if ( ammo == "pistol" || ammo == "357" ) return "pistol";
		return ammo == "ar2" ? "ar" : "";
	}

	/// <summary>"type=class" for up to n weapons of each type, spread over the class list, and always the same ones for the same addons.</summary>
	static List<string> Pick( int n, string section )
	{
		var found = new Dictionary<string, List<string>>();
		var get = ( GmcState.Box.ServerEnv.GetGlobal( "weapons" ) as LuaTable )?.RawGetStr( "Get" );
		var folders = GmcSpawnMenu.Folders();
		foreach ( var c in GmcWeapons.State.AllClasses.ToList() )
			if ( section == "" || GmcSpawnMenu.FolderOf( folders, c ).Contains( section ) ) Sort( found, get, c );
		var picked = new List<string>();
		foreach ( var t in Types ) if ( found.TryGetValue( t, out var all ) ) Spread( picked, t, all, n );
		return picked;
	}

	static void Sort( Dictionary<string, List<string>> found, object get, string c )
	{
		if ( get is null || LuaOps.Call1( get, c ) is not LuaTable w ) return;
		var t = TypeOf( w );
		if ( t == "" ) return;
		if ( !found.ContainsKey( t ) ) found[t] = new List<string>();
		found[t].Add( c );
	}

	static void Spread( List<string> picked, string type, List<string> all, int n )
	{
		int count = Math.Min( n, all.Count );
		for ( int i = 0; i < count; i++ ) picked.Add( type + "=" + all[i * all.Count / count] );
	}

	/// <summary>Takes these weapons (comma-separated classes) away, so that giving them again gives new, full ones.</summary>
	public static string Take( string classes )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int n = 0;
		foreach ( var s in player.GetComponentsInChildren<LuaSwep>( true ).ToList() )
			if ( ( "," + classes + "," ).Contains( "," + s.LuaClass + "," ) ) { s.GameObject.Destroy(); n++; }
		return "took " + n;
	}

	/// <summary>Gives the player n weapons of each type; answers "type=class,type=class...".</summary>
	public static string Give( int n ) => GiveFrom( n, "" );

	/// <summary>The same, only from the spawn menu sections with this text in their name.</summary>
	public static string GiveFrom( int n, string section )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player";
		var picked = Pick( n, section );
		foreach ( var p in picked ) GmcSwep.Give( player, p.Split( '=' )[1] );
		return string.Join( ",", picked );
	}
}
