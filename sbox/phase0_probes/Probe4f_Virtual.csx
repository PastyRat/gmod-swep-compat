// Phase 0 probe: virtual/override on a non-abstract base class.
public class ProbeVirtualBase { public virtual string Name() => "base"; }
public sealed class ProbeVirtualDerived : ProbeVirtualBase { public override string Name() => "derived"; }
public static class ProbeVirtual
{
	public static void Run() => GmcProbe.Check( "virtual/override", () => { ProbeVirtualBase b = new ProbeVirtualDerived(); return b.Name(); } );
}
