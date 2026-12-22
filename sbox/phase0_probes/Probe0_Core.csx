//
// Phase 0 probe: shared result log. Every other probe file reports through GmcProbe.
// Delete the probe folder once the results are written down in PHASE0_RESULTS.md.
//

public static class GmcProbe
{
	public static readonly List<string> Lines = new();

	public static void Check( string name, Func<string> test )
	{
		try
		{
			var detail = test();
			Lines.Add( $"PASS {name}: {detail}" );
			Log.Info( $"[gmodcompat probe] PASS {name}: {detail}" );
		}
		catch ( Exception e )
		{
			Lines.Add( $"FAIL {name}: {e.Message}" );
			Log.Info( $"[gmodcompat probe] FAIL {name}: {e.Message}" );
		}
	}

	public static string Report() => string.Join( "\n", Lines );
}
