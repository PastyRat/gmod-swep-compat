//
// Runs a translated Lua chunk in a fresh Lua state and returns what it printed, for
// tests/run_semantics.py (called through sbox-cli run_csharp -> Game.Scripting.CreateScript).
//

/// <summary>advance( seconds ): moves the API's clock on, then runs due timers and queued console commands (tests only).</summary>
public sealed class GmcAdvanceFn : LuaFunction
{
	readonly LuaEnv _env;
	public GmcAdvanceFn( LuaEnv env ) { _env = env; }
	public override string Name => "advance";
	public override object Invoke1( object a )
	{
		GmcApi.State.Now += (double)a;
		GmcApi.RunTimers( _env );
		GmcApi.RunCommands();
		return null;
	}
}

public static class LuaTestRunner
{
	/// <summary>Like RunChain, but with the GMod API installed and an advance( dt ) clock function.</summary>
	public static string RunApiChain( string sources )
	{
		var env = new LuaEnv();
		env.Output = new List<string>();
		GmcApi.State.Now = 100;
		GmcApi.Install( env );
		env.G.RawSet( "advance", new GmcAdvanceFn( env ) );
		try
		{
			foreach ( var source in sources.Split( '|' ) )
				env.RunChunk( source, LuaOps.Empty );
		}
		catch ( LuaError e ) { env.Output.Add( "UNCAUGHT LUA ERROR: " + e.Traceback() ); }
		catch ( Exception e ) { env.Output.Add( "HOST EXCEPTION: " + e.Message ); }
		return string.Join( "\n", env.Output );
	}

	public static string Run( string source ) => RunChain( source );

	/// <summary>Runs several chunks ("a.lua|b.lua|test.lua") one after another in one Lua state.</summary>
	public static string RunChain( string sources )
	{
		var env = new LuaEnv();
		env.Output = new List<string>();
		try
		{
			foreach ( var source in sources.Split( '|' ) )
				env.RunChunk( source, LuaOps.Empty );
		}
		catch ( LuaError e )
		{
			env.Output.Add( "UNCAUGHT LUA ERROR: " + e.Traceback() );
		}
		catch ( Exception e )
		{
			env.Output.Add( "HOST EXCEPTION: " + e.Message );
		}
		return string.Join( "\n", env.Output );
	}
}

