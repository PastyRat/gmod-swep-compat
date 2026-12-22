// Phase 0 probe: is GetType() usable on our own objects? (It failed on Breen's ScriptException.)
public static class ProbeTypeName
{
	public static void Run() => GmcProbe.Check( "GetType on own class", () => new ProbeTable().GetType().Name );
}
