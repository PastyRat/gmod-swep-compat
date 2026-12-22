//
// Lua runtime: core types, tables and operators, in ONE file on purpose. In Breen a call between
// .csx files costs ~200 ns but a call inside one file ~100 ns (PHASE0_RESULTS.md, "Speed work"),
// and these pieces call each other on every Lua operation. The libraries (LuaStdlib.csx,
// LuaString.csx) are separate: they are reached once per builtin call.
//

//
// Lua runtime, part 1: the core types translated code builds on.
// Contract: gmodcompat_translator/runtime_contract.cs. Breen rules apply (see PHASE0_RESULTS.md):
// no structs, abstract classes, own interfaces or generics; static classes hold only static
// methods, consts and static readonly fields; never keep a lambda (they die when scripts load).
//
// Values: nil = null, booleans = LuaOps.True/False, numbers = boxed double, strings = string with
// one char per byte, tables = LuaTable, functions = LuaFunction, engine objects = LuaUserdata.
//

/// <summary>A captured local, shared by the function that declares it and every closure using it.</summary>
public sealed class LuaCell
{
	public object V;
	public LuaCell( object v ) { V = v; }
}

/// <summary>
/// Base of every Lua function: generated ones (one class per function) and builtins.
///
/// Calling convention (no arrays on the common path): Invoke0..Invoke3 take the arguments
/// directly, InvokeN takes any number. Every call returns the FIRST result; when a function
/// returns zero or several results it also sets LuaOps.S.Multi (Empty for none, the full array
/// for two or more) and sets it to null for exactly one. Callers that want every result call
/// LuaOps.All( result ) straight after the call returns.
///
/// A subclass overrides the Invoke matching its parameter count (the others forward to it) or,
/// for vararg / many-parameter functions, InvokeN; these defaults pack arguments into InvokeN.
/// </summary>
public class LuaFunction
{
	public virtual string Name => "?";
	public virtual string Source => "[C]";
	public virtual int Line => 0;
	public long Id = LuaOps.NextId();

	public virtual object Invoke0() => InvokeN( LuaOps.Empty );
	public virtual object Invoke1( object a ) => InvokeN( new object[] { a } );
	public virtual object Invoke2( object a, object b ) => InvokeN( new object[] { a, b } );
	public virtual object Invoke3( object a, object b, object c ) => InvokeN( new object[] { a, b, c } );

	public virtual object InvokeN( object[] args )
	{
		switch ( args.Length )
		{
			case 0: return Invoke0();
			case 1: return Invoke1( args[0] );
			case 2: return Invoke2( args[0], args[1] );
			default: return Invoke3( args[0], args[1], args[2] );
		}
	}
}

/// <summary>One translated file. Load binds its main function to an environment.</summary>
public class LuaChunk
{
	public virtual string Source => "?";
	public virtual LuaFunction Load( LuaEnv env ) => null;
}

/// <summary>Translated files register their chunk here from a top-level statement.</summary>
public static class LuaRegistry
{
	public static readonly Dictionary<string, LuaChunk> Chunks = new();

	public static void Add( LuaChunk chunk ) => Chunks[chunk.Source] = chunk;

	public static LuaChunk Get( string source ) => Chunks.TryGetValue( source, out var c ) ? c : null;
}

/// <summary>An engine object seen from Lua (entities, vectors...). Phase 4 fills these in.</summary>
public class LuaUserdata
{
	public LuaTable Meta;
	public object Value;
	public long Id = LuaOps.NextId();
	public virtual string TypeName => "userdata";
}

/// <summary>
/// A Lua error in flight. Value is the Lua error value (usually a string). Frames collects the
/// traceback as the error passes up through generated functions.
/// </summary>
public sealed class LuaError : Exception
{
	public object Value;
	/// <summary>
	/// How many Lua functions up the "file:line:" position is still to be added: 1 (the default)
	/// means the Lua function the error surfaces in, as for runtime errors and error(msg); 0 means
	/// none, as for error(msg, 0) or non-string error values.
	/// </summary>
	public int PositionLevel;
	public readonly List<string> Frames = new();

	// Breen: a base constructor argument must be a parameter or a literal, so Message is overridden instead.
	public LuaError( object value, int positionLevel = 1 ) : base( "Lua error" )
	{
		Value = value;
		PositionLevel = positionLevel;
	}

	public override string Message => LuaOps.ErrorText( Value );

	public string Traceback()
	{
		var sb = new System.Text.StringBuilder();
		sb.Append( LuaOps.ErrorText( Value ) );
		sb.Append( "\nstack traceback:" );
		foreach ( var f in Frames ) sb.Append( "\n\t" ).Append( f );
		return sb.ToString();
	}
}

/// <summary>Mutable process-wide state (static classes may only hold readonly fields).</summary>
public sealed class LuaShared
{
	/// <summary>Extra results of the last call (see LuaFunction): null = exactly one result.</summary>
	public object[] Multi;
	public long NextId = 1;
	public int Depth;
	public LuaTable StringMeta;
	/// <summary>The string library table the string metatable's __index points at (fast path).</summary>
	public LuaTable StringLib;
	public Random Random = new Random();
	public System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
}

/// <summary>
/// One Lua state: its globals (_G) and where print goes. The server and each client get their own.
/// </summary>
public class LuaEnv
{
	public readonly LuaTable G;
	/// <summary>The state's own env. A chunk that calls module() continues with a view whose G is the module table.</summary>
	public LuaEnv Root;
	/// <summary>The table the last module() call made or found (read by LuaOps.ModuleEnv).</summary>
	public LuaTable LastModule;
	/// <summary>"server" or "client"; sets SERVER / CLIENT.</summary>
	public string Realm = "server";
	/// <summary>When set, print() appends here instead of logging (tests).</summary>
	public List<string> Output;
	/// <summary>The function ipairs returns (created on first use).</summary>
	public LuaBuiltin IpairsIter;

