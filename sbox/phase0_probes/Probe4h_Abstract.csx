// Phase 0 probe: abstract class with no abstract members.
public abstract class ProbeAbstractBase { public string Hello() => "abstract base ok"; }
public sealed class ProbeAbstractDerived : ProbeAbstractBase { }
public static class ProbeAbstract
{
	public static void Run() => GmcProbe.Check( "abstract class (no abstract members)", () => new ProbeAbstractDerived().Hello() );
}
