//
// The parts of GMod's util library (and game.GetAmmo*) that are built into its engine, so its own Lua files don't
// define them: JSON, KeyValues, geometry, model checks, surface names. Ids 900-959; 960+ are GmcPhys.BoneFn.
// Nested data is walked with a list, not by recursion: Breen stops at 128 nested calls.
//

/// <summary>Reached through GmcUtil.State.</summary>
public sealed class GmcUtilState
{
	public readonly List<string> Surfaces = new() { "default" };              // trace.SurfaceProps -> name
	public readonly Dictionary<string, int> SurfaceIds = new() { { "default", 0 } };
}

/// <summary>Reads JSON into Lua values, the way util.JSONToTable does. Throws LuaError on bad input.</summary>
public sealed class GmcJsonReader
{
	readonly string _s;
	readonly bool _keepKeys;     // JSONToTable( json, _, true ): keys and "[1 2 3]" strings stay strings
	int _at;

	public GmcJsonReader( string s, bool keepKeys ) { _s = s; _keepKeys = keepKeys; }

	LuaError Bad() => new LuaError( "invalid JSON at " + _at );

	void Space() { while ( _at < _s.Length && LuaOps.IsSpace( _s[_at] ) ) _at++; }

	char Peek() { Space(); if ( _at >= _s.Length ) throw Bad(); return _s[_at]; }

	void Expect( char c ) { if ( Peek() != c ) throw Bad(); _at++; }

	/// <summary>The whole text: one object or array.</summary>
	public LuaTable Root()
	{
		var open = new List<LuaTable>();       // the tables being read, outermost first
		var counts = new List<int>();          // how many items each has so far; -1 for an object
		LuaTable root = null;
		while ( true )
		{
			// A value starts here (or, right after an opening bracket, the closing one).
			int top = open.Count - 1;
			object key = null;
			if ( top >= 0 && counts[top] >= 0 ) { counts[top]++; key = LuaOps.Num( counts[top] ); }
			else if ( top >= 0 )
			{
				if ( Peek() != '"' ) throw Bad();
				key = Key( Text() );
				Expect( ':' );
			}
			var c = Peek();
			if ( top < 0 && c != '{' && c != '[' ) throw Bad();
			if ( c == '{' || c == '[' )
			{
				_at++;
				var t = new LuaTable();
				if ( root is null ) root = t; else open[top].RawSet( key, t );
				if ( Peek() != ( c == '{' ? '}' : ']' ) )
				{
					open.Add( t );
					counts.Add( c == '{' ? -1 : 0 );
					continue;
				}
				_at++;
			}
			else open[top].RawSet( key, Plain( c ) );
			// The value is over: a comma goes on, a closing bracket ends the table, which is itself a value.
			while ( open.Count > 0 )
			{
				var e = Peek();
				_at++;
				if ( e == ',' ) break;
				if ( e != ( counts[counts.Count - 1] < 0 ? '}' : ']' ) ) throw Bad();
				open.RemoveAt( open.Count - 1 );
				counts.RemoveAt( counts.Count - 1 );
			}
			if ( open.Count == 0 ) break;
		}
		Space();
		if ( _at < _s.Length ) throw Bad();
		return root;
	}

	object Key( string key )
	{
		if ( !_keepKeys && key.Length > 0 && "-.0123456789".IndexOf( key[0] ) >= 0 && LuaOps.ToNumberObj( key ) is double n && LuaOps.NumberToString( n ) == key ) return LuaOps.Num( n );
		return key;
	}

	object Plain( char c )
	{
		if ( c == '"' ) return Converted( Text() );
		if ( Word( "true" ) ) return LuaOps.True;
		if ( Word( "false" ) ) return LuaOps.False;
		if ( Word( "null" ) ) return null;
		int from = _at;
		while ( _at < _s.Length && "+-.0123456789eE".IndexOf( _s[_at] ) >= 0 ) _at++;
		if ( from == _at || !double.TryParse( _s.Substring( from, _at - from ), (System.Globalization.NumberStyles)167, System.Globalization.CultureInfo.InvariantCulture, out var d ) ) throw Bad();
		return LuaOps.Num( d );
	}

	bool Word( string w )
	{
		if ( string.CompareOrdinal( _s, _at, w, 0, w.Length ) != 0 ) return false;
		_at += w.Length;
		return true;
	}