	public LuaEnv()
	{
		G = new LuaTable();
		Root = this;
		// Generated code caches _G's slots (see GlobalMiss), so they must never be dropped.
		G.Pinned = true;
		LuaStdlib.Open( this );
	}

	/// <summary>A view of a state whose globals are a module table (see module()).</summary>
	public LuaEnv( LuaEnv root, LuaTable module )
	{
		G = module;
		G.Pinned = true;
		Root = root;
		Realm = root.Realm;
		Output = root.Output;
		IpairsIter = root.IpairsIter;
	}

	/// <summary>
	/// A global read whose cached _G slot is empty: honours _G's metatable (strict mode, lazy
	/// libraries...), else nil. Generated code: ( slot ??= env.G.SlotFor( "x" ) ).Value ?? env.GlobalMiss( "x" ).
	/// </summary>
	public object GlobalMiss( string name ) => G.Meta is null ? null : LuaOps.Index( G, name );

	/// <summary>A global write through a cached _G slot.</summary>
	public void SetGlobalSlot( LuaSlot slot, string name, object value )
	{
		if ( G.Meta is null || slot.Value is not null ) slot.Value = value;
		else LuaOps.SetIndex( G, name, value );
	}

	public object GetGlobal( string name )
	{
		var v = G.RawGetStr( name );
		if ( v is null && G.Meta is not null ) return LuaOps.Index( G, name );
		return v;
	}

	public void SetGlobal( string name, object value )
	{
		if ( G.Meta is null ) G.RawSet( name, value );
		else LuaOps.SetIndex( G, name, value );
	}

	public virtual void Print( string line )
	{
		if ( Output is not null ) Output.Add( line );
		else Log.Info( "[lua] " + LuaOps.FromBytes( line ) );
	}

	/// <summary>Runs a registered chunk. Returns its results; throws LuaError on error.</summary>
	public object[] RunChunk( string source, object[] args )
	{
		var chunk = LuaRegistry.Get( source );
		if ( chunk is null ) throw new LuaError( "no translated chunk '" + source + "' is loaded" );
		return LuaOps.Call( chunk.Load( this ), args ?? LuaOps.Empty );
	}
}

//
// Lua runtime, part 2: tables.
//
// Array part: keys 1..Count live in Arr[0..Count-1] (slots may hold null after `t[i] = nil`).
// Hash part: every other key maps to a LuaSlot (key, value) through a host Dictionary, and slots
// also sit in Order, in insertion order, for next(). Reading a key is one host lookup plus a
// field read: Breen runs host calls natively but script-level array indexing and extra call
// layers are slow (PHASE0_RESULTS.md, "Speed work").
// Clearing a key leaves its slot (value null) so next() keeps working during traversal, as Lua
// allows; dead slots are only dropped when a new key is added (undefined during traversal in
// Lua), and never for tables marked Pinned (_G: generated code caches its slots).
//

/// <summary>One hash-part entry. Value null = the key is absent.</summary>
public sealed class LuaSlot
{
	public object Key;
	public object Value;
	public int Pos;
}

public sealed class LuaTable
{
	public object[] Arr = LuaTable.NoValues;
	public int Count;
	public Dictionary<object, LuaSlot> Hash;
	public LuaSlot[] Order;
	public int OrderCount;
	int _deadSlots;
	public LuaTable Meta;
	/// <summary>Never drop dead slots (slots of this table are cached elsewhere).</summary>
	public bool Pinned;
	public long Id = LuaOps.NextId();

	public static readonly object[] NoValues = new object[0];

	public LuaTable() { }

	public LuaTable( int arraySize, int hashSize )
	{
		if ( arraySize > 0 ) Arr = new object[arraySize];
		if ( hashSize > 0 ) InitHash( hashSize );
	}

	void InitHash( int size )
	{
		Hash = new Dictionary<object, LuaSlot>( size );
		Order = new LuaSlot[Math.Max( 4, size )];
		OrderCount = 0;
	}

	/// <summary>A table constructor: positional values, alternating key/value pairs, then trailing values.</summary>
	public static LuaTable Build( object[] positional, object[] keyed, object[] tail )
	{
		int n = ( positional?.Length ?? 0 ) + ( tail?.Length ?? 0 );
		var t = new LuaTable( n, keyed is null ? 0 : keyed.Length / 2 );
		if ( keyed is not null )
		{
			for ( int i = 0; i + 1 < keyed.Length; i += 2 )
			{
				if ( keyed[i + 1] is not null ) t.Set( keyed[i], keyed[i + 1] );
				else if ( keyed[i] is null ) throw new LuaError( "table index is nil" );
			}
		}
		// Like Lua's constructor, positional values (nils included) fill the array part directly,
		// so #{1, nil, 3} is 3 as in LuaJIT. Keyed integer entries the array covers are overwritten,
		// as positional items win in Lua too.
		if ( n > 0 )
		{
			int k = 0;
			if ( positional is not null )
				for ( int i = 0; i < positional.Length; i++ ) t.Arr[k++] = positional[i];
			if ( tail is not null )
				for ( int i = 0; i < tail.Length; i++ ) t.Arr[k++] = tail[i];
			t.Count = n;
			while ( t.Count > 0 && t.Arr[t.Count - 1] is null ) t.Count--;
			if ( t.Hash is not null )
			{
				for ( int i = 1; i <= t.Count; i++ ) t.RemoveHash( LuaOps.Num( i ) );
				t.MigrateFromHash();
			}
		}
		return t;
	}

