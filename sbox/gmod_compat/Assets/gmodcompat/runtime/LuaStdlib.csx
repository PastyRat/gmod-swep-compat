//
// Lua runtime, part 4: the standard library written in C in real Lua (base, table, math, os,
// bit, debug, coroutine stubs). The string library is in LuaString.csx. GMod's own additions
// (string.Explode, table.Copy, ...) are Lua code in GMod's includes and get translated like
// any addon, so they don't belong here.
//
// Builtins are one class, LuaBuiltin, dispatching on a function number: one class per builtin
// would mean hundreds of classes, and lambdas are not an option in Breen.
//

public sealed class LuaBuiltin : LuaFunction
{
	public readonly int Fn;
	public readonly LuaEnv Env;
	readonly string _name;

	public LuaBuiltin( LuaEnv env, int fn, string name )
	{
		Env = env;
		Fn = fn;
		_name = name;
	}

	public override string Name => _name;

	// Fast paths for common one/two-argument builtins: no argument or result arrays, no helper
	// hops. Function numbers are literals on purpose (Breen won't compile a method that reads
	// another script type's const); they match LuaStdlib's constants.

	public override object Invoke1( object a )
	{
		if ( a is double d && Fn >= 200 && Fn < 300 )
		{
			double r = 0;
			bool fast = true;
			switch ( Fn )
			{
				case 200: r = Math.Abs( d ); break;
				case 201: r = Math.Ceiling( d ); break;
				case 202: r = Math.Floor( d ); break;
				case 203: r = Math.Sqrt( d ); break;
				case 204: r = Math.Sin( d ); break;
				case 205: r = Math.Cos( d ); break;
				case 206: r = Math.Tan( d ); break;
				case 207: r = Math.Asin( d ); break;
				case 208: r = Math.Acos( d ); break;
				case 209: r = Math.Atan( d ); break;
				case 211: r = Math.Exp( d ); break;
				case 212: r = Math.Log( d ); break;
				case 213: r = Math.Log10( d ); break;
				// Literal pi: reading Math.PI (another type's const) stops Breen compiling this method.
				case 223: r = d * ( 180.0 / 3.141592653589793 ); break;
				case 224: r = d * ( 3.141592653589793 / 180.0 ); break;
				default: fast = false; break;
			}
			if ( fast )
			{
				LuaOps.S.Multi = null;
				return r;
			}
		}
		else if ( Fn == 18 && a is not null )          // type
		{
			LuaOps.S.Multi = null;
			return LuaOps.TypeName( a );
		}
		else if ( Fn == 17 && ( a is string || a is double ) )   // tostring
		{
			LuaOps.S.Multi = null;
			return a is string ? a : LuaOps.NumberToString( (double)a );
		}
		else if ( Fn == 16 && a is double )                      // tonumber
		{
			LuaOps.S.Multi = null;
			return a;
		}
		return InvokeN( new object[] { a } );
	}

	public override object Invoke2( object a, object b )
	{
		if ( a is double x && b is double y && Fn >= 200 && Fn < 300 )
		{
			double r = 0;
			bool fast = true;
			switch ( Fn )
			{
				case 210: r = Math.Atan2( x, y ); break;
				case 214: r = Math.Pow( x, y ); break;
				case 215: r = x % y; break;
				case 219: r = x < y ? x : y; break;
				case 220: r = x > y ? x : y; break;
				default: fast = false; break;
			}
			if ( fast )
			{
				LuaOps.S.Multi = null;
				return r;
			}
		}
		else if ( Fn == 11 && a is LuaTable t )                 // rawget
		{
			LuaOps.S.Multi = null;
			return t.RawGet( b );
		}
		return InvokeN( new object[] { a, b } );
	}

	public override object InvokeN( object[] args )
	{
		// 1000 = LuaStdlib.StringBase as a literal: Breen won't compile a method that reads another
		// script type's const.
		var r = Fn >= 1000 ? LuaStringLib.Dispatch( this, args ) : LuaStdlib.Dispatch( this, args );
		return LuaOps.Ret( r );
	}
}

public static class LuaStdlib
{
	// Function numbers. Base library.
	public const int Assert = 1, Error = 2, Ipairs = 3, IpairsIterFn = 4, Pairs = 5, NextFn = 6, Pcall = 7,
		Xpcall = 8, Print = 9, RawEqual = 10, RawGet = 11, RawSet = 12, Select = 13, SetMetatable = 14,
		GetMetatable = 15, ToNumber = 16, ToString = 17, Type = 18, Unpack = 19, GetFenv = 20, SetFenv = 21,
		CollectGarbage = 22, NoLoad = 23, RawLen = 24;
	// table
	public const int TConcat = 100, TInsert = 101, TRemove = 102, TSort = 103, TMaxn = 104, TGetn = 105;
	// math
	public const int MAbs = 200, MCeil = 201, MFloor = 202, MSqrt = 203, MSin = 204, MCos = 205, MTan = 206,
		MAsin = 207, MAcos = 208, MAtan = 209, MAtan2 = 210, MExp = 211, MLog = 212, MLog10 = 213, MPow = 214,
		MFmod = 215, MModf = 216, MFrexp = 217, MLdexp = 218, MMin = 219, MMax = 220, MRandom = 221,
		MRandomseed = 222, MDeg = 223, MRad = 224, MSinh = 225, MCosh = 226, MTanh = 227;
	// os
	public const int OTime = 300, OClock = 301, ODate = 302, ODifftime = 303, OGetenv = 304;
	// bit
	public const int BTobit = 400, BTohex = 401, BNot = 402, BAnd = 403, BOr = 404, BXor = 405, BLshift = 406,
		BRshift = 407, BArshift = 408, BRol = 409, BRor = 410, BSwap = 411;
	// debug
	public const int DTraceback = 500, DGetinfo = 501, DNil = 502, DGetmetatable = 503, DSetmetatable = 504;
	// coroutine
	public const int CoUnsupported = 600, CoRunning = 601;
	// module system
	public const int BModule = 700, PSeeall = 701;
	// The string library starts here (LuaStringLib).
	public const int StringBase = 1000;

