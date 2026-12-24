//
// Lua runtime, part 5: the string library, Lua patterns (a port of Lua 5.1's lstrlib.c matcher)
// and C printf-style number formatting (string.format, and tostring's "%.14g").
// Strings are byte strings: one char per byte, character classes are the C locale's.
//

public static class LuaStringLib
{
	public const int Byte = 1000, Char = 1001, Find = 1002, Format = 1003, Gmatch = 1004, Gsub = 1005, Len = 1006,
		Lower = 1007, Match = 1008, Rep = 1009, Reverse = 1010, Sub = 1011, Upper = 1012, Dump = 1013,
		GmatchIter = 1014;

	public static void Open( LuaEnv env )
	{
		var t = new LuaTable();
		env.G.RawSet( "string", t );
		string[] names = { "byte", "char", "find", "format", "gmatch", "gsub", "len", "lower", "match", "rep", "reverse", "sub", "upper", "dump" };
		for ( int i = 0; i < names.Length; i++ ) t.RawSet( names[i], new LuaBuiltin( env, Byte + i, names[i] ) );
		t.RawSet( "gfind", t.RawGetStr( "gmatch" ) );
		// Strings index into the string table: ("x"):upper(). Shared by every Lua state.
		var meta = new LuaTable();
		meta.RawSet( "__index", t );
		LuaOps.S.StringMeta = meta;
		LuaOps.S.StringLib = t;
	}

	static int PosRelat( int pos, int len ) => pos >= 0 ? pos : len + pos + 1;

	static object[] R( object v ) => new object[] { v };

	public static object[] Dispatch( LuaBuiltin f, object[] a )
	{
		switch ( f.Fn )
		{
			case 1000 /*Byte*/:
			{
				var s = LuaStdlib.CheckString( a, 0, f );
				int i = PosRelat( LuaStdlib.OptInt( a, 1, f, 1 ), s.Length );
				int j = PosRelat( LuaStdlib.OptInt( a, 2, f, i ), s.Length );
				if ( i < 1 ) i = 1;
				if ( j > s.Length ) j = s.Length;
				if ( i > j ) return LuaOps.Empty;
				var r = new object[j - i + 1];
				for ( int k = i; k <= j; k++ ) r[k - i] = LuaOps.Num( s[k - 1] );
				return r;
			}
			case 1001 /*Char*/:
			{
				var sb = new System.Text.StringBuilder( a.Length );
				for ( int i = 0; i < a.Length; i++ )
				{
					int c = LuaStdlib.CheckInt( a, i, f );
					if ( c < 0 || c > 255 ) throw LuaStdlib.BadArg( i + 1, f, "invalid value" );
					sb.Append( (char)c );
				}
				return R( sb.ToString() );
			}
			case 1006 /*Len*/:
				return R( LuaOps.Num( LuaStdlib.CheckString( a, 0, f ).Length ) );
			case 1007 /*Lower*/:
			case 1012 /*Upper*/:
			{
				var s = LuaStdlib.CheckString( a, 0, f );
				var chars = s.ToCharArray();
				for ( int i = 0; i < chars.Length; i++ )
				{
					char c = chars[i];
					if ( f.Fn == 1007 /*Lower*/ && c >= 'A' && c <= 'Z' ) chars[i] = (char)( c + 32 );
					else if ( f.Fn == 1012 /*Upper*/ && c >= 'a' && c <= 'z' ) chars[i] = (char)( c - 32 );
				}
				return R( new string( chars ) );
			}
			case 1009 /*Rep*/:
			{
				var s = LuaStdlib.CheckString( a, 0, f );
				int n = LuaStdlib.CheckInt( a, 1, f );
				var sep = LuaStdlib.OptString( a, 2, f, "" );
				if ( n <= 0 ) return R( "" );
				long total = (long)s.Length * n + (long)sep.Length * ( n - 1 );
				if ( total > 256L * 1024 * 1024 ) throw new LuaError( "resulting string too large" );
				var sb = new System.Text.StringBuilder( (int)total );
				for ( int i = 0; i < n; i++ )
				{
					if ( i > 0 ) sb.Append( sep );
					sb.Append( s );
				}
				return R( sb.ToString() );
			}
			case 1010 /*Reverse*/:
			{
				var chars = LuaStdlib.CheckString( a, 0, f ).ToCharArray();
				Array.Reverse( chars );
				return R( new string( chars ) );
			}
			case 1011 /*Sub*/:
			{
				var s = LuaStdlib.CheckString( a, 0, f );
				int i = PosRelat( LuaStdlib.OptInt( a, 1, f, 1 ), s.Length );
				int j = PosRelat( LuaStdlib.OptInt( a, 2, f, -1 ), s.Length );
				if ( i < 1 ) i = 1;
				if ( j > s.Length ) j = s.Length;
				return R( i > j ? "" : s.Substring( i - 1, j - i + 1 ) );
			}
			case 1003 /*Format*/:
				return R( LuaFormat.Format( f, a ) );
			case 1002 /*Find*/:
				return FindAux( f, a, true );
			case 1008 /*Match*/:
				return FindAux( f, a, false );
			case 1004 /*Gmatch*/:
			{
				var s = LuaStdlib.CheckString( a, 0, f );
				var p = LuaStdlib.CheckString( a, 1, f );
				return R( new LuaGmatchIterator( s, p ) );
			}
			case 1005 /*Gsub*/:
				return Gsubst( f, a );
			case 1013 /*Dump*/:
				throw new LuaError( "unable to dump given function" );
		}
		throw new LuaError( "unknown builtin " + f.Fn );
	}