	// -- keys ---------------------------------------------------------------------------------

	/// <summary>Integer value of a number key that fits the array part, or 0.</summary>
	static int ArrayKey( double d )
	{
		if ( d >= 1 && d <= 2147483647 )
		{
			int i = (int)d;
			if ( i == d ) return i;
		}
		return 0;
	}

	static object NormalizeKey( object key )
	{
		// -0.0 and 0.0 are the same key.
		if ( key is double d && d == 0 ) return LuaOps.Zero;
		return key;
	}

	// -- raw get ------------------------------------------------------------------------------

	public object RawGet( object key )
	{
		if ( key is double d )
		{
			int i = ArrayKey( d );
			if ( i > 0 && i <= Count ) return Arr[i - 1];
			key = NormalizeKey( key );
		}
		else if ( key is null ) return null;
		if ( Hash is null ) return null;
		return Hash.TryGetValue( key, out var slot ) ? slot.Value : null;
	}

	public object RawGetNum( double d )
	{
		int i = ArrayKey( d );
		if ( i > 0 && i <= Count ) return Arr[i - 1];
		if ( Hash is null ) return null;
		return Hash.TryGetValue( d == 0 ? LuaOps.Zero : LuaOps.Num( d ), out var slot ) ? slot.Value : null;
	}

	public void RawSetNum( double d, object value )
	{
		int i = ArrayKey( d );
		if ( i > 0 ) SetInt( i, value );
		else RawSet( LuaOps.Num( d ), value );
	}

	public object RawGetStr( string key )
	{
		if ( Hash is null ) return null;
		return Hash.TryGetValue( key, out var slot ) ? slot.Value : null;
	}

	public object RawGetInt( int i )
	{
		if ( i > 0 && i <= Count ) return Arr[i - 1];
		if ( Hash is null ) return null;
		return Hash.TryGetValue( LuaOps.Num( i ), out var slot ) ? slot.Value : null;
	}

	/// <summary>The slot for a string key, created (empty) if missing. For caches: pin the table.</summary>
	public LuaSlot SlotFor( string key )
	{
		if ( Hash is null ) InitHash( 4 );
		if ( Hash.TryGetValue( key, out var slot ) ) return slot;
		slot = NewSlot( key );
		_deadSlots++;            // created empty
		return slot;
	}

	// -- raw set ------------------------------------------------------------------------------

	public void RawSet( object key, object value )
	{
		if ( key is null ) throw new LuaError( "table index is nil" );
		if ( key is double d )
		{
			if ( double.IsNaN( d ) ) throw new LuaError( "table index is NaN" );
			int i = ArrayKey( d );
			if ( i > 0 )
			{
				SetInt( i, value );
				return;
			}
			key = NormalizeKey( key );
		}
		SetHash( key, value );
	}

	/// <summary>Set without the nil/NaN key checks (constructor keys are checked by the caller).</summary>
	void Set( object key, object value ) => RawSet( key, value );

	public void SetInt( int i, object value )
	{
		if ( i > 0 && i <= Count )
		{
			Arr[i - 1] = value;
			if ( value is null && i == Count )
			{
				// Shrink past trailing nils so # stays cheap.
				while ( Count > 0 && Arr[Count - 1] is null ) Count--;
			}
			return;
		}
		if ( i == Count + 1 && i > 0 )
		{
			if ( value is null )
			{
				RemoveHash( LuaOps.Num( i ) );
				return;
			}
			if ( Count == Arr.Length )
			{
				var bigger = new object[Arr.Length == 0 ? 4 : Arr.Length * 2];
				Array.Copy( Arr, bigger, Count );
				Arr = bigger;
			}
			Arr[Count++] = value;
			if ( Hash is not null && Hash.Count > 0 )
			{
				RemoveHash( LuaOps.Num( i ) );
				// Pull following integer keys out of the hash part.
				MigrateFromHash();
			}
			return;
		}
		SetHash( LuaOps.Num( i ), value );
	}

	public void MigrateFromHash()
	{
		while ( Hash is not null )
		{
			var next = LuaOps.Num( Count + 1 );
			if ( !Hash.TryGetValue( next, out var slot ) || slot.Value is null ) return;
			var v = slot.Value;
			RemoveHash( next );
			if ( Count == Arr.Length )
			{
				var bigger = new object[Math.Max( 4, Arr.Length * 2 )];
				Array.Copy( Arr, bigger, Count );
				Arr = bigger;
			}
			Arr[Count++] = v;
		}
	}

	LuaSlot NewSlot( object key )
	{
		if ( !Pinned && _deadSlots > 8 && _deadSlots * 2 > OrderCount ) Compact();
		var slot = new LuaSlot();
		slot.Key = key;
		slot.Pos = OrderCount;
		if ( OrderCount == Order.Length )
		{
			var bigger = new LuaSlot[Order.Length * 2];
			Array.Copy( Order, bigger, OrderCount );
			Order = bigger;
		}
		Order[OrderCount++] = slot;
		Hash[key] = slot;
		return slot;
	}

	void SetHash( object key, object value )
	{
		if ( Hash is null )
		{
			if ( value is null ) return;
			InitHash( 4 );
		}
		if ( Hash.TryGetValue( key, out var slot ) )
		{
			if ( slot.Value is null && value is not null ) _deadSlots--;
			else if ( slot.Value is not null && value is null ) _deadSlots++;
			slot.Value = value;
			return;
		}
		if ( value is null ) return;
		NewSlot( key ).Value = value;
	}

