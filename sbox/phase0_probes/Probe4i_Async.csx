// Phase 0 probe: can a long loop be split across frames with async/await to dodge the loop guard?
public static class ProbeAsync
{
	public static async void Run()
	{
		long total = 0;
		for ( int chunk = 0; chunk < 5; chunk++ )
		{
			for ( int i = 0; i < 500_000; i++ ) total += i;
			await GameTask.Yield();
		}
		Log.Info( $"[gmodcompat probe] PASS async chunked loop 2.5M iterations: total={total}" );
	}
}