	/// <summary>A string, as Lua bytes (\u escapes become UTF-8).</summary>
	string Text()
	{
		var sb = new System.Text.StringBuilder();
		_at++;
		while ( true )
		{
			if ( _at >= _s.Length ) throw Bad();
			var c = _s[_at++];
			if ( c == '"' ) return sb.ToString();
			if ( c != '\\' ) { sb.Append( c ); continue; }
			if ( _at >= _s.Length ) throw Bad();
			c = _s[_at++];
			if ( c == 'n' ) sb.Append( '\n' );
			else if ( c == 't' ) sb.Append( '\t' );
			else if ( c == 'r' ) sb.Append( '\r' );
			else if ( c == 'b' ) sb.Append( '\b' );
			else if ( c == 'f' ) sb.Append( '\f' );
			else if ( c == '"' || c == '\\' || c == '/' ) sb.Append( c );
			else if ( c == 'u' )
			{
				var u = "" + Hex();
				// A character outside the basic plane comes as two escapes.
				if ( char.IsHighSurrogate( u[0] ) && _at + 1 < _s.Length && _s[_at] == '\\' && _s[_at + 1] == 'u' ) { _at += 2; u += Hex(); }
				sb.Append( LuaOps.ToBytes( u ) );
			}
			else throw Bad();
		}
	}

	char Hex()
	{
		if ( _at + 4 > _s.Length ) throw Bad();
		int v = 0;
		for ( int i = 0; i < 4; i++ )
		{
			int d = "0123456789abcdef".IndexOf( char.ToLowerInvariant( _s[_at++] ) );
			if ( d < 0 ) throw Bad();
			v = v * 16 + d;
		}
		return (char)v;
	}

	/// <summary>"[1 2 3]" is a Vector and "{1 2 3}" an Angle, as TableToJSON writes them.</summary>
	object Converted( string s )
	{
		if ( _keepKeys || s.Length < 7 ) return s;
		bool vec = s[0] == '[' && s[s.Length - 1] == ']', ang = s[0] == '{' && s[s.Length - 1] == '}';
		if ( !vec && !ang ) return s;
		var p = s.Substring( 1, s.Length - 2 ).Split( ' ', GmcK.NoEmpty );
		if ( p.Length != 3 ) return s;
		var n = new double[3];
		for ( int i = 0; i < 3; i++ )
		{
			if ( LuaOps.ToNumberObj( p[i] ) is not double d ) return s;
			n[i] = d;
		}
		return vec ? new LuaVec( n[0], n[1], n[2] ) : new LuaAng( n[0], n[1], n[2] );
	}
}

/// <summary>Reads Valve KeyValues text into nested tables. Throws LuaError on bad input.</summary>
public sealed class GmcKeyValuesReader
{
	readonly string _s;
	readonly bool _escapes, _keepCase;
	int _at;
	bool _quoted;       // the last token was in quotes

	public GmcKeyValuesReader( string s, bool escapes, bool keepCase ) { _s = s; _escapes = escapes; _keepCase = keepCase; }

	/// <summary>The next word, "{" or "}", or null at the end.</summary>
	string Token()
	{
		_quoted = false;
		while ( _at < _s.Length )
		{
			if ( LuaOps.IsSpace( _s[_at] ) ) _at++;
			else if ( _s[_at] == '/' && _at + 1 < _s.Length && _s[_at + 1] == '/' ) { while ( _at < _s.Length && _s[_at] != '\n' ) _at++; }
			else break;
		}
		if ( _at >= _s.Length ) return null;
		var c = _s[_at];
		if ( c == '{' || c == '}' ) { _at++; return "" + c; }
		var sb = new System.Text.StringBuilder();
		if ( c == '"' )
		{
			_quoted = true;
			_at++;
			while ( true )
			{
				if ( _at >= _s.Length ) throw new LuaError( "invalid KeyValues: a quote is never closed" );
				c = _s[_at++];
				if ( c == '"' ) return sb.ToString();
				if ( c == '\\' && _escapes && _at < _s.Length )
				{
					c = _s[_at++];
					sb.Append( c == 'n' ? '\n' : c == 't' ? '\t' : c );
				}
				else sb.Append( c );
			}
		}
		while ( _at < _s.Length && !LuaOps.IsSpace( _s[_at] ) && _s[_at] != '{' && _s[_at] != '}' && _s[_at] != '"' ) sb.Append( _s[_at++] );
		return sb.ToString();
	}