	const string Specials = "^$*+?.([%-";

	static bool NoSpecials( string p )
	{
		for ( int i = 0; i < p.Length; i++ ) if ( Specials.IndexOf( p[i] ) >= 0 ) return false;
		return true;
	}

	static object[] FindAux( LuaBuiltin f, object[] a, bool find )
	{
		var s = LuaStdlib.CheckString( a, 0, f );
		var p = LuaStdlib.CheckString( a, 1, f );
		int init = PosRelat( LuaStdlib.OptInt( a, 2, f, 1 ), s.Length ) - 1;
		if ( init < 0 ) init = 0;
		else if ( init > s.Length ) init = s.Length;
		if ( find && ( LuaOps.Truthy( LuaOps.At( a, 3 ) ) || NoSpecials( p ) ) )
		{
			int at = s.IndexOf( p, init, (StringComparison)4 /* Ordinal */ );
			if ( at < 0 ) return R( null );
			return new object[] { LuaOps.Num( at + 1 ), LuaOps.Num( at + p.Length ) };
		}
		var ms = new LuaMatchState( s, p );
		bool anchor = p.Length > 0 && p[0] == '^';
		int pStart = anchor ? 1 : 0;
		int s1 = init;
		do
		{
			ms.Level = 0;
			int e = ms.Match( s1, pStart );
			if ( e >= 0 )
			{
				if ( find )
				{
					var caps = ms.Captures( -1, -1, false );
					var r = new object[2 + caps.Length];
					r[0] = LuaOps.Num( s1 + 1 );
					r[1] = LuaOps.Num( e );
					Array.Copy( caps, 0, r, 2, caps.Length );
					return r;
				}
				return ms.Captures( s1, e, true );
			}
		} while ( s1++ < s.Length && !anchor );
		return R( null );
	}

	static object[] Gsubst( LuaBuiltin f, object[] a )
	{
		var src = LuaStdlib.CheckString( a, 0, f );
		var p = LuaStdlib.CheckString( a, 1, f );
		var repl = LuaOps.At( a, 2 );
		if ( !( repl is string || repl is double || repl is LuaTable || repl is LuaFunction ) )
			throw LuaStdlib.BadArg( 3, f, "string/function/table expected" );
		int maxN = LuaStdlib.OptInt( a, 3, f, src.Length + 1 );
		bool anchor = p.Length > 0 && p[0] == '^';
		int pStart = anchor ? 1 : 0;
		var ms = new LuaMatchState( src, p );
		var b = new System.Text.StringBuilder();
		int s = 0, n = 0;
		while ( n < maxN )
		{
			ms.Level = 0;
			int e = ms.Match( s, pStart );
			if ( e >= 0 )
			{
				n++;
				AddValue( ms, b, s, e, repl );
			}
			if ( e >= 0 && e > s ) s = e;
			else if ( s < src.Length ) b.Append( src[s++] );
			else break;
			if ( anchor ) break;
		}
		if ( s < src.Length ) b.Append( src, s, src.Length - s );
		return new object[] { b.ToString(), LuaOps.Num( n ) };
	}

