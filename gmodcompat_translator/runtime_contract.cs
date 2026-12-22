// The runtime contract: every type and member that translator output calls.
//
// Phase 2 implements these for real as .csx scripts in sbox/gmod_compat/Assets/gmodcompat/runtime/.
// This file holds only the signatures (bodies are stubs), and tests/cscheck compiles generated
// code against it to catch C# errors without starting s&box.
//
// Breen limits apply to the real runtime: no structs, abstract classes, own interfaces or own
// generics, and static classes may only hold const / static readonly fields. So LuaFunction and
// LuaChunk are plain classes with virtual members, not abstract ones.

using System;
using System.Collections.Generic;

/// <summary>A captured local, shared by the function that declares it and every closure using it.</summary>
public sealed class LuaCell
{
	public object V;
	public LuaCell( object v ) { V = v; }
}

/// <summary>
/// Base of every Lua function. Generated code derives one sealed class per Lua function and
/// overrides the Invoke matching its parameter count (0-3, others forward to it) or InvokeN.
/// Every Invoke returns the FIRST result and sets LuaOps.S.Multi: Empty for no results, null for
/// exactly one, the full array for several. LuaOps.All( result ) right after a call gives all.
/// </summary>
public class LuaFunction
{
	public virtual string Name => "?";
	public virtual string Source => "?";
	public virtual int Line => 0;
	public virtual object Invoke0() => null;
	public virtual object Invoke1( object a ) => null;
	public virtual object Invoke2( object a, object b ) => null;
	public virtual object Invoke3( object a, object b, object c ) => null;
	public virtual object InvokeN( object[] args ) => null;
}

/// <summary>Process-wide state generated code touches.</summary>
public sealed class LuaShared
{
	/// <summary>Extra results of the last call: Empty = none, null = exactly one, else all of them.</summary>
	public object[] Multi;
	/// <summary>Lua call depth, for the stack-overflow error.</summary>
	public int Depth;
}

/// <summary>One translated file. Load creates its main function bound to an environment.</summary>
public class LuaChunk
{
	public virtual string Source => "?";
	public virtual LuaFunction Load( LuaEnv env ) => null;
}

/// <summary>Translated files register their chunk here from a top-level statement.</summary>
public static class LuaRegistry
{
	public static void Add( LuaChunk chunk ) { }
}

/// <summary>
/// A Lua state. Generated code caches _G's slots per function:
///   read:  ( ( gs_N ??= env.G.SlotFor( "x" ) ).Value ?? env.GlobalMiss( "x" ) )
///   write: env.SetGlobalSlot( gs_N ??= env.G.SlotFor( "x" ), "x", value );
/// </summary>
public sealed class LuaEnv
{
	public readonly LuaTable G = new LuaTable();
	/// <summary>A global read whose slot is empty: _G's __index, else nil.</summary>
	public object GlobalMiss( string name ) => null;
	public void SetGlobalSlot( LuaSlot slot, string name, object value ) { }
}

/// <summary>One hash-part entry of a table. Value null = absent.</summary>
public sealed class LuaSlot
{
	public object Key;
	public object Value;
}

public sealed class LuaTable
{
	public LuaTable() { }
	/// <summary>Hash part: key -> slot. Generated code reads it directly for t.k fast paths.</summary>
	public Dictionary<object, LuaSlot> Hash;
	/// <summary>The slot for a string key, created empty if missing (tables whose slots are cached are pinned).</summary>
	public LuaSlot SlotFor( string key ) => null;
	/// <summary>
	/// A table constructor: positional values (may be null), alternating key/value pairs (may be
	/// null), and the values of a final call or `...` (may be null) appended after the positional ones.
	/// </summary>
	public static LuaTable Build( object[] positional, object[] keyed, object[] tail ) => new LuaTable();
}

/// <summary>A generic-for iterator: Next returns the loop values, or null when the loop ends.</summary>
public sealed class LuaForIn
{
	public object[] Next() => null;
}

public static class LuaOps
{
	public static readonly object True = true;
	public static readonly object False = false;
	public static readonly object[] Empty = new object[0];
	public static readonly LuaShared S = new LuaShared();
	public const int MaxDepth = 200;

