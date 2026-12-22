// Phase 0 probe: is reflection usable? (Own file: a compile error only loses this result.)
public static class ProbeReflection
{
	public static void Run() => GmcProbe.Check( "reflection typeof().GetMethods", () => typeof( ProbeTable ).GetMethods().Length.ToString() );
}