	public void RemoveHash( object key )
	{
		if ( Hash is null ) return;
		if ( Hash.TryGetValue( key, out var slot ) && slot.Value is not null )
		{
			slot.Value = null;
			_deadSlots++;
		}
	}

	void Compact()
	{
		int n = 0;
		for ( int i = 0; i < OrderCount; i++ )
		{
			var slot = Order[i];
			if ( slot.Value is null )
			{
				Hash.Remove( slot.Key );
				continue;
			}
			slot.Pos = n;
			Order[n++] = slot;
		}
		for ( int i = n; i < OrderCount; i++ ) Order[i] = null;
		OrderCount = n;
		_deadSlots = 0;
	}

	// -- length and traversal -----------------------------------------------------------------

	/// <summary>The # operator: a border (t[n] ~= nil and t[n+1] == nil).</summary>
	public int Length()
	{
		if ( Count > 0 && Arr[Count - 1] is null )
		{
			// Binary search for a border inside the array part.
			int lo = 0, hi = Count;
			while ( hi - lo > 1 )
			{
				int mid = ( lo + hi ) / 2;
				if ( Arr[mid - 1] is null ) hi = mid; else lo = mid;
			}
			return lo;
		}
		if ( Hash is null || Hash.Count == 0 ) return Count;
		int n = Count;
		while ( RawGetInt( n + 1 ) is not null ) n++;
		return n;
	}

	/// <summary>
	/// Position-based iteration (no out parameters: untested in Breen). Returns the next
	/// occupied position after `pos` (start with -1), or -1 at the end. Positions 0..Count-1 are
	/// the array part, then hash slots. Read the entry with KeyAt / ValueAt.
	/// </summary>
	public int NextPosition( int pos )
	{
		int p = pos + 1;
		for ( ; p < Count; p++ )
			if ( Arr[p] is not null ) return p;
		for ( int h = p - Count; h < OrderCount; h++ )
			if ( Order[h].Value is not null ) return Count + h;
		return -1;
	}

	public object KeyAt( int pos ) => pos < Count ? LuaOps.Num( pos + 1 ) : Order[pos - Count].Key;

	public object ValueAt( int pos ) => pos < Count ? Arr[pos] : Order[pos - Count].Value;

	/// <summary>next(t, key): position of the entry after key, or -1 at the end.</summary>
	public int NextAfter( object key )
	{
		int pos = -1;
		if ( key is not null )
		{
			pos = PositionOf( key );
			if ( pos < 0 ) throw new LuaError( "invalid key to 'next'" );
		}
		return NextPosition( pos );
	}

	int PositionOf( object key )
	{
		if ( key is double d )
		{
			int i = ArrayKey( d );
			if ( i > 0 && i <= Count ) return i - 1;
			key = NormalizeKey( key );
		}
		if ( Hash is not null && Hash.TryGetValue( key, out var slot ) ) return Count + slot.Pos;
		return -1;
	}
}

//
// Lua runtime, part 3: operators, calls, metatables, conversions and errors.
// Every member translated code uses is listed in gmodcompat_translator/runtime_contract.cs.
//

public static class LuaOps
{
	public static readonly object True = true;
	public static readonly object False = false;
	public static readonly object[] Empty = new object[0];
	public static readonly object Zero = 0.0;
	public static readonly LuaShared S = new LuaShared();

	const int SmallMin = -256;
	const int SmallMax = 1024;
	static readonly object[] SmallNumbers = BuildSmallNumbers();
	const int MaxMetaChain = 100;

	static object[] BuildSmallNumbers()
	{
		var a = new object[SmallMax - SmallMin + 1];
		for ( int i = 0; i < a.Length; i++ ) a[i] = (double)( i + SmallMin );
		return a;
	}

	public static long NextId() => S.NextId++;

	// -- values -------------------------------------------------------------------------------

	public static object Bool( bool b ) => b ? True : False;

	public static bool Truthy( object v ) => v is not null && !( v is bool b && !b );

	public static object Num( double d )
	{
		if ( d >= SmallMin && d <= SmallMax )
		{
			int i = (int)d;
			if ( i == d && !( d == 0 && double.IsNegative( d ) ) ) return SmallNumbers[i - SmallMin];
		}
		return d;
	}

	public static void Discard( object v ) { }
	public static void Discard( object[] v ) { }

	public static string TypeName( object v )
	{
		if ( v is null ) return "nil";
		if ( v is bool ) return "boolean";
		if ( v is double ) return "number";
		if ( v is string ) return "string";
		if ( v is LuaTable ) return "table";
		if ( v is LuaFunction ) return "function";
		if ( v is LuaUserdata u ) return u.TypeName;
		return "userdata";
	}

	// -- value lists --------------------------------------------------------------------------

	public static object At( object[] values, int index ) => index < values.Length ? values[index] : null;

	public static object First( object[] values ) => values.Length > 0 ? values[0] : null;

	public static object[] Rest( object[] values, int from )
	{
		if ( from == 0 ) return values;
		if ( values.Length <= from ) return Empty;
		var r = new object[values.Length - from];
		Array.Copy( values, from, r, 0, r.Length );
		return r;
	}

	public static object[] Append( object[] head, object[] tail )
	{
		if ( tail.Length == 0 ) return head;
		var r = new object[head.Length + tail.Length];
		Array.Copy( head, r, head.Length );
		Array.Copy( tail, 0, r, head.Length, tail.Length );
		return r;
	}

	public static object[] One( object v ) => new object[] { v };