	// values
	public static object Bool( bool b ) => b ? True : False;
	public static bool Truthy( object v ) => v is not null && !( v is bool b && !b );
	/// <summary>Boxes a number (small integers may come from a cache).</summary>
	public static object Num( double d ) => d;
	public static void Discard( object v ) { }
	public static void Discard( object[] v ) { }

	// value lists
	public static object At( object[] values, int index ) => null;
	public static object First( object[] values ) => null;
	public static object[] Rest( object[] values, int from ) => Empty;
	public static object[] Append( object[] head, object[] tail ) => head;

	// calls (honour __call). Each returns the first result; see LuaFunction.
	public static object Call0( object f ) => null;
	public static object Call1( object f, object a ) => null;
	public static object Call2( object f, object a, object b ) => null;
	public static object Call3( object f, object a, object b, object c ) => null;
	public static object CallN( object f, object[] args ) => null;
	/// <summary>obj:m(args): looks up obj[m] once and passes obj as the first argument.</summary>
	public static object Method0( object obj, string m ) => null;
	public static object Method1( object obj, string m, object a ) => null;
	public static object Method2( object obj, string m, object a, object b ) => null;
	public static object MethodN( object obj, string m, object[] args ) => null;
	/// <summary>The function to call for a callee that isn't a LuaFunction (__call wrapper, or an error).</summary>
	public static LuaFunction Callable( object f ) => null;
	public static LuaEnv ModuleEnv( LuaEnv env ) => env;
	/// <summary>obj:m(...): the function to call; the caller passes obj as the first argument.</summary>
	public static LuaFunction MethodTarget( object obj, string m ) => null;
	/// <summary>Every result of the call that just returned `first` (reads S.Multi).</summary>
	public static object[] All( object first ) => Empty;
	/// <summary>Returns several results: sets S.Multi and returns the first.</summary>
	public static object Ret( object[] values ) => null;
	public static Exception Overflow() => null;

	// tables (honour __index / __newindex)
	public static object Index( object obj, object key ) => null;
	public static void SetIndex( object obj, object key, object value ) { }
	/// <summary>t.k / t.k = v for a constant string key.</summary>
	public static object IndexStr( object obj, string key ) => null;
	public static void SetIndexStr( object obj, string key, object value ) { }
	/// <summary>t[k] / t[k] = v for a key the translator knows is a number (no boxing).</summary>
	public static object IndexNum( object obj, double key ) => null;
	public static void SetIndexNum( object obj, double key, object value ) { }

	// arithmetic (numbers, numeric strings, then __add etc.)
	public static object Add( object a, object b ) => null;
	public static object Sub( object a, object b ) => null;
	public static object Mul( object a, object b ) => null;
	public static object Div( object a, object b ) => null;
	public static object Mod( object a, object b ) => null;
	public static object Pow( object a, object b ) => null;
	/// <summary>Lua's % on two numbers known to be numbers.</summary>
	public static double ModNum( double a, double b ) => 0;
	public static object Neg( object a ) => null;
	public static object Len( object a ) => null;
	public static object Concat( object a, object b ) => null;

	// comparison (__eq / __lt / __le)
	public static bool Eq( object a, object b ) => false;
	public static bool Neq( object a, object b ) => false;
	public static bool Lt( object a, object b ) => false;
	public static bool Le( object a, object b ) => false;
	public static bool Gt( object a, object b ) => false;
	public static bool Ge( object a, object b ) => false;

	// loops
	/// <summary>A numeric-for bound as a double. what is "initial", "limit" or "step" for the error message.</summary>
	public static double ForNumber( object v, string what ) => 0;
	/// <summary>Adjusts an explist to (function, state, control) and returns the iterator.</summary>
	public static LuaForIn ForIn( object[] explist ) => new LuaForIn();

	// errors
	/// <summary>
	/// Turns any exception thrown inside a Lua function into a Lua error that names the function's
	/// file and the current line, adding a traceback frame. Generated code throws the result.
	/// </summary>
	public static Exception Rethrow( Exception e, LuaFunction where, int line ) => e;
}
