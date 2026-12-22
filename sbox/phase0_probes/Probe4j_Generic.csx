// Phase 0 probe: declaring our own generic class.
public sealed class ProbeBox<T> { public T Value; public ProbeBox( T v ) => Value = v; }
public static class ProbeGeneric
{
	public static void Run() => GmcProbe.Check( "own generic class", () => new ProbeBox<string>( "boxed" ).Value );
}