	static void AddValue( LuaMatchState ms, System.Text.StringBuilder b, int s, int e, object repl )
	{
		object value;
		if ( repl is string || repl is double )
		{
			var r = LuaOps.ToStringRaw( repl );
			for ( int i = 0; i < r.Length; i++ )
			{
				char c = r[i];
				if ( c != '%' || i + 1 >= r.Length )
				{
					b.Append( c );
					continue;
				}
				c = r[++i];
				if ( c < '0' || c > '9' ) b.Append( c );
				else if ( c == '0' ) b.Append( ms.Src, s, e - s );
				else b.Append( LuaOps.ToStringRaw( ms.OneCapture( c - '1', s, e ) ) );
			}
			return;
		}
		if ( repl is LuaTable t ) value = LuaOps.Index( t, ms.OneCapture( 0, s, e ) );
		else value = LuaOps.CallN( repl, ms.Captures( s, e, true ) );
		if ( !LuaOps.Truthy( value ) ) b.Append( ms.Src, s, e - s );
		else if ( value is string || value is double ) b.Append( LuaOps.ToStringRaw( value ) );
		else throw new LuaError( "invalid replacement value (a " + LuaOps.TypeName( value ) + ")" );
	}
}

/// <summary>The iterator string.gmatch returns (a class, since closures can't be lambdas).</summary>
public sealed class LuaGmatchIterator : LuaFunction
{
	readonly string _s;
	readonly string _p;
	int _pos;

	public LuaGmatchIterator( string s, string p )
	{
		_s = s;
		_p = p;
	}

	public override string Name => "gmatch_iterator";

	public override object InvokeN( object[] args )
	{
		var ms = new LuaMatchState( _s, _p );
		for ( int src = _pos; src <= _s.Length; src++ )
		{
			ms.Level = 0;
			int e = ms.Match( src, 0 );
			if ( e >= 0 )
			{
				_pos = e == src ? e + 1 : e;
				return LuaOps.Ret( ms.Captures( src, e, true ) );
			}
		}
		_pos = _s.Length + 1;
		LuaOps.S.Multi = null;
		return null;
	}
}

/// <summary>Lua 5.1 pattern matching (lstrlib.c), on indices instead of pointers. -1 = no match.</summary>
public sealed class LuaMatchState
{
	public readonly string Src;
	readonly string _pat;
	public int Level;
	readonly int[] _capInit = new int[32];
	readonly int[] _capLen = new int[32];
	int _depth;

	const int CapUnfinished = -1;
	const int CapPosition = -2;
	const char Esc = '%';
	const int MaxDepth = 200;

	public LuaMatchState( string src, string pat )
	{
		Src = src;
		_pat = pat;
	}

	char PatAt( int p ) => p < _pat.Length ? _pat[p] : '\0';