	// -- metatables ---------------------------------------------------------------------------

	public static LuaTable GetMeta( object v )
	{
		if ( v is LuaTable t ) return t.Meta;
		if ( v is string ) return S.StringMeta;
		if ( v is LuaUserdata u ) return u.Meta;
		return null;
	}

	public static object MetaField( object v, string ev )
	{
		var mt = GetMeta( v );
		return mt?.RawGetStr( ev );
	}

	// -- calls --------------------------------------------------------------------------------
	// See LuaFunction for the convention: calls return the first result; LuaOps.All( result )
	// right after a call gives every result.

	public const int MaxDepth = 200;

	/// <summary>Thrown when Depth passes MaxDepth (each generated function's finally undoes its +1).</summary>
	public static LuaError Overflow() => new LuaError( "stack overflow" );

	public static object Call0( object f ) => f is LuaFunction fn ? fn.Invoke0() : CallMeta( f, Empty );
	public static object Call1( object f, object a ) => f is LuaFunction fn ? fn.Invoke1( a ) : CallMeta( f, new object[] { a } );
	public static object Call2( object f, object a, object b ) => f is LuaFunction fn ? fn.Invoke2( a, b ) : CallMeta( f, new object[] { a, b } );
	public static object Call3( object f, object a, object b, object c ) => f is LuaFunction fn ? fn.Invoke3( a, b, c ) : CallMeta( f, new object[] { a, b, c } );
	public static object CallN( object f, object[] args ) => f is LuaFunction fn ? fn.InvokeN( args ) : CallMeta( f, args );

	/// <summary>Calls a non-function through its __call metamethod.</summary>
	static object CallMeta( object f, object[] args )
	{
		var handler = MetaField( f, "__call" );
		if ( handler is null ) throw new LuaError( "attempt to call a " + TypeName( f ) + " value" );
		var withSelf = new object[args.Length + 1];
		withSelf[0] = f;
		Array.Copy( args, 0, withSelf, 1, args.Length );
		return CallN( handler, withSelf );
	}

	/// <summary>
	/// The function to call for a callee that is not a LuaFunction: a wrapper that calls its
	/// __call metamethod, or an "attempt to call" error. Generated code:
	/// ( ( t = f ) is LuaFunction fn ? fn : LuaOps.Callable( t ) ).Invoke1( a ).
	/// </summary>
	/// <summary>After a chunk's module() call: the env the rest of the chunk (and functions it creates) uses.</summary>
	public static LuaEnv ModuleEnv( LuaEnv env ) => new LuaEnv( env.Root, env.Root.LastModule );

	public static LuaFunction Callable( object f )
	{
		var handler = MetaField( f, "__call" );
		if ( handler is null ) throw new LuaError( "attempt to call a " + TypeName( f ) + " value" );
		return new LuaCallWrapper( f, handler );
	}

	/// <summary>obj:m(...): the function to call (obj is passed as the first argument by the caller).</summary>
	public static LuaFunction MethodTarget( object obj, string m )
	{
		var f = IndexStr( obj, m );
		if ( f is LuaFunction fn ) return fn;
		if ( f is null ) throw new LuaError( "attempt to call method '" + m + "' (a nil value)" );
		return Callable( f );
	}

	/// <summary>t.k for a constant string key: one host lookup on the common path.</summary>
	public static object IndexStr( object obj, string key )
	{
		if ( obj is LuaTable t )
		{
			if ( t.Hash is not null && t.Hash.TryGetValue( key, out var slot ) && slot.Value is not null ) return slot.Value;
			if ( t.Meta is null ) return null;
		}
		else if ( obj is string && S.StringLib is not null && S.StringMeta?.RawGetStr( "__index" ) == S.StringLib )
		{
			// ("x"):upper() and friends: straight to the string library table.
			var v = S.StringLib.RawGetStr( key );
			if ( v is not null ) return v;
		}
		return Index( obj, key );
	}

	/// <summary>t.k = v for a constant string key.</summary>
	public static void SetIndexStr( object obj, string key, object value )
	{
		if ( obj is LuaTable t && value is not null && t.Hash is not null && t.Hash.TryGetValue( key, out var slot ) && slot.Value is not null )
		{
			// Overwriting an existing field: never reaches __newindex.
			slot.Value = value;
			return;
		}
		SetIndex( obj, key, value );
	}

	/// <summary>Every result of the call that just returned `first`.</summary>
	public static object[] All( object first )
	{
		var m = S.Multi;
		return m ?? new object[] { first };
	}

	/// <summary>Returns several results (sets S.Multi, returns the first).</summary>
	public static object Ret( object[] values )
	{
		if ( values.Length == 1 )
		{
			S.Multi = null;
			return values[0];
		}
		S.Multi = values;
		return values.Length > 0 ? values[0] : null;
	}

	/// <summary>Convenience for runtime code: every result as an array.</summary>
	public static object[] Call( object f, object[] args ) => All( CallN( f, args ) );

	static object MethodFunc( object obj, string method )
	{
		var f = Index( obj, method );
		if ( f is null ) throw new LuaError( "attempt to call method '" + method + "' (a nil value)" );
		return f;
	}

	public static object Method0( object obj, string m ) => Call1( MethodFunc( obj, m ), obj );
	public static object Method1( object obj, string m, object a ) => Call2( MethodFunc( obj, m ), obj, a );
	public static object Method2( object obj, string m, object a, object b ) => Call3( MethodFunc( obj, m ), obj, a, b );

