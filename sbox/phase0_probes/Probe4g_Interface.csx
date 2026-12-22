// Phase 0 probe: declaring and implementing an interface.
public interface IProbeCallable { string Call(); }
public sealed class ProbeCallable : IProbeCallable { public string Call() => "called"; }
public static class ProbeInterface
{
	public static void Run() => GmcProbe.Check( "own interface", () => { IProbeCallable c = new ProbeCallable(); return c.Call(); } );
}