	public int Match( int s, int p )
	{
		if ( ++_depth > MaxDepth ) throw new LuaError( "pattern too complex" );
		try
		{
			while ( true )
			{
				if ( p >= _pat.Length ) return s;
				char pc = _pat[p];
				if ( pc == '(' )
				{
					if ( PatAt( p + 1 ) == ')' ) return StartCapture( s, p + 2, CapPosition );
					return StartCapture( s, p + 1, CapUnfinished );
				}
				if ( pc == ')' ) return EndCapture( s, p + 1 );
				if ( pc == '$' && p + 1 == _pat.Length ) return s == Src.Length ? s : -1;
				if ( pc == Esc )
				{
					char next = PatAt( p + 1 );
					if ( next == 'b' )
					{
						s = MatchBalance( s, p + 2 );
						if ( s < 0 ) return -1;
						p += 4;
						continue;
					}
					if ( next == 'f' )
					{
						p += 2;
						if ( PatAt( p ) != '[' ) throw new LuaError( "missing '[' after '%f' in pattern" );
						int ep = ClassEnd( p );
						char prev = s == 0 ? '\0' : Src[s - 1];
						char cur = s < Src.Length ? Src[s] : '\0';
						if ( MatchBracketClass( prev, p, ep - 1 ) || !MatchBracketClass( cur, p, ep - 1 ) ) return -1;
						p = ep;
						continue;
					}
					if ( next >= '0' && next <= '9' )
					{
						s = MatchCapture( s, next );
						if ( s < 0 ) return -1;
						p += 2;
						continue;
					}
				}
				// Default: a single character class, maybe followed by a quantifier.
				int epd = ClassEnd( p );
				bool m = s < Src.Length && SingleMatch( Src[s], p, epd );
				char q = PatAt( epd );
				if ( q == '?' && epd < _pat.Length )
				{
					if ( m )
					{
						int res = Match( s + 1, epd + 1 );
						if ( res >= 0 ) return res;
					}
					p = epd + 1;
					continue;
				}
				if ( q == '*' && epd < _pat.Length ) return MaxExpand( s, p, epd );
				if ( q == '+' && epd < _pat.Length ) return m ? MaxExpand( s + 1, p, epd ) : -1;
				if ( q == '-' && epd < _pat.Length ) return MinExpand( s, p, epd );
				if ( !m ) return -1;
				s++;
				p = epd;
			}
		}
		finally
		{
			_depth--;
		}
	}

	int ClassEnd( int p )
	{
		char c = _pat[p++];
		if ( c == Esc )
		{
			if ( p >= _pat.Length ) throw new LuaError( "malformed pattern (ends with '%')" );
			return p + 1;
		}
		if ( c == '[' )
		{
			if ( PatAt( p ) == '^' ) p++;
			do
			{
				if ( p >= _pat.Length ) throw new LuaError( "malformed pattern (missing ']')" );
				c = _pat[p++];
				if ( c == Esc && p < _pat.Length ) p++;
			} while ( PatAt( p ) != ']' );
			return p + 1;
		}
		return p;
	}

	static bool MatchClass( char c, char cl )
	{
		bool res;
		switch ( char.ToLowerInvariant( cl ) )
		{
			case 'a': res = ( c >= 'a' && c <= 'z' ) || ( c >= 'A' && c <= 'Z' ); break;
			case 'c': res = c < 32 || c == 127; break;
			case 'd': res = c >= '0' && c <= '9'; break;
			case 'l': res = c >= 'a' && c <= 'z'; break;
			case 'p': res = ( c >= 33 && c <= 47 ) || ( c >= 58 && c <= 64 ) || ( c >= 91 && c <= 96 ) || ( c >= 123 && c <= 126 ); break;
			case 's': res = c == ' ' || ( c >= 9 && c <= 13 ); break;
			case 'u': res = c >= 'A' && c <= 'Z'; break;
			case 'w': res = ( c >= 'a' && c <= 'z' ) || ( c >= 'A' && c <= 'Z' ) || ( c >= '0' && c <= '9' ); break;
			case 'x': res = ( c >= '0' && c <= '9' ) || ( c >= 'a' && c <= 'f' ) || ( c >= 'A' && c <= 'F' ); break;
			case 'z': res = c == 0; break;
			default: return cl == c;
		}
		return cl >= 'A' && cl <= 'Z' ? !res : res;
	}

	bool MatchBracketClass( char c, int p, int ec )
	{
		bool sig = true;
		if ( PatAt( p + 1 ) == '^' )
		{
			sig = false;
			p++;
		}
		while ( ++p < ec )
		{
			if ( _pat[p] == Esc )
			{
				p++;
				if ( MatchClass( c, _pat[p] ) ) return sig;
			}
			else if ( PatAt( p + 1 ) == '-' && p + 2 < ec )
			{
				p += 2;
				if ( _pat[p - 2] <= c && c <= _pat[p] ) return sig;
			}
			else if ( _pat[p] == c ) return sig;
		}
		return !sig;
	}