	// -- setup --------------------------------------------------------------------------------

	static void Reg( LuaEnv env, LuaTable t, string name, int fn ) => t.RawSet( name, new LuaBuiltin( env, fn, name ) );

	static LuaTable Lib( LuaEnv env, string name )
	{
		var t = new LuaTable();
		env.G.RawSet( name, t );
		return t;
	}

	public static void Open( LuaEnv env )
	{
		var g = env.G;
		g.RawSet( "_G", g );
		g.RawSet( "_VERSION", "Lua 5.1" );
		Reg( env, g, "assert", Assert );
		Reg( env, g, "error", Error );
		Reg( env, g, "ipairs", Ipairs );
		Reg( env, g, "pairs", Pairs );
		Reg( env, g, "next", NextFn );
		Reg( env, g, "pcall", Pcall );
		Reg( env, g, "xpcall", Xpcall );
		Reg( env, g, "print", Print );
		Reg( env, g, "rawequal", RawEqual );
		Reg( env, g, "rawget", RawGet );
		Reg( env, g, "rawset", RawSet );
		Reg( env, g, "rawlen", RawLen );
		Reg( env, g, "select", Select );
		Reg( env, g, "setmetatable", SetMetatable );
		Reg( env, g, "getmetatable", GetMetatable );
		Reg( env, g, "tonumber", ToNumber );
		Reg( env, g, "tostring", ToString );
		Reg( env, g, "type", Type );
		Reg( env, g, "unpack", Unpack );
		Reg( env, g, "getfenv", GetFenv );
		Reg( env, g, "setfenv", SetFenv );
		Reg( env, g, "collectgarbage", CollectGarbage );
		foreach ( var n in new[] { "loadstring", "load", "dofile", "loadfile", "require" } ) Reg( env, g, n, NoLoad );

		var table = Lib( env, "table" );
		Reg( env, table, "concat", TConcat );
		Reg( env, table, "insert", TInsert );
		Reg( env, table, "remove", TRemove );
		Reg( env, table, "sort", TSort );
		Reg( env, table, "maxn", TMaxn );
		Reg( env, table, "getn", TGetn );
		Reg( env, table, "unpack", Unpack );

		var math = Lib( env, "math" );
		string[] mathNames = { "abs", "ceil", "floor", "sqrt", "sin", "cos", "tan", "asin", "acos", "atan", "atan2",
			"exp", "log", "log10", "pow", "fmod", "modf", "frexp", "ldexp", "min", "max", "random", "randomseed",
			"deg", "rad", "sinh", "cosh", "tanh" };
		for ( int i = 0; i < mathNames.Length; i++ ) Reg( env, math, mathNames[i], MAbs + i );
		math.RawSet( "pi", 3.141592653589793 );
		math.RawSet( "huge", 1.0 / 0.0 );
		math.RawSet( "mod", math.RawGetStr( "fmod" ) );

		var os = Lib( env, "os" );
		Reg( env, os, "time", OTime );
		Reg( env, os, "clock", OClock );
		Reg( env, os, "date", ODate );
		Reg( env, os, "difftime", ODifftime );
		Reg( env, os, "getenv", OGetenv );

		var bit = Lib( env, "bit" );
		string[] bitNames = { "tobit", "tohex", "bnot", "band", "bor", "bxor", "lshift", "rshift", "arshift", "rol", "ror", "bswap" };
		for ( int i = 0; i < bitNames.Length; i++ ) Reg( env, bit, bitNames[i], BTobit + i );

		var debug = Lib( env, "debug" );
		Reg( env, debug, "traceback", DTraceback );
		Reg( env, debug, "getinfo", DGetinfo );
		Reg( env, debug, "getmetatable", DGetmetatable );
		Reg( env, debug, "setmetatable", DSetmetatable );
		foreach ( var n in new[] { "getlocal", "getupvalue", "sethook", "gethook", "getregistry", "setlocal", "setupvalue", "upvalueid" } )
			Reg( env, debug, n, DNil );

		var co = Lib( env, "coroutine" );
		foreach ( var n in new[] { "create", "resume", "yield", "status", "wrap", "isyieldable" } ) Reg( env, co, n, CoUnsupported );
		Reg( env, co, "running", CoRunning );

		// module( name [, option...] ): finds or makes the table, then each option (package.seeall) is
		// called with it. The translator follows the call with LuaOps.ModuleEnv, which moves the chunk's
		// globals into the table.
		Reg( env, g, "module", BModule );
		var package = Lib( env, "package" );
		package.RawSet( "loaded", new LuaTable() );
		Reg( env, package, "seeall", PSeeall );

		LuaStringLib.Open( env );
		g.RawSet( "SERVER", LuaOps.Bool( env.Realm == "server" ) );
		g.RawSet( "CLIENT", LuaOps.Bool( env.Realm != "server" ) );
	}

	// -- argument helpers ---------------------------------------------------------------------

