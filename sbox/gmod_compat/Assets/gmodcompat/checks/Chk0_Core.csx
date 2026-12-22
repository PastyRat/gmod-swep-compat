//
// Phase 0b checks. Throwaway: these files go once the results are in PHASE0_RESULTS.md.
// Each check logs "[gmodcompat check] PASS/FAIL name: detail" as it runs.
//

public static class GmcCheck
{
	public static string Check( string name, Func<string> test )
	{
		string line;
		try
		{
			line = $"PASS {name}: {test()}";
		}
		catch ( Exception e )
		{
			line = $"FAIL {name}: {e.Message}";
		}
		Log.Info( "[gmodcompat check] " + line );
		return line;
	}
}

/// <summary>
/// Stand-in for the real registry: translated files add their entry point here from a
/// top-level statement, and the loader calls them by Lua path.
/// </summary>
public static class GmcRegistry
{
	public static readonly Dictionary<string, Func<object, object>> Entries = new();

	public static void Add( string luaPath, Func<object, object> main ) => Entries[luaPath] = main;

	/// <summary>Function objects registered by generated files (classes, not lambdas).</summary>
	public static readonly Dictionary<string, GmcFn> Fns = new();
}

/// <summary>
/// Stand-in for LuaFunction as a class hierarchy: the translator would emit one subclass per Lua
/// function, with upvalues as fields, instead of a C# lambda.
/// </summary>
public class GmcFn
{
	public virtual object Call( object arg ) => "base Call (override not used)";
}

/// <summary>Stand-in for a runtime type that translated code calls into.</summary>
public sealed class GmcRuntimeProbe
{
	public string Hello( string from ) => "runtime reached from " + from;
}