	bool SingleMatch( char c, int p, int ep )
	{
		switch ( _pat[p] )
		{
			case '.': return true;
			case Esc: return MatchClass( c, _pat[p + 1] );
			case '[': return MatchBracketClass( c, p, ep - 1 );
			default: return _pat[p] == c;
		}
	}

	int MatchBalance( int s, int p )
	{
		if ( p + 1 >= _pat.Length ) throw new LuaError( "missing arguments to '%b'" );
		if ( s >= Src.Length || Src[s] != _pat[p] ) return -1;
		char b = _pat[p], e = _pat[p + 1];
		int cont = 1;
		while ( ++s < Src.Length )
		{
			if ( Src[s] == e )
			{
				if ( --cont == 0 ) return s + 1;
			}
			else if ( Src[s] == b ) cont++;
		}
		return -1;
	}

	int MaxExpand( int s, int p, int ep )
	{
		int i = 0;
		while ( s + i < Src.Length && SingleMatch( Src[s + i], p, ep ) ) i++;
		while ( i >= 0 )
		{
			int res = Match( s + i, ep + 1 );
			if ( res >= 0 ) return res;
			i--;
		}
		return -1;
	}

	int MinExpand( int s, int p, int ep )
	{
		while ( true )
		{
			int res = Match( s, ep + 1 );
			if ( res >= 0 ) return res;
			if ( s < Src.Length && SingleMatch( Src[s], p, ep ) ) s++;
			else return -1;
		}
	}

	int StartCapture( int s, int p, int what )
	{
		if ( Level >= 32 ) throw new LuaError( "too many captures" );
		_capInit[Level] = s;
		_capLen[Level] = what;
		Level++;
		int res = Match( s, p );
		if ( res < 0 ) Level--;
		return res;
	}

	int EndCapture( int s, int p )
	{
		int l = CaptureToClose();
		_capLen[l] = s - _capInit[l];
		int res = Match( s, p );
		if ( res < 0 ) _capLen[l] = CapUnfinished;
		return res;
	}

	int CaptureToClose()
	{
		int level = Level - 1;
		for ( ; level >= 0; level-- )
			if ( _capLen[level] == CapUnfinished ) return level;
		throw new LuaError( "invalid pattern capture" );
	}

	int MatchCapture( int s, char l )
	{
		int idx = l - '1';
		if ( idx < 0 || idx >= Level || _capLen[idx] == CapUnfinished ) throw new LuaError( "invalid capture index" );
		int len = _capLen[idx];
		if ( Src.Length - s >= len && string.CompareOrdinal( Src, _capInit[idx], Src, s, len ) == 0 ) return s + len;
		return -1;
	}

	public object OneCapture( int i, int s, int e )
	{
		if ( i >= Level )
		{
			if ( i == 0 ) return Src.Substring( s, e - s );
			throw new LuaError( "invalid capture index" );
		}
		int l = _capLen[i];
		if ( l == CapUnfinished ) throw new LuaError( "unfinished capture" );
		if ( l == CapPosition ) return LuaOps.Num( _capInit[i] + 1 );
		return Src.Substring( _capInit[i], l );
	}

	/// <summary>All captures, or the whole match (s..e) when there are none and wholeIfNone.</summary>
	public object[] Captures( int s, int e, bool wholeIfNone )
	{
		int n = Level == 0 && wholeIfNone ? 1 : Level;
		var r = new object[n];
		for ( int i = 0; i < n; i++ ) r[i] = OneCapture( i, s, e );
		return r;
	}
}

/// <summary>C printf-style formatting for string.format and tostring.</summary>
public static class LuaFormat
{
	static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

