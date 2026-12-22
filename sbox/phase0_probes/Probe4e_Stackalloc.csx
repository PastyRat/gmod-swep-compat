// Phase 0 probe: Span over a normal array (stackalloc is a known compile error).
public static class ProbeSpan
{
	public static void Run() => GmcProbe.Check( "Span<T> over array", () => { Span<int> s = new int[4]; s[2] = 7; return s[2].ToString(); } );
}
