// Phase 0 probe: is raw System.IO blocked? (Expected: yes.)
public static class ProbeFile
{
	public static void Run() => GmcProbe.Check( "System.IO.File", () => System.IO.File.Exists( "C:/Windows/win.ini" ).ToString() );
}