	/// <summary>C's %e mantissa/exponent: "d.ddde+XX" with the exponent at least two digits.</summary>
	public static string E( double v, int prec, bool upper )
	{
		var s = v.ToString( "E" + prec, Inv );       // e.g. 1.500000E+003
		int ei = s.IndexOf( 'E' );
		var mant = s.Substring( 0, ei );
		var sign = s[ei + 1];
		var digits = s.Substring( ei + 2 ).TrimStart( '0' );
		if ( digits.Length < 2 ) digits = digits.PadLeft( 2, '0' );
		return mant + ( upper ? "E" : "e" ) + sign + digits;
	}

	/// <summary>C's %g with precision prec (alt = the '#' flag: keep trailing zeros).</summary>
	public static string G( double v, int prec, bool upper, bool alt )
	{
		if ( double.IsNaN( v ) ) return upper ? "NAN" : "nan";
		if ( double.IsInfinity( v ) ) return v > 0 ? ( upper ? "INF" : "inf" ) : ( upper ? "-INF" : "-inf" );
		if ( prec == 0 ) prec = 1;
		if ( v == 0 )
		{
			var z = alt ? "0." + new string( '0', prec - 1 ) : "0";
			return double.IsNegative( v ) ? "-" + z : z;
		}
		// The exponent after rounding to prec significant digits decides the style.
		var probe = v.ToString( "E" + ( prec - 1 ), Inv );
		int x = int.Parse( probe.Substring( probe.IndexOf( 'E' ) + 1 ), Inv );
		string r;
		if ( x < -4 || x >= prec )
		{
			r = E( v, prec - 1, upper );
			if ( !alt )
			{
				int ei = r.IndexOfAny( new[] { 'e', 'E' } );
				var mant = r.Substring( 0, ei );
				if ( mant.Contains( '.' ) ) mant = mant.TrimEnd( '0' ).TrimEnd( '.' );
				r = mant + r.Substring( ei );
			}
			return r;
		}
		r = v.ToString( "F" + Math.Max( 0, prec - 1 - x ), Inv );
		if ( !alt && r.Contains( '.' ) ) r = r.TrimEnd( '0' ).TrimEnd( '.' );
		return r;
	}

	static string Pad( string body, int width, bool left, bool zero, string sign )
	{
		int len = body.Length + sign.Length;
		if ( len >= width ) return sign + body;
		if ( left ) return sign + body + new string( ' ', width - len );
		if ( zero ) return sign + new string( '0', width - len ) + body;
		return new string( ' ', width - len ) + sign + body;
	}