	public static object MethodN( object obj, string m, object[] args )
	{
		var f = MethodFunc( obj, m );
		var withSelf = new object[args.Length + 1];
		withSelf[0] = obj;
		Array.Copy( args, 0, withSelf, 1, args.Length );
		return CallN( f, withSelf );
	}

	/// <summary>Old array-returning form, kept for runtime code: obj:method(args).</summary>
	public static object[] CallMethod( object obj, string method, object[] args ) => All( MethodN( obj, method, args ) );

	// -- indexing -----------------------------------------------------------------------------

	public static object Index( object obj, object key )
	{
		for ( int loop = 0; loop < MaxMetaChain; loop++ )
		{
			object handler;
			if ( obj is LuaTable t )
			{
				var v = t.RawGet( key );
				if ( v is not null || t.Meta is null ) return v;
				handler = t.Meta.RawGetStr( "__index" );
				if ( handler is null ) return null;
			}
			else
			{
				handler = MetaField( obj, "__index" );
				if ( handler is null )
					throw new LuaError( "attempt to index a " + TypeName( obj ) + " value" + KeyHint( key ) );
			}
			if ( handler is LuaFunction )
				return Call2( handler, obj, key );
			obj = handler;
		}
		throw new LuaError( "loop in gettable" );
	}

	public static void SetIndex( object obj, object key, object value )
	{
		for ( int loop = 0; loop < MaxMetaChain; loop++ )
		{
			object handler;
			if ( obj is LuaTable t )
			{
				if ( t.Meta is null || t.RawGet( key ) is not null )
				{
					t.RawSet( key, value );
					return;
				}
				handler = t.Meta.RawGetStr( "__newindex" );
				if ( handler is null )
				{
					t.RawSet( key, value );
					return;
				}
			}
			else
			{
				handler = MetaField( obj, "__newindex" );
				if ( handler is null )
					throw new LuaError( "attempt to index a " + TypeName( obj ) + " value" + KeyHint( key ) );
			}
			if ( handler is LuaFunction )
			{
				Call3( handler, obj, key, value );
				return;
			}
			obj = handler;
		}
		throw new LuaError( "loop in settable" );
	}

	/// <summary>t[k] for a number key the translator knows is a number (no boxing for tables).</summary>
	public static object IndexNum( object obj, double key )
	{
		if ( obj is LuaTable t )
		{
			var v = t.RawGetNum( key );
			if ( v is not null || t.Meta is null ) return v;
		}
		return Index( obj, Num( key ) );
	}

	public static void SetIndexNum( object obj, double key, object value )
	{
		if ( obj is LuaTable t && t.Meta is null )
		{
			t.RawSetNum( key, value );
			return;
		}
		SetIndex( obj, Num( key ), value );
	}

	static string KeyHint( object key ) => key is string s ? " (field '" + s + "')" : "";

	// -- numbers ------------------------------------------------------------------------------

	/// <summary>The number a value converts to for arithmetic (numbers and numeric strings), or null.</summary>
	public static object ToNumberObj( object v )
	{
		if ( v is double ) return v;
		if ( v is string s ) return ParseNumber( s );
		return null;
	}