	/// <summary>The contents of the root key: its own name is dropped, as in GMod.</summary>
	public LuaTable Root()
	{
		if ( Token() is null || Token() != "{" || _quoted ) throw new LuaError( "invalid KeyValues" );
		var open = new List<LuaTable> { new LuaTable() };      // the blocks being read, outermost first
		while ( true )
		{
			var t = open[open.Count - 1];
			var key = Token();
			if ( key is null ) throw new LuaError( "invalid KeyValues: a block is never closed" );
			if ( key == "}" && !_quoted )
			{
				if ( open.Count == 1 ) return t;
				open.RemoveAt( open.Count - 1 );
				continue;
			}
			if ( !_quoted && key.StartsWith( "[" ) ) continue;      // a platform condition ([$WIN32]) after a value
			object k = LuaOps.ToNumberObj( key ) is double kn ? LuaOps.Num( kn ) : _keepCase ? key : key.ToLowerInvariant();
			var v = Token();
			if ( v is null ) throw new LuaError( "invalid KeyValues: a key has no value" );
			if ( v == "{" && !_quoted )
			{
				var block = new LuaTable();
				t.RawSet( k, block );
				open.Add( block );
			}
			else t.RawSet( k, LuaOps.ToNumberObj( v ) is double vn ? LuaOps.Num( vn ) : v );
		}
	}
}

public static class GmcUtil
{
	public static readonly GmcUtilState State = new GmcUtilState();

	/// <summary>What util.Compress puts in front: there is no LZMA here, so "compressed" data is the data itself, marked.</summary>
	const string Packed = "\u0001GMCZ\u0001";

