//
// Phase 0 probe: speed. Breen interprets script code first and compiles hot code later
// ("tier up"), so each benchmark runs several rounds and reports every round's time.
//

public static class ProbePerf
{
	static double Fib( double n ) => n < 2 ? n : Fib( n - 1 ) + Fib( n - 2 );

	/// <summary>A tiny bytecode loop, shaped like the VM's dispatch loop will be.</summary>
	static double Dispatch( int iterations )
	{
		var code = new byte[] { 0, 1, 2, 3 };
		var regs = new double[4];
		for ( int i = 0; i < iterations; i++ )
		{
			for ( int pc = 0; pc < code.Length; pc++ )
			{
				switch ( code[pc] )
				{
					case 0: regs[0] += 1; break;
					case 1: regs[1] = regs[0] * 2; break;
					case 2: regs[2] = regs[1] - regs[0]; break;
					case 3: regs[3] += regs[2]; break;
				}
			}
		}
		return regs[3];
	}

	static string Time( Func<double> work )
	{
		var rounds = new List<string>();
		for ( int round = 0; round < 4; round++ )
		{
			var sw = System.Diagnostics.Stopwatch.StartNew();
			var result = work();
			rounds.Add( $"{sw.Elapsed.TotalMilliseconds:F1}ms" );
		}
		return string.Join( " / ", rounds );
	}

	public static void Run()
	{
		GmcProbe.Check( "perf fib(20) x4 rounds", () => Time( () => Fib( 20 ) ) );
		GmcProbe.Check( "perf dispatch 40k (160k ops) x4 rounds", () => Time( () => Dispatch( 40_000 ) ) );
		GmcProbe.Check( "perf Dictionary<ProbeValue> 50k ops x4", () => Time( () =>
		{
			var d = new Dictionary<ProbeValue, ProbeValue>();
			for ( int i = 0; i < 50_000; i++ ) d[new ProbeValue( i % 1000 )] = new ProbeValue( i );
			return d.Count;
		} ) );
		GmcProbe.Check( "perf Dictionary<object> boxed doubles 50k ops x4", () => Time( () =>
		{
			var d = new Dictionary<object, object>();
			for ( int i = 0; i < 50_000; i++ ) d[(double)(i % 1000)] = (double)i;
			return d.Count;
		} ) );
		GmcProbe.Check( "perf boxed-double arithmetic 200k x4", () => Time( () =>
		{
			object acc = 0.0;
			for ( int i = 0; i < 200_000; i++ ) acc = (double)acc + 1.0;
			return (double)acc;
		} ) );
	}
}
