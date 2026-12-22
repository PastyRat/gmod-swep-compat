//
// Checks 1, 2, 3 and 7: loading generated C# with Game.Scripting.LoadFile from addon script code.
//

public static class GmcLoadCheck
{
	const string Quote = "\"";

	static string Diag( ScriptSystem.FileLoadResult r ) =>
		$"Success={r.Success} Published={r.Published} Diagnostics=[{string.Join( " | ", r.Diagnostics.Select( d => d.ToString() ) )}]";

	/// <summary>
	/// Checks 1 and 3, step 1: load a generated file. Loading publishes a new script generation,
	/// which invalidates closures still running in this call, so verification is a separate call.
	/// </summary>
	public static string BasicLoad()
	{
		var src =
			"public static class L_chk_basic\n" +
			"{\n" +
			"	public static object Main( object env ) => new GmcRuntimeProbe().Hello( " + Quote + "generated code" + Quote + " );\n" +
			"}\n" +
			"GmcRegistry.Add( " + Quote + "lua/chk/basic.lua" + Quote + ", a => L_chk_basic.Main( a ) );\n";
		return "basic load: " + Diag( Game.Scripting.LoadFile( "gmodcompat/chk/basic.csx", src ) );
	}

	public static string BasicVerify()
	{
		var lines = new List<string>();
		lines.Add( GmcCheck.Check( "top-level statement in loaded file ran", () =>
			GmcRegistry.Entries.ContainsKey( "lua/chk/basic.lua" ) ? "registered itself" : throw new Exception( "not registered" ) ) );
		lines.Add( GmcCheck.Check( "registered entry calls runtime type", () => (string)GmcRegistry.Entries["lua/chk/basic.lua"]( null ) ) );
		return string.Join( "\n", lines );
	}

	/// <summary>Check 7, step 1: a compile error on a known line (line 4).</summary>
	public static string ErrorCompile()
	{
		// A syntax error on line 4 (an undefined name only fails when the code runs, so use broken syntax).
		var bad = "public static class L_chk_bad\n{\n	public static object Main( object env )\n	{ return 1 +; }\n}\n";
		var r = Game.Scripting.LoadFile( "gmodcompat/chk/bad.csx", bad );
		Game.Scripting.RemoveFile( "gmodcompat/chk/bad.csx" );
		return "compile error: " + Diag( r );
	}

	/// <summary>Check 7, step 2: load a file whose entry throws on generated line 6.</summary>
	public static string ErrorRuntimeLoad()
	{
		var thrower =
			"public static class L_chk_throw\n" +
			"{\n" +
			"	public static object Main( object env )\n" +
			"	{\n" +
			"		var x = 1;\n" +
			"		throw new Exception( " + Quote + "lua error on generated line 6" + Quote + " );\n" +
			"	}\n" +
			"}\n" +
			"GmcRegistry.Add( " + Quote + "lua/chk/throw.lua" + Quote + ", a => L_chk_throw.Main( a ) );\n";
		return "thrower load: " + Diag( Game.Scripting.LoadFile( "gmodcompat/chk/throw.csx", thrower ) );
	}

	/// <summary>Check 7, step 3: what the caught exception carries.</summary>
	public static string ErrorRuntimeVerify()
	{
		try
		{
			GmcRegistry.Entries["lua/chk/throw.lua"]( null );
			return "FAIL runtime error: no exception";
		}
		catch ( Exception e )
		{
			return $"runtime error: message='{e.Message}' inner='{e.InnerException?.Message}'";
		}
	}

	/// <summary>
	/// Check 2: load <paramref name="files"/> generated files of about <paramref name="methods"/> × 120 bytes each,
	/// shaped like translated Lua (one class per file, many small methods), and time it.
	/// </summary>
	public static string Scale( int files, int methods )
	{
		var sources = new Dictionary<string, string>();
		long bytes = 0;
		for ( int f = 0; f < files; f++ )
		{
			var sb = new System.Text.StringBuilder();
			sb.Append( $"public static class L_chk_scale_{files}_{f}\n{{\n" );
			for ( int m = 0; m < methods; m++ )
			{
				sb.Append( $"	public static object F{m}( object a, object b ) {{ if ( a is double x && b is double y ) return x + y * {m}; return null; }}\n" );
			}
			sb.Append( "}\n" );
			sb.Append( $"GmcRegistry.Add( {Quote}lua/chk/scale_{files}_{f}.lua{Quote}, a => L_chk_scale_{files}_{f}.F0( 1.0, 2.0 ) );\n" );
			var text = sb.ToString();
			bytes += text.Length;
			sources[$"gmodcompat/chk/scale_{files}_{f}.csx"] = text;
		}

		var sw = System.Diagnostics.Stopwatch.StartNew();
		int ok = 0, failed = 0;
		string firstError = null;
		foreach ( var pair in sources )
		{
			var r = Game.Scripting.LoadFile( pair.Key, pair.Value );
			if ( r.Success ) ok++;
			else
			{
				failed++;
				firstError ??= string.Join( " | ", r.Diagnostics.Select( d => d.ToString() ) );
			}
		}
		var loadMs = sw.Elapsed.TotalMilliseconds;

		return $"scale {files} files x {methods} methods: {bytes / 1024} KB total, ok={ok} failed={failed}, load {loadMs:F0} ms ({loadMs / files:F1} ms/file)" +
			(firstError is null ? "" : $", first error: {firstError}");
	}