	public static string Format( LuaBuiltin f, object[] a )
	{
		var fmt = LuaStdlib.CheckString( a, 0, f );
		var sb = new System.Text.StringBuilder();
		int arg = 0;
		for ( int i = 0; i < fmt.Length; i++ )
		{
			char c = fmt[i];
			if ( c != '%' )
			{
				sb.Append( c );
				continue;
			}
			if ( ++i >= fmt.Length ) throw new LuaError( "invalid option '%' to 'format'" );
			if ( fmt[i] == '%' )
			{
				sb.Append( '%' );
				continue;
			}
			bool left = false, plus = false, space = false, alt = false, zero = false;
			for ( ; i < fmt.Length && "-+ #0".IndexOf( fmt[i] ) >= 0; i++ )
			{
				switch ( fmt[i] )
				{
					case '-': left = true; break;
					case '+': plus = true; break;
					case ' ': space = true; break;
					case '#': alt = true; break;
					case '0': zero = true; break;
				}
			}
			int width = 0;
			for ( int d = 0; i < fmt.Length && fmt[i] >= '0' && fmt[i] <= '9'; i++, d++ )
			{
				if ( d >= 2 ) throw new LuaError( "invalid format (width or precision too long)" );
				width = width * 10 + ( fmt[i] - '0' );
			}
			int prec = -1;
			if ( i < fmt.Length && fmt[i] == '.' )
			{
				i++;
				prec = 0;
				for ( int d = 0; i < fmt.Length && fmt[i] >= '0' && fmt[i] <= '9'; i++, d++ )
				{
					if ( d >= 2 ) throw new LuaError( "invalid format (width or precision too long)" );
					prec = prec * 10 + ( fmt[i] - '0' );
				}
			}
			if ( i >= fmt.Length ) throw new LuaError( "invalid option '%' to 'format'" );
			char conv = fmt[i];
			arg++;
			switch ( conv )
			{
				case 'c':
					sb.Append( Pad( ( (char)( LuaStdlib.CheckInt( a, arg, f ) & 0xff ) ).ToString(), width, left, false, "" ) );
					break;
				case 'd':
				case 'i':
				{
					double v = LuaStdlib.CheckNumber( a, arg, f );
					// Literal limits: long.MaxValue / MinValue are consts of another type (see LuaStdlib).
					long n = v >= 9.2233720368547758E18 ? 9223372036854775807L : v <= -9.2233720368547758E18 ? -9223372036854775807L - 1 : (long)v;
					var digits = n == -9223372036854775807L - 1 ? "9223372036854775808" : Math.Abs( n ).ToString( Inv );
					if ( prec >= 0 ) digits = digits.PadLeft( prec, '0' );
					var sign = n < 0 ? "-" : plus ? "+" : space ? " " : "";
					sb.Append( Pad( digits, width, left, zero && prec < 0, sign ) );
					break;
				}
				case 'o':
				case 'u':
				case 'x':
				case 'X':
				{
					double v = LuaStdlib.CheckNumber( a, arg, f );
					ulong n = unchecked((ulong)(long)v);
					string digits = conv == 'u' ? n.ToString( Inv )
						: conv == 'o' ? Convert.ToString( (long)n, 8 )
						: n.ToString( conv == 'x' ? "x" : "X", Inv );
					if ( prec >= 0 ) digits = digits.PadLeft( prec, '0' );
					var prefix = alt && n != 0 ? ( conv == 'x' ? "0x" : conv == 'X' ? "0X" : conv == 'o' ? "0" : "" ) : "";
					sb.Append( Pad( digits, width, left, zero && prec < 0, prefix ) );
					break;
				}
				case 'e':
				case 'E':
				case 'f':
				case 'F':
				case 'g':
				case 'G':
				{
					double v = LuaStdlib.CheckNumber( a, arg, f );
					int p = prec < 0 ? 6 : prec;
					string body;
					bool neg = v < 0 || ( v == 0 && double.IsNegative( v ) );
					double av = Math.Abs( v );
					if ( double.IsNaN( v ) ) { body = conv < 'a' ? "NAN" : "nan"; neg = false; }
					else if ( double.IsInfinity( v ) ) body = conv < 'a' ? "INF" : "inf";
					else if ( conv == 'e' || conv == 'E' ) body = E( av, p, conv == 'E' );
					else if ( conv == 'f' || conv == 'F' )
					{
						body = av.ToString( "F" + p, Inv );
						if ( alt && p == 0 ) body += ".";
					}
					else body = G( av, p, conv == 'G', alt );
					var sign = neg ? "-" : plus ? "+" : space ? " " : "";
					bool finite = !double.IsNaN( v ) && !double.IsInfinity( v );
					sb.Append( Pad( body, width, left, zero && finite, sign ) );
					break;
				}
				case 'q':
				{
					var s = LuaStdlib.CheckString( a, arg, f );
					sb.Append( '"' );
					for ( int k = 0; k < s.Length; k++ )
					{
						char ch = s[k];
						if ( ch == '"' || ch == '\\' || ch == '\n' ) sb.Append( '\\' ).Append( ch );
						else if ( ch == '\r' ) sb.Append( "\\r" );
						else if ( ch == '\0' ) sb.Append( "\\000" );
						else sb.Append( ch );
					}
					sb.Append( '"' );
					break;
				}
				case 's':
				{
					if ( arg >= a.Length ) throw LuaStdlib.BadArg( arg + 1, f, "no value" );
					var s = LuaOps.ToStr( a[arg] );
					if ( prec >= 0 && s.Length > prec ) s = s.Substring( 0, prec );
					sb.Append( Pad( s, width, left, false, "" ) );
					break;
				}
				default:
					throw new LuaError( "invalid option '%" + conv + "' to 'format'" );
			}
		}
		return sb.ToString();
	}
}