	public static LuaError BadArg( int n, LuaBuiltin f, string msg ) =>
		new LuaError( "bad argument #" + n + " to '" + f.Name + "' (" + msg + ")" );

	static string Got( object v ) => v is null ? "no value" : LuaOps.TypeName( v );

	public static LuaTable CheckTable( object[] a, int i, LuaBuiltin f )
	{
		if ( LuaOps.At( a, i ) is LuaTable t ) return t;
		throw BadArg( i + 1, f, "table expected, got " + Got( LuaOps.At( a, i ) ) );
	}

	public static double CheckNumber( object[] a, int i, LuaBuiltin f )
	{
		var v = LuaOps.At( a, i );
		if ( v is double d ) return d;
		if ( LuaOps.ToNumberObj( v ) is double p ) return p;
		throw BadArg( i + 1, f, "number expected, got " + Got( v ) );
	}

	public static double OptNumber( object[] a, int i, LuaBuiltin f, double def ) =>
		LuaOps.At( a, i ) is null ? def : CheckNumber( a, i, f );

	public static int CheckInt( object[] a, int i, LuaBuiltin f ) => (int)Math.Truncate( CheckNumber( a, i, f ) );

	public static int OptInt( object[] a, int i, LuaBuiltin f, int def ) =>
		LuaOps.At( a, i ) is null ? def : CheckInt( a, i, f );

	public static string CheckString( object[] a, int i, LuaBuiltin f )
	{
		var v = LuaOps.At( a, i );
		if ( v is string s ) return s;
		if ( v is double d ) return LuaOps.NumberToString( d );
		throw BadArg( i + 1, f, "string expected, got " + Got( v ) );
	}

	public static string OptString( object[] a, int i, LuaBuiltin f, string def ) =>
		LuaOps.At( a, i ) is null ? def : CheckString( a, i, f );

	public static void CheckAny( object[] a, int i, LuaBuiltin f )
	{
		if ( i >= a.Length ) throw BadArg( i + 1, f, "value expected" );
	}

	static object[] R( object v ) => new object[] { v };
	static object[] R( object a, object b ) => new object[] { a, b };
	static object[] N( double d ) => new object[] { LuaOps.Num( d ) };

	// -- dispatch -----------------------------------------------------------------------------

	public static object[] Dispatch( LuaBuiltin f, object[] a )
	{
		int fn = f.Fn;
		if ( fn < 100 ) return Base( f, fn, a );
		if ( fn < 200 ) return Table( f, fn, a );
		if ( fn < 300 ) return MathLib( f, fn, a );
		if ( fn < 400 ) return Os( f, fn, a );
		if ( fn < 500 ) return Bit( f, fn, a );
		if ( fn < 600 ) return Debug( f, fn, a );
		if ( fn == 601 /*CoRunning*/ ) return R( null );
		if ( fn >= 700 ) return Debug( f, fn, a );      // module system (lives in Debug's switch)
		throw new LuaError( "coroutines are not supported yet ('coroutine." + f.Name + "')" );
	}

	// -- base ---------------------------------------------------------------------------------

