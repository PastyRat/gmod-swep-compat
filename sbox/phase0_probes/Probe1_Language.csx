//
// Phase 0 probe: language features the Lua VM will lean on. Kept in its own file so a
// compile failure here doesn't hide results from the other probes.
//

public enum ProbeKind : byte { Nil, Bool, Number, String, Table }

/// <summary>A cut-down LuaValue. Scripts cannot declare structs, so this is a class.</summary>
public sealed class ProbeValue
{
	public readonly ProbeKind Kind;
	public readonly double Number;
	public readonly object Ref;

	public ProbeValue( double n ) { Kind = ProbeKind.Number; Number = n; Ref = null; }
	public ProbeValue( string s ) { Kind = ProbeKind.String; Number = 0; Ref = s; }
	public ProbeValue( ProbeTable t ) { Kind = ProbeKind.Table; Number = 0; Ref = t; }

	public bool Equals( ProbeValue o ) => o is not null && Kind == o.Kind && Number == o.Number && Equals( Ref, o.Ref );
	public override bool Equals( object obj ) => obj is ProbeValue v && Equals( v );
	public override int GetHashCode() => HashCode.Combine( Kind, Number, Ref );
	public override string ToString() => Kind switch
	{
		ProbeKind.Number => Number.ToString( "R", System.Globalization.CultureInfo.InvariantCulture ),
		ProbeKind.String => (string)Ref,
		ProbeKind.Table => "table",
		_ => "nil",
	};
}

/// <summary>Array part plus hash part, like a Lua table.</summary>
public sealed class ProbeTable
{
	public ProbeValue[] Array = new ProbeValue[4];
	public int Count;
	public readonly Dictionary<ProbeValue, ProbeValue> Hash = new();
	public ProbeTable Meta;

	public void Append( ProbeValue v )
	{
		if ( Count == Array.Length ) System.Array.Resize( ref Array, Count * 2 );
		Array[Count++] = v;
	}
}

public sealed class ProbeClosure
{
	readonly Func<ProbeValue[], ProbeValue> _body;
	public ProbeClosure( Func<ProbeValue[], ProbeValue> body ) => _body = body;
	public ProbeValue Call( ProbeValue[] args ) => _body( args );
}

public sealed class ProbeLuaError : Exception
{
	public ProbeLuaError( string message ) : base( message ) { }
}

public static class ProbeLanguage
{
	public static void Run()
	{
		GmcProbe.Check( "struct + Dictionary<struct,struct>", () =>
		{
			var t = new ProbeTable();
			t.Hash[new ProbeValue( "x" )] = new ProbeValue( 1.5 );
			t.Hash[new ProbeValue( 2 )] = new ProbeValue( "two" );
			return $"{t.Hash[new ProbeValue( "x" )]} {t.Hash[new ProbeValue( 2 )]}";
		} );

		GmcProbe.Check( "Array.Resize + ref", () =>
		{
			var t = new ProbeTable();
			for ( int i = 0; i < 100; i++ ) t.Append( new ProbeValue( i ) );
			return $"count={t.Count} cap={t.Array.Length}";
		} );

		GmcProbe.Check( "abstract class + closure capture", () =>
		{
			int upvalue = 10;
			var f = new ProbeClosure( a => { upvalue++; return new ProbeValue( a[0].Number + upvalue ); } );
			var r = f.Call( new[] { new ProbeValue( 1 ) } );
			return $"{r} upvalue={upvalue}";
		} );

		GmcProbe.Check( "custom exception try/catch/finally", () =>
		{
			var trail = "";
			try { try { throw new ProbeLuaError( "boom" ); } finally { trail += "finally;"; } }
			catch ( ProbeLuaError e ) { trail += "caught " + e.Message; }
			return trail;
		} );

		GmcProbe.Check( "StringBuilder + char ops + invariant parse", () =>
		{
			var sb = new System.Text.StringBuilder();
			foreach ( var c in "Hello" ) sb.Append( char.IsUpper( c ) ? char.ToLowerInvariant( c ) : char.ToUpperInvariant( c ) );
			var d = double.Parse( "1.5e3", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture );
			return $"{sb} {d} {Convert.ToInt64( "1F", 16 )}";
		} );

		GmcProbe.Check( "switch on enum + pattern matching", () =>
		{
			object o = new ProbeValue( "s" );
			return o is ProbeValue { Kind: ProbeKind.String } v ? "matched " + v : "no";
		} );

		GmcProbe.Check( "generics + interfaces", () =>
		{
			var stack = new Stack<ProbeValue>();
			stack.Push( new ProbeValue( 3 ) );
			IEnumerable<int> e = Enumerable.Range( 0, 5 ).Where( x => x % 2 == 0 );
			return $"{stack.Peek()} {string.Join( ",", e )}";
		} );

		GmcProbe.Check( "bit ops on int/long (LuaJIT bit lib)", () =>
		{
			int a = unchecked((int)0xF0F0F0F0);
			return $"{a >> 4} {(uint)a >> 4} {System.Numerics.BitOperations.RotateLeft( 1u, 31 )}";
		} );

		GmcProbe.Check( "Math functions", () => $"{Math.Floor( -1.5 )} {Math.Pow( 2, 10 )} {Math.IEEERemainder( 5, 3 )} {double.IsNaN( 0.0 / 0.0 )}" );

		GmcProbe.Check( "Encoding UTF8 bytes", () => System.Text.Encoding.UTF8.GetBytes( "héllo" ).Length.ToString() );

		GmcProbe.Check( "DateTime / os.time", () => DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString() );

	}
}