	/// <summary>Check 2, step 2: call every loaded file's entry once and time it.</summary>
	public static string ScaleCall( int files )
	{
		var sw = System.Diagnostics.Stopwatch.StartNew();
		object last = null;
		int missing = 0;
		for ( int f = 0; f < files; f++ )
		{
			if ( GmcRegistry.Entries.TryGetValue( $"lua/chk/scale_{files}_{f}.lua", out var entry ) ) last = entry( null );
			else missing++;
		}
		return $"scale {files} calls: {sw.Elapsed.TotalMilliseconds:F1} ms, missing={missing}, result={last}";
	}

	/// <summary>Closure lifetime, step 1: a generated file registers a lambda and a GmcFn subclass instance.</summary>
	public static string LifetimeLoadA()
	{
		var src =
			"public sealed class L_chk_fn_a : GmcFn\n" +
			"{\n" +
			"	public double Upvalue;\n" +
			"	public override object Call( object arg ) { Upvalue += 1; return " + Quote + "virtual Call ok, upvalue=" + Quote + " + Upvalue; }\n" +
			"}\n" +
			"public static class L_chk_entry_a\n" +
			"{\n" +
			"	public static object Main( object env ) => " + Quote + "entry A ran" + Quote + ";\n" +
			"}\n" +
			"GmcRegistry.Fns[" + Quote + "a" + Quote + "] = new L_chk_fn_a();\n" +
			"GmcRegistry.Add( " + Quote + "lua/chk/lifetime_a.lua" + Quote + ", a => L_chk_entry_a.Main( a ) );\n";
		return "lifetime A load: " + Diag( Game.Scripting.LoadFile( "gmodcompat/chk/lifetime_a.csx", src ) );
	}

	/// <summary>Closure lifetime, step 2: load an unrelated file, publishing a new generation.</summary>
	public static string LifetimeLoadB()
	{
		var src = "public static class L_chk_other_b\n{\n	public static object Main( object env ) => null;\n}\n";
		return "lifetime B load: " + Diag( Game.Scripting.LoadFile( "gmodcompat/chk/lifetime_b.csx", src ) );
	}

	/// <summary>Closure lifetime, step 3: which of A's registrations still work after B loaded?</summary>
	public static string LifetimeVerify()
	{
		var lines = new List<string>();
		try { lines.Add( "lambda from A: " + GmcRegistry.Entries["lua/chk/lifetime_a.lua"]( null ) ); }
		catch ( Exception e ) { lines.Add( "lambda from A FAILED: " + e.Message ); }
		try { lines.Add( "GmcFn instance from A: " + GmcRegistry.Fns["a"].Call( null ) + " / again: " + GmcRegistry.Fns["a"].Call( null ) ); }
		catch ( Exception e ) { lines.Add( "GmcFn instance from A FAILED: " + e.Message ); }
		return string.Join( "\n", lines );
	}

	/// <summary>Check 8: load one shared and one server-only file on the host; each logs where it runs.</summary>
	public static string ReplLoad()
	{
		var shared = "Log.Info( $" + Quote + "[gmodcompat check] repl SHARED file ran, IsHost={Networking.IsHost}" + Quote + " );\n";
		var server = "Log.Info( $" + Quote + "[gmodcompat check] repl SERVER file ran, IsHost={Networking.IsHost}" + Quote + " );\n";
		var a = Game.Scripting.LoadFile( "gmodcompat/chk/repl_shared.csx", shared );
		var b = Game.Scripting.LoadFile( "gmodcompat/chk/repl_only.server.csx", server );
		return $"repl load: shared {Diag( a )}; server {Diag( b )}";
	}

	/// <summary>Remove the scale files again so they don't pile up across runs.</summary>
	public static string Cleanup( int files )
	{
		for ( int f = 0; f < files; f++ ) Game.Scripting.RemoveFile( $"gmodcompat/chk/scale_{files}_{f}.csx" );
		return "removed";
	}
}

