//
// Runs one of tests/lua/play's translated chunks inside the running game (tests/compat_check.py).
//

public static class GmcCompatCheck
{
	/// <summary>Runs a loaded chunk in the server's Lua state and returns the string it returned.</summary>
	public static string Run( string chunk )
	{
		var env = GmcState.Box.ServerEnv;
		if ( env is null ) return "the loader isn't running";
		try { return LuaOps.ToStringRaw( LuaOps.At( env.RunChunk( chunk, LuaOps.Empty ), 0 ) ); }
		catch ( LuaError e ) { return "FAIL " + e.Traceback(); }
	}

	/// <summary>A global of the server's Lua state, as text.</summary>
	public static string Global( string name ) => LuaOps.ToStringRaw( GmcState.Box.ServerEnv.G.RawGetStr( name ) );

	/// <summary>Health and maximum as the engine has them, to compare with what Lua says.</summary>
	public static string Engine()
	{
		var p = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		return "player " + p.Health + "/" + p.MaxHealth + " npc " + GmcProbe.NpcHealth();
	}
}