	/// <summary>Lua's string-to-number conversion (decimal or 0x hex, surrounding spaces allowed), or null.</summary>
	public static object ParseNumber( string s )
	{
		int a = 0, b = s.Length;
		while ( a < b && IsSpace( s[a] ) ) a++;
		while ( b > a && IsSpace( s[b - 1] ) ) b--;
		if ( a == b ) return null;
		bool neg = false;
		int p = a;
		if ( s[p] == '-' || s[p] == '+' )
		{
			neg = s[p] == '-';
			p++;
		}
		if ( p + 1 < b && s[p] == '0' && ( s[p + 1] == 'x' || s[p + 1] == 'X' ) )
		{
			p += 2;
			if ( p == b ) return null;
			double h = 0;
			for ( ; p < b; p++ )
			{
				int d = HexDigit( s[p] );
				if ( d < 0 ) return null;
				h = h * 16 + d;
			}
			return neg ? -h : h;
		}
		// Only digits, one dot and an exponent: double.TryParse would also take "Infinity", "1,000"...
		for ( int i = a; i < b; i++ )
		{
			char c = s[i];
			if ( !( ( c >= '0' && c <= '9' ) || c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-' ) ) return null;
		}
		if ( double.TryParse( s.Substring( a, b - a ), (System.Globalization.NumberStyles)167, /* NumberStyles.Float: Breen won't compile a method that reads another type's const */
			System.Globalization.CultureInfo.InvariantCulture, out var r ) ) return r;
		return null;
	}

	public static int HexDigit( char c )
	{
		if ( c >= '0' && c <= '9' ) return c - '0';
		if ( c >= 'a' && c <= 'f' ) return c - 'a' + 10;
		if ( c >= 'A' && c <= 'F' ) return c - 'A' + 10;
		return -1;
	}

	public static bool IsSpace( char c ) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f' || c == '\v';

	/// <summary>tostring() for numbers: C's "%.14g", as Lua 5.1 and GMod print them (1e14 prints as 1e+14).</summary>
	public static string NumberToString( double d )
	{
		if ( d == Math.Floor( d ) && Math.Abs( d ) < 1e14 )
		{
			if ( d == 0 ) return double.IsNegative( d ) ? "-0" : "0";
			return ( (long)d ).ToString( System.Globalization.CultureInfo.InvariantCulture );
		}
		return LuaFormat.G( d, 14, false, false );
	}

	public static double ForNumber( object v, string what )
	{
		if ( v is double d ) return d;
		if ( ToNumberObj( v ) is double p ) return p;
		throw new LuaError( "'for' " + what + " value must be a number" );
	}

	// -- arithmetic ---------------------------------------------------------------------------

	static object Arith( string ev, object a, object b, int op )
	{
		if ( ToNumberObj( a ) is double x && ToNumberObj( b ) is double y ) return Num( ArithOp( op, x, y ) );
		var h = MetaField( a, ev ) ?? MetaField( b, ev );
		if ( h is not null ) return Call2( h, a, b );
		var bad = ToNumberObj( a ) is null ? a : b;
		throw new LuaError( "attempt to perform arithmetic on a " + TypeName( bad ) + " value" );
	}

	static double ArithOp( int op, double x, double y )
	{
		switch ( op )
		{
			case 0: return x + y;
			case 1: return x - y;
			case 2: return x * y;
			case 3: return x / y;
			case 4: return x - Math.Floor( x / y ) * y;
			default: return Math.Pow( x, y );
		}
	}

	/// <summary>Lua's % on two numbers the translator knows are numbers.</summary>
	public static double ModNum( double a, double b ) => a - Math.Floor( a / b ) * b;

	public static object Add( object a, object b ) => a is double x && b is double y ? x + y : Arith( "__add", a, b, 0 );
	public static object Sub( object a, object b ) => a is double x && b is double y ? x - y : Arith( "__sub", a, b, 1 );
	public static object Mul( object a, object b ) => a is double x && b is double y ? x * y : Arith( "__mul", a, b, 2 );
	public static object Div( object a, object b ) => a is double x && b is double y ? x / y : Arith( "__div", a, b, 3 );
	public static object Mod( object a, object b ) => a is double x && b is double y ? x - Math.Floor( x / y ) * y : Arith( "__mod", a, b, 4 );
	public static object Pow( object a, object b ) => a is double x && b is double y ? Math.Pow( x, y ) : Arith( "__pow", a, b, 5 );

	public static object Neg( object a )
	{
		if ( a is double x ) return -x;
		if ( ToNumberObj( a ) is double y ) return -y;
		var h = MetaField( a, "__unm" );
		if ( h is not null ) return Call2( h, a, a );
		throw new LuaError( "attempt to perform arithmetic on a " + TypeName( a ) + " value" );
	}

	public static object Len( object a )
	{
		if ( a is string s ) return Num( s.Length );
		if ( a is LuaTable t ) return Num( t.Length() );
		var h = MetaField( a, "__len" );
		if ( h is not null ) return Call1( h, a );
		throw new LuaError( "attempt to get length of a " + TypeName( a ) + " value" );
	}

	public static object Concat( object a, object b )
	{
		if ( ( a is string || a is double ) && ( b is string || b is double ) )
			return ToStringRaw( a ) + ToStringRaw( b );
		var h = MetaField( a, "__concat" ) ?? MetaField( b, "__concat" );
		if ( h is not null ) return Call2( h, a, b );
		var bad = a is string || a is double ? b : a;
		throw new LuaError( "attempt to concatenate a " + TypeName( bad ) + " value" );
	}

	// -- comparison ---------------------------------------------------------------------------

	public static bool RawEquals( object a, object b )
	{
		// object == object is a reference comparison (ReferenceEquals is unavailable in Breen).
		if ( a == b ) return true;
		if ( a is double x && b is double y ) return x == y;
		if ( a is string s && b is string t ) return string.Equals( s, t );
		if ( a is bool p && b is bool q ) return p == q;
		return false;
	}

	public static bool Eq( object a, object b )
	{
		if ( RawEquals( a, b ) ) return true;
		if ( ( a is LuaTable && b is LuaTable ) || ( a is LuaUserdata && b is LuaUserdata ) )
		{
			var h = MetaField( a, "__eq" );
			if ( h is not null && RawEquals( h, MetaField( b, "__eq" ) ) )
				return Truthy( Call2( h, a, b ) );
		}
		return false;
	}

	public static bool Neq( object a, object b ) => !Eq( a, b );

	public static bool Lt( object a, object b )
	{
		if ( a is double x && b is double y ) return x < y;
		if ( a is string s && b is string t ) return string.CompareOrdinal( s, t ) < 0;
		return CompareMeta( "__lt", a, b );
	}

	public static bool Le( object a, object b )
	{
		if ( a is double x && b is double y ) return x <= y;
		if ( a is string s && b is string t ) return string.CompareOrdinal( s, t ) <= 0;
		var h = MetaField( a, "__le" ) ?? MetaField( b, "__le" );
		if ( h is not null ) return Truthy( Call2( h, a, b ) );
		// Lua 5.1: a <= b is not (b < a) when only __lt exists.
		return !CompareMeta( "__lt", b, a );
	}

	public static bool Gt( object a, object b ) => Lt( b, a );
	public static bool Ge( object a, object b ) => Le( b, a );

	static bool CompareMeta( string ev, object a, object b )
	{
		var h = MetaField( a, ev ) ?? MetaField( b, ev );
		if ( h is not null ) return Truthy( Call2( h, a, b ) );
		var ta = TypeName( a );
		var tb = TypeName( b );
		if ( ta == tb ) throw new LuaError( "attempt to compare two " + ta + " values" );
		throw new LuaError( "attempt to compare " + ta + " with " + tb );
	}

	// -- strings ------------------------------------------------------------------------------

	/// <summary>tostring() without metamethods.</summary>
	public static string ToStringRaw( object v )
	{
		if ( v is string s ) return s;
		if ( v is double d ) return NumberToString( d );
		if ( v is null ) return "nil";
		if ( v is bool b ) return b ? "true" : "false";
		if ( v is LuaTable t ) return "table: 0x" + t.Id.ToString( "x8" );
		if ( v is LuaFunction f ) return ( f is LuaBuiltin ? "function: builtin: 0x" : "function: 0x" ) + f.Id.ToString( "x8" );
		if ( v is LuaUserdata u ) return u.TypeName + ": 0x" + u.Id.ToString( "x8" );
		return v.ToString();
	}

	/// <summary>tostring(), honouring __tostring.</summary>
	public static string ToStr( object v )
	{
		var h = MetaField( v, "__tostring" );
		if ( h is not null )
		{
			var r = Call1( h, v );
			if ( r is string rs ) return rs;
			if ( r is double rd ) return NumberToString( rd );
			throw new LuaError( "'__tostring' must return a string" );
		}
		return ToStringRaw( v );
	}

	/// <summary>Lua byte string -> .NET text (bytes decoded as UTF-8), for the engine side.</summary>
	public static string FromBytes( string luaString )
	{
		bool ascii = true;
		for ( int i = 0; i < luaString.Length; i++ ) if ( luaString[i] > 127 ) { ascii = false; break; }
		if ( ascii ) return luaString;
		var bytes = new byte[luaString.Length];
		for ( int i = 0; i < bytes.Length; i++ ) bytes[i] = (byte)luaString[i];
		return System.Text.Encoding.UTF8.GetString( bytes );
	}

	/// <summary>.NET text -> Lua byte string (UTF-8 bytes, one char each).</summary>
	public static string ToBytes( string text )
	{
		bool ascii = true;
		for ( int i = 0; i < text.Length; i++ ) if ( text[i] > 127 ) { ascii = false; break; }
		if ( ascii ) return text;
		var bytes = System.Text.Encoding.UTF8.GetBytes( text );
		var sb = new System.Text.StringBuilder( bytes.Length );
		for ( int i = 0; i < bytes.Length; i++ ) sb.Append( (char)bytes[i] );
		return sb.ToString();
	}

	// -- loops --------------------------------------------------------------------------------

	public static LuaForIn ForIn( object[] explist ) => new LuaForIn( At( explist, 0 ), At( explist, 1 ), At( explist, 2 ) );

	// -- errors -------------------------------------------------------------------------------

	public static string ErrorText( object value )
	{
		if ( value is string s ) return s;
		if ( value is double d ) return NumberToString( d );
		if ( value is null ) return "nil";
		return "(error object is a " + TypeName( value ) + " value)";
	}

	/// <summary>
	/// Turns any exception thrown inside a Lua function into a LuaError that knows where it happened:
	/// adds the "file:line:" prefix the first time (or at the level error() asked for) and a
	/// traceback frame on every function it passes through.
	/// </summary>
	public static Exception Rethrow( Exception e, LuaFunction where, int line )
	{
		var position = where.Source + ":" + line + ": ";
		if ( e is LuaError le )
		{
			if ( le.PositionLevel > 0 )
			{
				le.PositionLevel--;
				if ( le.PositionLevel == 0 && le.Value is string msg )
					le.Value = position + msg;
			}
			le.Frames.Add( where.Source + ":" + line + ": in function '" + where.Name + "'" );
			return le;
		}
		// An engine exception, or an error raised by the runtime itself (no position yet).
		var wrapped = new LuaError( position + e.Message, 0 );
		wrapped.Frames.Add( where.Source + ":" + line + ": in function '" + where.Name + "'" );
		return wrapped;
	}

}

/// <summary>Calls a callable non-function value through its __call metamethod.</summary>
public sealed class LuaCallWrapper : LuaFunction
{
	readonly object _target;
	readonly object _handler;