	static object[] Base( LuaBuiltin f, int fn, object[] a )
	{
		switch ( fn )
		{
			case 1 /*Assert*/:
			{
				CheckAny( a, 0, f );
				if ( LuaOps.Truthy( a[0] ) ) return a;
				// LuaJIT: a given message is raised as-is; the default one gets a position.
				if ( a.Length > 1 && a[1] is not null ) throw new LuaError( a[1], 0 );
				throw new LuaError( "assertion failed!" );
			}
			case 2 /*Error*/:
			{
				var value = LuaOps.At( a, 0 );
				int level = OptInt( a, 1, f, 1 );
				throw new LuaError( value, value is string ? level : 0 );
			}
			case 3 /*Ipairs*/:
			{
				CheckAny( a, 0, f );
				f.Env.IpairsIter ??= new LuaBuiltin( f.Env, IpairsIterFn, "ipairs_iterator" );
				return new object[] { f.Env.IpairsIter, a[0], LuaOps.Zero };
			}
			case 4 /*IpairsIterFn*/:
			{
				int i = CheckInt( a, 1, f ) + 1;
				var t = LuaOps.At( a, 0 );
				var v = t is LuaTable tt ? tt.RawGetInt( i ) : LuaOps.Index( t, LuaOps.Num( i ) );
				return v is null ? R( null ) : R( LuaOps.Num( i ), v );
			}
			case 5 /*Pairs*/:
			{
				var t = CheckTable( a, 0, f );
				return new object[] { f.Env.G.RawGetStr( "next" ) is LuaBuiltin nb && nb.Fn == 6 /*NextFn*/ ? nb : new LuaBuiltin( f.Env, NextFn, "next" ), t, null };
			}
			case 6 /*NextFn*/:
			{
				var t = CheckTable( a, 0, f );
				int pos = t.NextAfter( LuaOps.At( a, 1 ) );
				return pos < 0 ? R( null ) : R( t.KeyAt( pos ), t.ValueAt( pos ) );
			}
			case 7 /*Pcall*/:
			{
				CheckAny( a, 0, f );
				try
				{
					var r = LuaOps.Call( a[0], LuaOps.Rest( a, 1 ) );
					var res = new object[r.Length + 1];
					res[0] = LuaOps.True;
					Array.Copy( r, 0, res, 1, r.Length );
					return res;
				}
				catch ( LuaError e ) { return R( LuaOps.False, e.Value ); }
				catch ( Exception e ) { return R( LuaOps.False, e.Message ); }
			}
			case 8 /*Xpcall*/:
			{
				CheckAny( a, 1, f );
				try
				{
					var r = LuaOps.Call( a[0], LuaOps.Rest( a, 2 ) );
					var res = new object[r.Length + 1];
					res[0] = LuaOps.True;
					Array.Copy( r, 0, res, 1, r.Length );
					return res;
				}
				catch ( Exception e )
				{
					var le = e as LuaError ?? new LuaError( e.Message, 0 );
					// debug.traceback as the handler: give it the frames the error collected.
					if ( a[1] is LuaBuiltin hb && hb.Fn == 500 /*DTraceback*/ && le.Value is string )
						return R( LuaOps.False, le.Traceback() );
					return R( LuaOps.False, LuaOps.Call1( a[1], le.Value ) );
				}
			}
			case 9 /*Print*/:
			{
				var sb = new System.Text.StringBuilder();
				for ( int i = 0; i < a.Length; i++ )
				{
					if ( i > 0 ) sb.Append( '\t' );
					sb.Append( LuaOps.ToStr( a[i] ) );
				}
				f.Env.Print( sb.ToString() );
				return LuaOps.Empty;
			}
			case 10 /*RawEqual*/:
				return R( LuaOps.Bool( LuaOps.RawEquals( LuaOps.At( a, 0 ), LuaOps.At( a, 1 ) ) ) );
			case 11 /*RawGet*/:
				return R( CheckTable( a, 0, f ).RawGet( LuaOps.At( a, 1 ) ) );
			case 12 /*RawSet*/:
				CheckTable( a, 0, f ).RawSet( LuaOps.At( a, 1 ), LuaOps.At( a, 2 ) );
				return R( a[0] );
			case 24 /*RawLen*/:
			{
				var v = LuaOps.At( a, 0 );
				if ( v is LuaTable t ) return N( t.Length() );
				if ( v is string s ) return N( s.Length );
				throw BadArg( 1, f, "table or string expected" );
			}
			case 13 /*Select*/:
			{
				var n = LuaOps.At( a, 0 );
				if ( n is string s && s == "#" ) return N( a.Length - 1 );
				int i = CheckInt( a, 0, f );
				if ( i < 0 ) i = a.Length + i;
				else if ( i == 0 ) throw BadArg( 1, f, "index out of range" );
				if ( i < 1 ) throw BadArg( 1, f, "index out of range" );
				return LuaOps.Rest( a, i );
			}
			case 14 /*SetMetatable*/:
			{
				var t = CheckTable( a, 0, f );
				var mt = LuaOps.At( a, 1 );
				if ( mt is not null && mt is not LuaTable ) throw BadArg( 2, f, "nil or table expected" );
				if ( t.Meta?.RawGetStr( "__metatable" ) is not null ) throw new LuaError( "cannot change a protected metatable" );
				t.Meta = (LuaTable)mt;
				return R( t );
			}
			case 15 /*GetMetatable*/:
			{
				var mt = LuaOps.GetMeta( LuaOps.At( a, 0 ) );
				if ( mt is null ) return R( null );
				return R( mt.RawGetStr( "__metatable" ) ?? mt );
			}
			case 16 /*ToNumber*/:
			{
				var v = LuaOps.At( a, 0 );
				var b = LuaOps.At( a, 1 );
				if ( b is null ) return R( LuaOps.ToNumberObj( v ) );
				int bas = CheckInt( a, 1, f );
				if ( bas < 2 || bas > 36 ) throw BadArg( 2, f, "base out of range" );
				return R( ParseInBase( LuaOps.ToStringRaw( v ).Trim(), bas ) );
			}
			case 17 /*ToString*/:
				CheckAny( a, 0, f );
				return R( LuaOps.ToStr( a[0] ) );
			case 18 /*Type*/:
				CheckAny( a, 0, f );
				return R( LuaOps.TypeName( a[0] ) );
			case 19 /*Unpack*/:
			{
				var t = CheckTable( a, 0, f );
				int i = OptInt( a, 1, f, 1 );
				int j = LuaOps.At( a, 2 ) is null ? t.Length() : CheckInt( a, 2, f );
				if ( i > j ) return LuaOps.Empty;
				if ( j - i >= 8000 ) throw new LuaError( "too many results to unpack" );
				var r = new object[j - i + 1];
				for ( int k = i; k <= j; k++ ) r[k - i] = t.RawGetInt( k );
				return r;
			}
			case 20 /*GetFenv*/:
				return R( f.Env.G );
			case 21 /*SetFenv*/:
				// Function environments aren't supported: the function keeps using _G.
				return R( LuaOps.At( a, 0 ) );
			case 22 /*CollectGarbage*/:
				return R( LuaOps.Zero );
			case 23 /*NoLoad*/:
				if ( f.Name == "require" ) throw new LuaError( "require is not supported ('" + LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) + "')" );
				return R( null, "loading Lua code at runtime is not supported (" + f.Name + ")" );
		}
		throw new LuaError( "unknown builtin " + fn );
	}

	static object ParseInBase( string s, int bas )
	{
		bool neg = false;
		int i = 0;
		if ( s.Length > 0 && ( s[0] == '-' || s[0] == '+' ) )
		{
			neg = s[0] == '-';
			i = 1;
		}
		if ( i >= s.Length ) return null;
		double v = 0;
		for ( ; i < s.Length; i++ )
		{
			char c = char.ToLowerInvariant( s[i] );
			int d = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'z' ? c - 'a' + 10 : 99;
			if ( d >= bas ) return null;
			v = v * bas + d;
		}
		return neg ? -v : v;
	}

	// -- table --------------------------------------------------------------------------------

	static object[] Table( LuaBuiltin f, int fn, object[] a )
	{
		switch ( fn )
		{
			case 100 /*TConcat*/:
			{
				var t = CheckTable( a, 0, f );
				var sep = OptString( a, 1, f, "" );
				int i = OptInt( a, 2, f, 1 );
				int j = LuaOps.At( a, 3 ) is null ? t.Length() : CheckInt( a, 3, f );
				var sb = new System.Text.StringBuilder();
				for ( int k = i; k <= j; k++ )
				{
					var v = t.RawGetInt( k );
					if ( v is string s ) sb.Append( s );
					else if ( v is double d ) sb.Append( LuaOps.NumberToString( d ) );
					else throw new LuaError( "invalid value (at index " + k + ") in table for 'concat'" );
					if ( k < j ) sb.Append( sep );
				}
				return R( sb.ToString() );
			}
			case 101 /*TInsert*/:
			{
				var t = CheckTable( a, 0, f );
				int n = t.Length();
				if ( a.Length == 2 )
				{
					t.SetInt( n + 1, a[1] );
					return LuaOps.Empty;
				}
				if ( a.Length != 3 ) throw new LuaError( "wrong number of arguments to 'insert'" );
				int pos = CheckInt( a, 1, f );
				for ( int k = n; k >= pos; k-- ) t.SetInt( k + 1, t.RawGetInt( k ) );
				t.RawSet( LuaOps.Num( pos ), a[2] );
				return LuaOps.Empty;
			}
			case 102 /*TRemove*/:
			{
				var t = CheckTable( a, 0, f );
				int n = t.Length();
				int pos = OptInt( a, 1, f, n );
				if ( n == 0 && LuaOps.At( a, 1 ) is null ) return R( null );
				var removed = t.RawGetInt( pos );
				for ( int k = pos; k < n; k++ ) t.SetInt( k, t.RawGetInt( k + 1 ) );
				if ( pos <= n ) t.SetInt( n, null );
				return R( removed );
			}
			case 103 /*TSort*/:
			{
				var t = CheckTable( a, 0, f );
				var comp = LuaOps.At( a, 1 );
				int n = t.Length();
				var items = new object[n];
				for ( int k = 0; k < n; k++ ) items[k] = t.RawGetInt( k + 1 );
				var tmp = new object[n];
				MergeSort( items, tmp, 0, n, comp );
				for ( int k = 0; k < n; k++ ) t.SetInt( k + 1, items[k] );
				return LuaOps.Empty;
			}
			case 104 /*TMaxn*/:
			{
				var t = CheckTable( a, 0, f );
				double max = 0;
				for ( int pos = t.NextPosition( -1 ); pos >= 0; pos = t.NextPosition( pos ) )
					if ( t.KeyAt( pos ) is double d && d > max ) max = d;
				return N( max );
			}
			case 105 /*TGetn*/:
				return N( CheckTable( a, 0, f ).Length() );
		}
		throw new LuaError( "unknown builtin " + fn );
	}

	static bool SortLess( object x, object y, object comp )
	{
		if ( comp is null ) return LuaOps.Lt( x, y );
		return LuaOps.Truthy( LuaOps.Call2( comp, x, y ) );
	}

	static void MergeSort( object[] items, object[] tmp, int lo, int hi, object comp )
	{
		if ( hi - lo < 2 ) return;
		if ( hi - lo <= 12 )
		{
			// Insertion sort for short runs.
			for ( int i = lo + 1; i < hi; i++ )
			{
				var x = items[i];
				int j = i - 1;
				while ( j >= lo && SortLess( x, items[j], comp ) )
				{
					items[j + 1] = items[j];
					j--;
				}
				items[j + 1] = x;
			}
			return;
		}
		int mid = ( lo + hi ) / 2;
		MergeSort( items, tmp, lo, mid, comp );
		MergeSort( items, tmp, mid, hi, comp );
		int a = lo, b = mid, k = lo;
		while ( a < mid && b < hi ) tmp[k++] = SortLess( items[b], items[a], comp ) ? items[b++] : items[a++];
		while ( a < mid ) tmp[k++] = items[a++];
		while ( b < hi ) tmp[k++] = items[b++];
		Array.Copy( tmp, lo, items, lo, hi - lo );
	}

	// -- math ---------------------------------------------------------------------------------

	static object[] MathLib( LuaBuiltin f, int fn, object[] a )
	{
		switch ( fn )
		{
			case 200 /*MAbs*/: return N( Math.Abs( CheckNumber( a, 0, f ) ) );
			case 201 /*MCeil*/: return N( Math.Ceiling( CheckNumber( a, 0, f ) ) );
			case 202 /*MFloor*/: return N( Math.Floor( CheckNumber( a, 0, f ) ) );
			case 203 /*MSqrt*/: return N( Math.Sqrt( CheckNumber( a, 0, f ) ) );
			case 204 /*MSin*/: return N( Math.Sin( CheckNumber( a, 0, f ) ) );
			case 205 /*MCos*/: return N( Math.Cos( CheckNumber( a, 0, f ) ) );
			case 206 /*MTan*/: return N( Math.Tan( CheckNumber( a, 0, f ) ) );
			case 207 /*MAsin*/: return N( Math.Asin( CheckNumber( a, 0, f ) ) );
			case 208 /*MAcos*/: return N( Math.Acos( CheckNumber( a, 0, f ) ) );
			case 209 /*MAtan*/: return N( Math.Atan( CheckNumber( a, 0, f ) ) );
			case 210 /*MAtan2*/: return N( Math.Atan2( CheckNumber( a, 0, f ), CheckNumber( a, 1, f ) ) );
			case 211 /*MExp*/: return N( Math.Exp( CheckNumber( a, 0, f ) ) );
			case 212 /*MLog*/:
			{
				double x = CheckNumber( a, 0, f );
				if ( LuaOps.At( a, 1 ) is null ) return N( Math.Log( x ) );
				double b = CheckNumber( a, 1, f );
				return N( b == 10 ? Math.Log10( x ) : b == 2 ? Math.Log2( x ) : Math.Log( x ) / Math.Log( b ) );
			}
			case 213 /*MLog10*/: return N( Math.Log10( CheckNumber( a, 0, f ) ) );
			case 214 /*MPow*/: return N( Math.Pow( CheckNumber( a, 0, f ), CheckNumber( a, 1, f ) ) );
			case 215 /*MFmod*/: return N( CheckNumber( a, 0, f ) % CheckNumber( a, 1, f ) );
			case 216 /*MModf*/:
			{
				double x = CheckNumber( a, 0, f );
				double ip = double.IsInfinity( x ) ? x : Math.Truncate( x );
				double fp = double.IsInfinity( x ) ? 0 : x - ip;
				return R( LuaOps.Num( ip ), LuaOps.Num( fp ) );
			}
			case 217 /*MFrexp*/:
			{
				double x = CheckNumber( a, 0, f );
				if ( x == 0 || double.IsNaN( x ) || double.IsInfinity( x ) ) return R( LuaOps.Num( x ), LuaOps.Zero );
				int e = (int)Math.Floor( Math.Log2( Math.Abs( x ) ) ) + 1;
				double m = x / Math.Pow( 2, e );
				// Correct rounding at the edges so 0.5 <= |m| < 1.
				if ( Math.Abs( m ) >= 1 ) { m /= 2; e++; }
				else if ( Math.Abs( m ) < 0.5 ) { m *= 2; e--; }
				return R( LuaOps.Num( m ), LuaOps.Num( e ) );
			}
			case 218 /*MLdexp*/: return N( CheckNumber( a, 0, f ) * Math.Pow( 2, CheckInt( a, 1, f ) ) );
			case 219 /*MMin*/:
			case 220 /*MMax*/:
			{
				double best = CheckNumber( a, 0, f );
				for ( int i = 1; i < a.Length; i++ )
				{
					double v = CheckNumber( a, i, f );
					if ( fn == 219 /*MMin*/ ? v < best : v > best ) best = v;
				}
				return N( best );
			}
			case 221 /*MRandom*/:
			{
				var rnd = LuaOps.S.Random;
				if ( a.Length == 0 ) return N( rnd.NextDouble() );
				double lo = 1, hi;
				if ( a.Length == 1 ) hi = Math.Floor( CheckNumber( a, 0, f ) );
				else
				{
					lo = Math.Floor( CheckNumber( a, 0, f ) );
					hi = Math.Floor( CheckNumber( a, 1, f ) );
				}
				if ( lo > hi ) throw BadArg( a.Length == 1 ? 1 : 2, f, "interval is empty" );
				return N( Math.Floor( lo + rnd.NextDouble() * ( hi - lo + 1 ) ) );
			}
			case 222 /*MRandomseed*/:
				LuaOps.S.Random = new Random( (int)( (long)CheckNumber( a, 0, f ) & 0x7fffffff ) );
				return LuaOps.Empty;
			case 223 /*MDeg*/: return N( CheckNumber( a, 0, f ) * ( 180.0 / 3.141592653589793 ) );
			case 224 /*MRad*/: return N( CheckNumber( a, 0, f ) * ( 3.141592653589793 / 180.0 ) );
			case 225 /*MSinh*/: return N( Math.Sinh( CheckNumber( a, 0, f ) ) );
			case 226 /*MCosh*/: return N( Math.Cosh( CheckNumber( a, 0, f ) ) );
			case 227 /*MTanh*/: return N( Math.Tanh( CheckNumber( a, 0, f ) ) );
		}
		throw new LuaError( "unknown builtin " + fn );
	}

	// -- os -----------------------------------------------------------------------------------

	static object[] Os( LuaBuiltin f, int fn, object[] a )
	{
		switch ( fn )
		{
			case 300 /*OTime*/:
			{
				if ( LuaOps.At( a, 0 ) is LuaTable t ) return N( TimeFromTable( t ) );
				return N( DateTimeOffset.UtcNow.ToUnixTimeSeconds() );
			}
			case 301 /*OClock*/: return N( LuaOps.S.Clock.Elapsed.TotalSeconds );
			case 303 /*ODifftime*/: return N( CheckNumber( a, 0, f ) - OptNumber( a, 1, f, 0 ) );
			case 304 /*OGetenv*/: return R( null );
			case 302 /*ODate*/:
				return R( Date( f, a ) );
		}
		throw new LuaError( "unknown builtin " + fn );
	}

	/// <summary>
	/// os.date. Kept in its own method: Breen fails a whole method if any member it uses is
	/// unavailable, and DateTimeOffset.LocalDateTime is (local time comes from DateTime.Now instead).
	/// </summary>
	static object Date( LuaBuiltin f, object[] a )
	{
		var format = OptString( a, 0, f, "%c" );
		double when = LuaOps.At( a, 1 ) is null ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() : CheckNumber( a, 1, f );
		bool utc = format.StartsWith( "!" );
		if ( utc ) format = format.Substring( 1 );
		var dt = DateTimeOffset.FromUnixTimeSeconds( (long)when ).UtcDateTime;
		if ( !utc ) dt = dt + ( DateTime.Now - DateTime.UtcNow );
		if ( format.StartsWith( "*t" ) )
		{
			var t = new LuaTable();
			t.RawSet( "year", LuaOps.Num( dt.Year ) );
			t.RawSet( "month", LuaOps.Num( dt.Month ) );
			t.RawSet( "day", LuaOps.Num( dt.Day ) );
			t.RawSet( "hour", LuaOps.Num( dt.Hour ) );
			t.RawSet( "min", LuaOps.Num( dt.Minute ) );
			t.RawSet( "sec", LuaOps.Num( dt.Second ) );
			t.RawSet( "wday", LuaOps.Num( (int)dt.DayOfWeek + 1 ) );
			t.RawSet( "yday", LuaOps.Num( dt.DayOfYear ) );
			t.RawSet( "isdst", LuaOps.False );
			return t;
		}
		return StrFTime( format, dt );
	}

	/// <summary>os.time{...}: the table is local time.</summary>
	static double TimeFromTable( LuaTable t )
	{
		var local = new DateTime( DateField( t, "year", -1 ), 1, 1 )
			.AddMonths( DateField( t, "month", -1 ) - 1 ).AddDays( DateField( t, "day", -1 ) - 1 )
			.AddHours( DateField( t, "hour", 12 ) ).AddMinutes( DateField( t, "min", 0 ) ).AddSeconds( DateField( t, "sec", 0 ) );
		var utc = local - ( DateTime.Now - DateTime.UtcNow );
		return ( utc - new DateTime( 1970, 1, 1 ) ).TotalSeconds;
	}

	static int DateField( LuaTable t, string k, int def )
	{
		var v = t.RawGetStr( k );
		if ( v is null )
		{
			if ( def < 0 ) throw new LuaError( "field '" + k + "' missing in date table" );
			return def;
		}
		return (int)LuaOps.ForNumber( v, "date" );
	}

	static string StrFTime( string format, DateTime dt )
	{
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		var sb = new System.Text.StringBuilder();
		for ( int i = 0; i < format.Length; i++ )
		{
			char c = format[i];
			if ( c != '%' || i + 1 >= format.Length )
			{
				sb.Append( c );
				continue;
			}
			char k = format[++i];
			switch ( k )
			{
				case 'a': sb.Append( dt.ToString( "ddd", inv ) ); break;
				case 'A': sb.Append( dt.ToString( "dddd", inv ) ); break;
				case 'b': sb.Append( dt.ToString( "MMM", inv ) ); break;
				case 'B': sb.Append( dt.ToString( "MMMM", inv ) ); break;
				case 'c': sb.Append( dt.ToString( "ddd MMM d HH:mm:ss yyyy", inv ) ); break;
				case 'd': sb.Append( dt.ToString( "dd", inv ) ); break;
				case 'H': sb.Append( dt.ToString( "HH", inv ) ); break;
				case 'I': sb.Append( dt.ToString( "hh", inv ) ); break;
				case 'j': sb.Append( dt.DayOfYear.ToString( "000", inv ) ); break;
				case 'm': sb.Append( dt.ToString( "MM", inv ) ); break;
				case 'M': sb.Append( dt.ToString( "mm", inv ) ); break;
				case 'p': sb.Append( dt.Hour < 12 ? "AM" : "PM" ); break;
				case 'S': sb.Append( dt.ToString( "ss", inv ) ); break;
				case 'w': sb.Append( (int)dt.DayOfWeek ); break;
				case 'x': sb.Append( dt.ToString( "MM/dd/yy", inv ) ); break;
				case 'X': sb.Append( dt.ToString( "HH:mm:ss", inv ) ); break;
				case 'y': sb.Append( dt.ToString( "yy", inv ) ); break;
				case 'Y': sb.Append( dt.ToString( "yyyy", inv ) ); break;
				case '%': sb.Append( '%' ); break;
				default: sb.Append( '%' ).Append( k ); break;
			}
		}
		return sb.ToString();
	}

	// -- bit (LuaJIT BitOp) -------------------------------------------------------------------

	/// <summary>LuaJIT's number-to-int32 conversion: round to nearest even, keep the low 32 bits.</summary>
	public static int ToBit( double x )
	{
		double r = Math.Round( x, (MidpointRounding)0 /* ToEven */ ) % 4294967296.0;
		if ( double.IsNaN( r ) ) return 0;
		long l = (long)r;
		return unchecked((int)(uint)( l & 0xffffffffL ));
	}

	static object[] B( int v ) => new object[] { LuaOps.Num( v ) };

	static object[] Bit( LuaBuiltin f, int fn, object[] a )
	{
		switch ( fn )
		{
			case 400 /*BTobit*/: return B( ToBit( CheckNumber( a, 0, f ) ) );
			case 401 /*BTohex*/:
			{
				int x = ToBit( CheckNumber( a, 0, f ) );
				int n = LuaOps.At( a, 1 ) is null ? 8 : ToBit( CheckNumber( a, 1, f ) );
				bool upper = n < 0;
				if ( upper ) n = -n;
				if ( n > 8 ) n = 8;
				var hex = ( (uint)x ).ToString( upper ? "X8" : "x8" );
				return R( hex.Substring( 8 - n ) );
			}
			case 402 /*BNot*/: return B( ~ToBit( CheckNumber( a, 0, f ) ) );
			case 403 /*BAnd*/:
			case 404 /*BOr*/:
			case 405 /*BXor*/:
			{
				int acc = ToBit( CheckNumber( a, 0, f ) );
				for ( int i = 1; i < a.Length; i++ )
				{
					int v = ToBit( CheckNumber( a, i, f ) );
					acc = fn == 403 /*BAnd*/ ? acc & v : fn == 404 /*BOr*/ ? acc | v : acc ^ v;
				}
				return B( acc );
			}
			case 406 /*BLshift*/: return B( ToBit( CheckNumber( a, 0, f ) ) << ( ToBit( CheckNumber( a, 1, f ) ) & 31 ) );
			case 407 /*BRshift*/: return B( (int)( (uint)ToBit( CheckNumber( a, 0, f ) ) >> ( ToBit( CheckNumber( a, 1, f ) ) & 31 ) ) );
			case 408 /*BArshift*/: return B( ToBit( CheckNumber( a, 0, f ) ) >> ( ToBit( CheckNumber( a, 1, f ) ) & 31 ) );
			case 409 /*BRol*/:
			case 410 /*BRor*/:
			{
				uint x = (uint)ToBit( CheckNumber( a, 0, f ) );
				int n = ToBit( CheckNumber( a, 1, f ) ) & 31;
				if ( fn == 410 /*BRor*/ ) n = ( 32 - n ) & 31;
				return B( (int)( ( x << n ) | ( x >> ( ( 32 - n ) & 31 ) ) ) );
			}
			case 411 /*BSwap*/:
			{
				uint x = (uint)ToBit( CheckNumber( a, 0, f ) );
				return B( (int)( ( x >> 24 ) | ( ( x >> 8 ) & 0xff00 ) | ( ( x << 8 ) & 0xff0000 ) | ( x << 24 ) ) );
			}
		}
		throw new LuaError( "unknown builtin " + fn );
	}

	// -- debug --------------------------------------------------------------------------------

	static object[] Debug( LuaBuiltin f, int fn, object[] a )
	{
		switch ( fn )
		{
			case 500 /*DTraceback*/:
			{
				var msg = LuaOps.At( a, 0 );
				if ( msg is not null && msg is not string && msg is not double ) return R( msg );
				var text = msg is null ? "" : LuaOps.ToStringRaw( msg ) + "\n";
				return R( text + "stack traceback:\n\t[C]: in function 'traceback'" );
			}
			case 501 /*DGetinfo*/:
			{
				var t = new LuaTable();
				var target = LuaOps.At( a, 0 ) as LuaFunction;
				t.RawSet( "source", "@" + ( target?.Source ?? "?" ) );
				t.RawSet( "short_src", target?.Source ?? "?" );
				t.RawSet( "what", target is LuaBuiltin ? "C" : "Lua" );
				t.RawSet( "linedefined", LuaOps.Num( target?.Line ?? -1 ) );
				t.RawSet( "currentline", LuaOps.Num( -1 ) );
				if ( target is not null ) t.RawSet( "func", target );
				return R( t );
			}
			case 503 /*DGetmetatable*/: return R( LuaOps.GetMeta( LuaOps.At( a, 0 ) ) );
			case 504 /*DSetmetatable*/:
			{
				if ( LuaOps.At( a, 0 ) is LuaTable t ) t.Meta = LuaOps.At( a, 1 ) as LuaTable;
				else if ( LuaOps.At( a, 0 ) is LuaUserdata u ) u.Meta = LuaOps.At( a, 1 ) as LuaTable;
				return R( LuaOps.At( a, 0 ) );
			}
			case 502 /*DNil*/: return R( null );
			case 700 /*BModule*/:
			{
				var name = CheckString( a, 0, f );
				var root = f.Env.Root;
				var loaded = ( (LuaTable)( (LuaTable)root.G.RawGetStr( "package" ) ).RawGetStr( "loaded" ) );
				// "a.b" is field b of the global table a, made when it isn't there (luaL_findtable).
				var home = root.G;
				var words = name.Split( '.' );
				for ( int i = 0; i < words.Length - 1; i++ )
				{
					var next = home.RawGetStr( words[i] ) as LuaTable;
					if ( next is null ) { next = new LuaTable(); home.RawSet( words[i], next ); }
					home = next;
				}
				var last = words[words.Length - 1];
				var m = loaded.RawGetStr( name ) as LuaTable ?? home.RawGetStr( last ) as LuaTable;
				if ( m is null )
				{
					m = new LuaTable();
					m.RawSet( "_NAME", name );
					m.RawSet( "_M", m );
					m.RawSet( "_PACKAGE", name.Contains( "." ) ? name.Substring( 0, name.LastIndexOf( '.' ) + 1 ) : "" );
				}
				loaded.RawSet( name, m );
				home.RawSet( last, m );
				root.LastModule = m;
				for ( int i = 1; i < a.Length; i++ )
					if ( a[i] is LuaFunction opt ) LuaOps.Call( opt, new object[] { m } );
				return LuaOps.Empty;
			}
			case 701 /*PSeeall*/:
			{
				var m = CheckTable( a, 0, f );
				var meta = m.Meta ?? new LuaTable();
				meta.RawSet( "__index", f.Env.Root.G );
				m.Meta = meta;
				return LuaOps.Empty;
			}
		}
		throw new LuaError( "unknown builtin " + fn );
	}
}

