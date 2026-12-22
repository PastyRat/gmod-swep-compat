//
// GMod's Vector, Angle and Color for translated Lua.
//
// Vector and Angle are MUTABLE userdata (v:Normalize() and v.x = 1 change the object in place),
// so they are classes, never boxed System.Numerics values. Color is a plain table with a shared
// metatable, like in GMod. Operators come from the metatables; methods from the tables below.
//

public sealed class LuaVec : LuaUserdata
{
	public double X, Y, Z;
	public LuaVec( double x, double y, double z ) { X = x; Y = y; Z = z; Meta = GmcApi.VecMeta; }
	public override string TypeName => "Vector";
	public LuaVec Copy() => new LuaVec( X, Y, Z );
}

public sealed class LuaAng : LuaUserdata
{
	public double P, Y, R;
	public LuaAng( double p, double y, double r ) { P = p; Y = y; R = r; Meta = GmcApi.AngMeta; }
	public override string TypeName => "Angle";
	public LuaAng Copy() => new LuaAng( P, Y, R );
}

/// <summary>A native (C#) function callable from Lua: one class, dispatching on Id in GmcApi.</summary>
public sealed class GmcNative : LuaFunction
{
	public readonly int Id;
	public readonly string FnName;
	public readonly LuaEnv Env;

	public GmcNative( LuaEnv env, int id, string name ) { Env = env; Id = id; FnName = name; }

	public override string Name => FnName;

	// isstring, isnumber, isbool, isfunction and istable without the trip through Dispatch (10-20 us): Lua code that
	// walks tables calls them for every field. The ids are literals on purpose (see LuaBuiltin); they match GmcApi's.
	public override object Invoke1( object a )
	{
		if ( Id < 105 || Id > 109 ) return InvokeN( new object[] { a } );
		LuaOps.S.Multi = null;
		bool yes = Id == 109 ? a is LuaTable : Id == 105 ? a is string : Id == 106 ? a is double : Id == 107 ? a is bool : a is LuaFunction;
		return yes ? LuaOps.True : LuaOps.False;
	}

	public override object InvokeN( object[] args ) => LuaOps.Ret( GmcApi.Dispatch( this, args ) );
}

public static class GmcMath
{
	public static double Num( object[] a, int i, double def = 0 )
	{
		var v = LuaOps.At( a, i );
		if ( v is double d ) return d;
		if ( LuaOps.ToNumberObj( v ) is double p ) return p;
		return def;
	}

	public static LuaVec Vec( object[] a, int i )
	{
		if ( LuaOps.At( a, i ) is LuaVec v ) return v;
		throw new LuaError( "bad argument #" + ( i + 1 ) + " (Vector expected, got " + LuaOps.TypeName( LuaOps.At( a, i ) ) + ")" );
	}

	public static LuaAng Ang( object[] a, int i )
	{
		if ( LuaOps.At( a, i ) is LuaAng v ) return v;
		throw new LuaError( "bad argument #" + ( i + 1 ) + " (Angle expected, got " + LuaOps.TypeName( LuaOps.At( a, i ) ) + ")" );
	}

	public static string F( double d ) => d.ToString( "0.000000", System.Globalization.CultureInfo.InvariantCulture );

	const double Deg = 0.017453292519943295;

	public static void Forward( LuaAng a, out double x, out double y, out double z )
	{
		double p = a.P * Deg, w = a.Y * Deg;
		x = Math.Cos( p ) * Math.Cos( w );
		y = Math.Cos( p ) * Math.Sin( w );
		z = -Math.Sin( p );
	}

	public static void Right( LuaAng a, out double x, out double y, out double z )
	{
		double p = a.P * Deg, w = a.Y * Deg, r = a.R * Deg;
		double sp = Math.Sin( p ), cp = Math.Cos( p ), sy = Math.Sin( w ), cy = Math.Cos( w ), sr = Math.Sin( r ), cr = Math.Cos( r );
		x = -sr * sp * cy + cr * sy;
		y = -sr * sp * sy - cr * cy;
		z = -sr * cp;
	}

	public static void Up( LuaAng a, out double x, out double y, out double z )
	{
		double p = a.P * Deg, w = a.Y * Deg, r = a.R * Deg;
		double sp = Math.Sin( p ), cp = Math.Cos( p ), sy = Math.Sin( w ), cy = Math.Cos( w ), sr = Math.Sin( r ), cr = Math.Cos( r );
		x = cr * sp * cy + sr * sy;
		y = cr * sp * sy - sr * cy;
		z = cr * cp;
	}

	public static double NormAngle( double a )
	{
		a %= 360;
		if ( a > 180 ) a -= 360;
		else if ( a < -180 ) a += 360;
		return a;
	}

	/// <summary>The angle a direction points at (roll 0).</summary>
	public static LuaAng AngleOf( double x, double y, double z )
	{
		double yaw, pitch;
		if ( y == 0 && x == 0 )
		{
			yaw = 0;
			pitch = z > 0 ? 270 : 90;
		}
		else
		{
			yaw = Math.Atan2( y, x ) / Deg;
			if ( yaw < 0 ) yaw += 360;
			pitch = Math.Atan2( -z, Math.Sqrt( x * x + y * y ) ) / Deg;
			if ( pitch < 0 ) pitch += 360;
		}
		return new LuaAng( pitch, yaw, 0 );
	}

	public static LuaTable NewColor( double r, double g, double b, double a )
	{
		var t = new LuaTable();
		t.RawSet( "r", r );
		t.RawSet( "g", g );
		t.RawSet( "b", b );
		t.RawSet( "a", a );
		t.Meta = GmcApi.ColorMeta;
		return t;
	}

	public static double ParseAt( string[] p, int i ) =>
		i < p.Length && double.TryParse( p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d ) ? d : 0;

	public static double LerpDeg( double p, double q, double t ) => p + NormAngle( q - p ) * t;

	public static double RandIn( double lo, double hi ) => lo + LuaOps.S.Random.NextDouble() * ( hi - lo );

	public static LuaTable ArrayTable( double a, double b, double c, double d )
	{
		var t = new LuaTable();
		t.RawSet( 1.0, a );
		t.RawSet( 2.0, b );
		t.RawSet( 3.0, c );
		t.RawSet( 4.0, d );
		return t;
	}

	/// <summary>Rotates a vector around a unit axis (Rodrigues' formula).</summary>
	public static void RotAxis( double kx, double ky, double kz, double c, double s, ref double vx, ref double vy, ref double vz )
	{
		double d = kx * vx + ky * vy + kz * vz;
		double cx = ky * vz - kz * vy, cy = kz * vx - kx * vz, cz = kx * vy - ky * vx;
		double nx = vx * c + cx * s + kx * d * ( 1 - c ), ny = vy * c + cy * s + ky * d * ( 1 - c ), nz = vz * c + cz * s + kz * d * ( 1 - c );
		vx = nx; vy = ny; vz = nz;
	}
}