	public LuaCallWrapper( object target, object handler )
	{
		_target = target;
		_handler = handler;
	}

	public override object InvokeN( object[] args )
	{
		var withSelf = new object[args.Length + 1];
		withSelf[0] = _target;
		Array.Copy( args, 0, withSelf, 1, args.Length );
		return LuaOps.CallN( _handler, withSelf );
	}
}

/// <summary>A generic-for loop's iterator. Next returns the loop values, or null when it ends.</summary>
public sealed class LuaForIn
{
	readonly object _f;
	readonly object _state;
	object _control;
	// Fast paths: 1 = pairs over a table (next), 2 = ipairs over a table without metatable.
	readonly int _mode;
	int _pos = -1;

	public LuaForIn( object f, object state, object control )
	{
		_f = f;
		_state = state;
		_control = control;
		// 6 = LuaStdlib.NextFn, 4 = LuaStdlib.IpairsIterFn (literals: see Callable's note on consts).
		if ( state is LuaTable && control is null && f is LuaBuiltin b && b.Fn == 6 ) _mode = 1;
		else if ( state is LuaTable t && t.Meta is null && f is LuaBuiltin c && c.Fn == 4 ) _mode = 2;
	}

	public object[] Next()
	{
		if ( _mode == 1 )
		{
			var t = (LuaTable)_state;
			_pos = t.NextPosition( _pos );
			if ( _pos < 0 ) return null;
			return new object[] { t.KeyAt( _pos ), t.ValueAt( _pos ) };
		}
		if ( _mode == 2 )
		{
			var t = (LuaTable)_state;
			int i = (int)( _control is double d ? d : 0 ) + 1;
			var v = t.RawGetInt( i );
			if ( v is null ) return null;
			_control = LuaOps.Num( i );
			return new object[] { _control, v };
		}
		var first = LuaOps.Call2( _f, _state, _control );
		if ( first is null ) return null;
		_control = first;
		return LuaOps.All( first );
	}
}

