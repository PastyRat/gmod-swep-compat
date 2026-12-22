// Phase 0 probe: is Regex usable? (Lua patterns will be hand-written either way.)
public static class ProbeRegex
{
	public static void Run() => GmcProbe.Check( "Regex", () => System.Text.RegularExpressions.Regex.IsMatch( "abc", "b" ).ToString() );
}