	static object[] R( object v ) => new object[] { v };
	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 V3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );

	public static void Install( LuaEnv env )
	{
		var util = (LuaTable)env.G.RawGetStr( "util" );
		string[] un = { "TableToJSON", "JSONToTable", "GetSurfacePropName", "GetSurfaceIndex", "IsValidModel", "IsValidProp", "IsValidRagdoll", "SharedRandom", "DistanceToLine",
			"IntersectRayWithPlane", "IntersectRayWithOBB", "KeyValuesToTable", "GetPixelVisibleHandle", "PixelVisible", "Compress", "Decompress", "Base64Encode", "Base64Decode" };
		for ( int i = 0; i < un.Length; i++ ) util.RawSet( un[i], new GmcNative( env, 900 + i, un[i] ) );
		var game = env.G.RawGetStr( "game" ) as LuaTable;
		if ( game is null ) { game = new LuaTable(); env.G.RawSet( "game", game ); }
		game.RawSet( "GetAmmoName", new GmcNative( env, 920, "GetAmmoName" ) );
		game.RawSet( "AddAmmoType", new GmcNative( env, 922, "AddAmmoType" ) );
		// GMod's built-in ammo types, in its order: addons use their numbers.
		if ( GmcWeapons.State.AmmoNames.Count == 0 )
			foreach ( var n in new[] { "AR2", "AR2AltFire", "Pistol", "SMG1", "357", "XBowBolt", "Buckshot", "RPG_Round", "SMG1_Grenade", "Grenade", "slam", "AlyxGun", "SniperRound",
				"SniperPenetratedRound", "Thumper", "Gravity", "Battery", "GaussEnergy", "CombineCannon", "AirboatGun", "StriderMinigun", "HelicopterGun" } ) GmcWeapons.AmmoId( n );
		game.RawSet( "GetAmmoID", new GmcNative( env, 921, "GetAmmoID" ) );
	}

	// ---- surfaces --------------------------------------------------------------------------

	/// <summary>The Source name of the surface a trace hit ("metal", "flesh"...); null when it hit nothing.</summary>
	public static string SurfaceName( SceneTraceResult r, LuaEntity hit )
	{
		if ( !r.Hit ) return null;
		if ( hit.IsPlayerEnt || GmcWorld.IsNpc( hit ) ) return "flesh";
		var name = ( r.Surface?.ResourceName ?? "" ).ToLowerInvariant();
		if ( name.StartsWith( "gmod_" ) ) name = name.Substring( 5 );
		int dot = name.IndexOf( '.' );            // s&box: "metal.sheet"
		if ( dot > 0 ) name = name.Substring( 0, dot );
		return name == "" ? "default" : name;
	}

	public static double SurfaceId( string name )
	{
		if ( name is null ) return 0.0;
		if ( State.SurfaceIds.TryGetValue( name, out var id ) ) return id;
		id = State.Surfaces.Count;
		State.Surfaces.Add( name );
		State.SurfaceIds[name] = id;
		return id;
	}

	/// <summary>trace.MatType: a MAT_* letter, concrete when the surface isn't one Source tells apart.</summary>
	public static double MatType( string name )
	{
		if ( name is null ) return 0.0;
		if ( name.Contains( "alienflesh" ) ) return 72.0;
		if ( name.Contains( "flesh" ) ) return 70.0;
		if ( name.Contains( "grate" ) ) return 71.0;
		if ( name.Contains( "vent" ) ) return 86.0;
		if ( name.Contains( "metal" ) || name.Contains( "crowbar" ) || name.Contains( "grenade" ) || name.Contains( "weapon" ) ) return 77.0;
		if ( name.Contains( "wood" ) ) return 87.0;
		if ( name.Contains( "glass" ) ) return 89.0;
		if ( name.Contains( "plastic" ) || name.Contains( "rubber" ) || name.Contains( "cardboard" ) ) return 76.0;
		if ( name.Contains( "tile" ) || name.Contains( "ceramic" ) ) return 84.0;
		if ( name.Contains( "grass" ) ) return 85.0;
		if ( name.Contains( "sand" ) ) return 78.0;
		if ( name.Contains( "snow" ) ) return 74.0;
		if ( name.Contains( "dirt" ) || name.Contains( "gravel" ) || name.Contains( "mud" ) ) return 68.0;
		if ( name.Contains( "water" ) || name.Contains( "slime" ) ) return 83.0;
		return 67.0;
	}

	// ---- JSON ------------------------------------------------------------------------------

	static void Quote( System.Text.StringBuilder sb, string s )
	{
		sb.Append( '"' );
		foreach ( var c in s )
		{
			if ( c == '"' ) sb.Append( "\\\"" );
			else if ( c == '\\' ) sb.Append( "\\\\" );
			else if ( c == '\n' ) sb.Append( "\\n" );
			else if ( c == '\r' ) sb.Append( "\\r" );
			else if ( c == '\t' ) sb.Append( "\\t" );
			else if ( c < ' ' ) sb.Append( "\\u" + ( (int)c ).ToString( "x4" ) );
			else sb.Append( c );
		}
		sb.Append( '"' );
	}

	static void Line( System.Text.StringBuilder sb, bool pretty, int depth )
	{
		if ( !pretty ) return;
		sb.Append( '\n' );
		for ( int i = 0; i < depth; i++ ) sb.Append( '\t' );
	}

	static string N( double d ) => LuaOps.NumberToString( d );

	/// <summary>False for what JSON can't hold (functions, entities): GMod leaves those out.</summary>
	static bool Writable( object v ) => v is string || v is double || v is bool || v is LuaTable || v is LuaVec || v is LuaAng;

	static void Plain( System.Text.StringBuilder sb, object v )
	{
		if ( v is string s ) Quote( sb, s );
		else if ( v is double d ) sb.Append( double.IsNaN( d ) || double.IsInfinity( d ) ? "null" : N( d ) );
		else if ( v is bool b ) sb.Append( b ? "true" : "false" );
		else if ( v is LuaVec x ) sb.Append( "\"[" + N( x.X ) + " " + N( x.Y ) + " " + N( x.Z ) + "]\"" );
		else if ( v is LuaAng g ) sb.Append( "\"{" + N( g.P ) + " " + N( g.Y ) + " " + N( g.R ) + "}\"" );
		else sb.Append( "null" );
	}

	/// <summary>Whether the table's keys are 1, 2, 3...: those become a JSON array.</summary>
	static bool IsList( LuaTable t )
	{
		int keys = 0;
		for ( int pos = t.NextPosition( -1 ); pos >= 0; pos = t.NextPosition( pos ) ) keys++;
		for ( int i = 1; i <= keys; i++ ) if ( t.RawGetNum( (double)i ) is null ) return false;
		return true;
	}

	static string ToJson( LuaTable root, bool pretty )
	{
		var sb = new System.Text.StringBuilder();
		var open = new List<LuaTable> { root };        // the tables being written, outermost first
		var at = new List<int> { -1 };                 // where each one is: a table position, or the last index of a list
		var lists = new List<bool> { IsList( root ) };
		var some = new List<bool> { false };           // whether anything was written in it yet
		sb.Append( lists[0] ? '[' : '{' );
		while ( open.Count > 0 )
		{
			int top = open.Count - 1;
			var t = open[top];
			object k = null, v = null;
			bool more = false;
			if ( lists[top] )
			{
				int i = at[top] < 0 ? 1 : at[top] + 1;
				at[top] = i;
				v = t.RawGetNum( (double)i );
				more = v is not null;
			}
			else
			{
				int pos = t.NextPosition( at[top] );
				while ( pos >= 0 && !( ( t.KeyAt( pos ) is string || t.KeyAt( pos ) is double || t.KeyAt( pos ) is bool ) && Writable( t.ValueAt( pos ) ) ) ) pos = t.NextPosition( pos );
				if ( pos >= 0 ) { more = true; at[top] = pos; k = t.KeyAt( pos ); v = t.ValueAt( pos ); }
			}
			if ( !more )
			{
				if ( some[top] ) Line( sb, pretty, top );
				sb.Append( lists[top] ? ']' : '}' );
				open.RemoveAt( top ); at.RemoveAt( top ); lists.RemoveAt( top ); some.RemoveAt( top );
				continue;
			}
			if ( some[top] ) sb.Append( ',' );
			some[top] = true;
			Line( sb, pretty, top + 1 );
			if ( k is not null )
			{
				Quote( sb, LuaOps.ToStringRaw( k ) );
				sb.Append( pretty ? ": " : ":" );
			}
			if ( v is not LuaTable inner ) { Plain( sb, v ); continue; }
			foreach ( var o in open ) if ( o == inner ) throw new LuaError( "util.TableToJSON: the table contains itself" );
			open.Add( inner ); at.Add( -1 ); lists.Add( IsList( inner ) ); some.Add( false );
			sb.Append( lists[top + 1] ? '[' : '{' );
		}
		return sb.ToString();
	}

	// ---- models ----------------------------------------------------------------------------

	static bool ModelExists( string name )
	{
		if ( name is null || name == "" ) return false;
		var path = GmcSwep.MountPath( name );
		if ( GmcWeapons.State.Models.ContainsKey( path ) ) return true;
		var mount = Sandbox.Mounting.Directory.Get( "gmod" );
		// Before the mount has its file list nothing can be ruled out.
		if ( mount is null || !mount.IsMounted || !mount.IsIndexed ) return name.EndsWith( ".mdl", GmcK.NoCase );
		return mount.GetByPath( path ) is not null;
	}

	/// <summary>How many physics bodies the model has (a prop has one, a ragdoll several); -1 while that isn't known.</summary>
	static int Bodies( string name )
	{
		var m = GmcSwep.GetModel( name );
		return m is null ? -1 : m.Physics is null ? 0 : m.Physics.Parts.Count;
	}

	// ---- dispatch --------------------------------------------------------------------------

	static string Str( object[] a, int i )
	{
		var v = LuaOps.At( a, i );
		if ( v is string || v is double ) return LuaOps.ToStringRaw( v );
		throw new LuaError( "bad argument #" + ( i + 1 ) + " (string expected, got " + LuaOps.TypeName( v ) + ")" );
	}

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		if ( id >= 960 ) return GmcPhys.BoneFn( f, id - 960, a );
		switch ( id )
		{
			case 900:
			{
				if ( LuaOps.At( a, 0 ) is not LuaTable t ) throw new LuaError( "bad argument #1 to 'TableToJSON' (table expected, got " + LuaOps.TypeName( LuaOps.At( a, 0 ) ) + ")" );
				return R( ToJson( t, LuaOps.Truthy( LuaOps.At( a, 1 ) ) ) );
			}
			case 901:
			{
				var text = Str( a, 0 );
				try { return R( new GmcJsonReader( text, LuaOps.Truthy( LuaOps.At( a, 2 ) ) ).Root() ); }
				catch ( LuaError ) { return R( null ); }
			}
			case 902:
			{
				int i = (int)GmcMath.Num( a, 0, 0 );
				return R( i >= 0 && i < State.Surfaces.Count ? State.Surfaces[i] : "" );
			}
			case 903: return R( SurfaceId( Str( a, 0 ).ToLowerInvariant() ) );
			case 904: return R( LuaOps.Bool( ModelExists( LuaOps.At( a, 0 ) as string ) ) );
			case 905: case 906:
			{
				var name = LuaOps.At( a, 0 ) as string;
				if ( !ModelExists( name ) ) return R( LuaOps.False );
				int n = Bodies( name );
				return R( LuaOps.Bool( id == 905 ? n == 1 || n < 0 : n > 1 ) );
			}
			case 907:
			{
				// util.SharedRandom( name, min, max, seed ): the same number in both Lua states within a tick.
				double lo = GmcMath.Num( a, 1, 0 ), hi = GmcMath.Num( a, 2, 1 );
				uint h = 2166136261;
				foreach ( var c in Str( a, 0 ) + "|" + N( GmcMath.Num( a, 3, 0 ) ) + "|" + N( Math.Floor( GmcApi.State.Now * 60 ) ) ) h = unchecked( ( h ^ c ) * 16777619 );
				h = unchecked( ( h ^ ( h >> 15 ) ) * 2246822519 );
				h ^= h >> 13;
				return R( lo + h / 4294967296.0 * ( hi - lo ) );
			}
			case 908:
			{
				// util.DistanceToLine( from, to, point ): distance, nearest point, distance along the line.
				var p = GmcMath.Vec( a, 0 ); var q = GmcMath.Vec( a, 1 ); var c = GmcMath.Vec( a, 2 );
				double dx = q.X - p.X, dy = q.Y - p.Y, dz = q.Z - p.Z;
				double len = Math.Sqrt( dx * dx + dy * dy + dz * dz );
				double at = len <= 0 ? 0 : Math.Max( 0, Math.Min( 1, ( ( c.X - p.X ) * dx + ( c.Y - p.Y ) * dy + ( c.Z - p.Z ) * dz ) / ( len * len ) ) );
				var near = new LuaVec( p.X + dx * at, p.Y + dy * at, p.Z + dz * at );
				double ex = c.X - near.X, ey = c.Y - near.Y, ez = c.Z - near.Z;
				return new object[] { Math.Sqrt( ex * ex + ey * ey + ez * ez ), near, at * len };
			}
			case 909:
			{
				// util.IntersectRayWithPlane( origin, direction, point on plane, normal ): the point, or nil.
				var o = GmcMath.Vec( a, 0 ); var d = GmcMath.Vec( a, 1 ); var p = GmcMath.Vec( a, 2 ); var n = GmcMath.Vec( a, 3 );
				double down = d.X * n.X + d.Y * n.Y + d.Z * n.Z;
				if ( Math.Abs( down ) < 1e-9 ) return R( null );
				double t = ( ( p.X - o.X ) * n.X + ( p.Y - o.Y ) * n.Y + ( p.Z - o.Z ) * n.Z ) / down;
				return R( t < 0 ? null : new LuaVec( o.X + d.X * t, o.Y + d.Y * t, o.Z + d.Z * t ) );
			}
			case 910: return RayBox( a );
			case 911:
			{
				try { return R( new GmcKeyValuesReader( Str( a, 0 ), LuaOps.Truthy( LuaOps.At( a, 1 ) ), LuaOps.Truthy( LuaOps.At( a, 2 ) ) ).Root() ); }
				catch ( LuaError ) { return R( null ); }
			}
			case 912: return R( new LuaTable() );
			case 913:
			{
				// util.PixelVisible( pos, radius, handle ): all or nothing, by a trace from the camera.
				var cam = Game.ActiveScene?.Camera;
				if ( cam is null ) return R( 0.0 );
				var to = V3( GmcMath.Vec( a, 0 ) );
				if ( Vector3.Dot( ( to - cam.WorldPosition ).Normal, cam.WorldRotation.Forward ) <= 0f ) return R( 0.0 );
				var r = GmcCalls.WorldHit( cam.WorldPosition, to );
				return R( r.Hit && ( r.HitPosition - to ).Length > Math.Max( 1.0, GmcMath.Num( a, 1, 0 ) ) ? 0.0 : 1.0 );
			}
			case 914: return R( Packed + Str( a, 0 ) );
			case 915:
			{
				var data = Str( a, 0 );
				return R( data.StartsWith( Packed, GmcK.Exact ) ? data.Substring( Packed.Length ) : null );
			}
			case 916:
			{
				var plain = Str( a, 0 );
				var bytes = new byte[plain.Length];
				for ( int i = 0; i < bytes.Length; i++ ) bytes[i] = (byte)plain[i];
				return R( Convert.ToBase64String( bytes ) );
			}
			case 917:
			{
				byte[] bytes;
				try { bytes = Convert.FromBase64String( Str( a, 0 ).Trim() ); } catch ( FormatException ) { return R( null ); }
				var sb = new System.Text.StringBuilder( bytes.Length );
				for ( int i = 0; i < bytes.Length; i++ ) sb.Append( (char)bytes[i] );
				return R( sb.ToString() );
			}
			case 920:
			{
				int i = (int)GmcMath.Num( a, 0, 0 );
				var names = GmcWeapons.State.AmmoNames;
				return R( i >= 1 && i <= names.Count ? names[i - 1] : null );
			}
			case 921: return R( GmcWeapons.State.AmmoIds.TryGetValue( Str( a, 0 ).ToLowerInvariant(), out var ammo ) ? (double)ammo : -1.0 );
			case 922: GmcWeapons.AmmoId( ( LuaOps.At( a, 0 ) as LuaTable )?.RawGetStr( "name" ) as string ); return LuaOps.Empty;
		}
		throw new LuaError( "unknown util function " + id );
	}

	/// <summary>util.IntersectRayWithOBB( start, delta, origin, angles, mins, maxs ): hit position, normal, fraction; nothing on a miss.</summary>
	static object[] RayBox( object[] a )
	{
		var from = GmcMath.Vec( a, 0 ); var delta = GmcMath.Vec( a, 1 ); var origin = GmcMath.Vec( a, 2 );
		var ang = GmcMath.Ang( a, 3 ); var mins = GmcMath.Vec( a, 4 ); var maxs = GmcMath.Vec( a, 5 );
		GmcMath.Forward( ang, out var fx, out var fy, out var fz );
		GmcMath.Right( ang, out var rx, out var ry, out var rz );
		GmcMath.Up( ang, out var ux, out var uy, out var uz );
		// The box's own axes: forward, left, up.
		double[] ax = { fx, -rx, ux }, ay = { fy, -ry, uy }, az = { fz, -rz, uz };
		double[] lo = { mins.X, mins.Y, mins.Z }, hi = { maxs.X, maxs.Y, maxs.Z };
		double ox = from.X - origin.X, oy = from.Y - origin.Y, oz = from.Z - origin.Z;
		double enter = 0, leave = 1, sign = 0;
		int side = -1;
		for ( int i = 0; i < 3; i++ )
		{
			double s = ox * ax[i] + oy * ay[i] + oz * az[i];
			double d = delta.X * ax[i] + delta.Y * ay[i] + delta.Z * az[i];
			if ( Math.Abs( d ) < 1e-12 )
			{
				if ( s < lo[i] || s > hi[i] ) return LuaOps.Empty;
				continue;
			}
			double t0 = ( lo[i] - s ) / d, t1 = ( hi[i] - s ) / d, face = -1;
			if ( t0 > t1 ) { double swap = t0; t0 = t1; t1 = swap; face = 1; }
			if ( t0 > enter ) { enter = t0; side = i; sign = face; }
			if ( t1 < leave ) leave = t1;
			if ( enter > leave ) return LuaOps.Empty;
		}
		var hit = new LuaVec( from.X + delta.X * enter, from.Y + delta.Y * enter, from.Z + delta.Z * enter );
		var normal = side < 0 ? new LuaVec( 0, 0, 0 ) : new LuaVec( ax[side] * sign + 0.0, ay[side] * sign + 0.0, az[side] * sign + 0.0 );      // + 0.0: no "-0"
		return new object[] { hit, normal, enter };
	}
}
