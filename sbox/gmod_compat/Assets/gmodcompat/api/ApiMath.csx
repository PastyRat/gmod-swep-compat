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
	public LuaVec( double x, double y, double z ) { X = x; Y = y; Z = z; Direct = true; Meta = GmcApi.VecMeta; }
	public override string TypeName => "Vector";
	public override object Field( object key )
	{
		if ( key is string s )
			return s == "x" ? LuaOps.Num( X ) : s == "y" ? LuaOps.Num( Y ) : s == "z" ? LuaOps.Num( Z ) : GmcApi.VecMethods.RawGetStr( s );
		return key is not double d ? null : d == 1 ? LuaOps.Num( X ) : d == 2 ? LuaOps.Num( Y ) : d == 3 ? LuaOps.Num( Z ) : null;
	}
	public override void SetField( object key, object value )
	{
		double v = value is double n ? n : GmcMath.Num( new object[] { value }, 0 );
		if ( key is string s ? s == "x" : key is double d1 && d1 == 1 ) X = v;
		else if ( key is string s2 ? s2 == "y" : key is double d2 && d2 == 2 ) Y = v;
		else if ( key is string s3 ? s3 == "z" : key is double d3 && d3 == 3 ) Z = v;
		else throw new LuaError( "attempt to set an unknown key on a Vector" );
	}
	public LuaVec Copy() => new LuaVec( X, Y, Z );
}

public sealed class LuaAng : LuaUserdata
{
	public double P, Y, R;
	public LuaAng( double p, double y, double r ) { P = p; Y = y; R = r; Direct = true; Meta = GmcApi.AngMeta; }
	public override string TypeName => "Angle";
	static int Part( object key )
	{
		if ( key is double d ) return d == 1 ? 1 : d == 2 ? 2 : d == 3 ? 3 : 0;
		if ( key is not string s ) return 0;
		if ( s == "p" || s == "pitch" || s == "x" ) return 1;
		if ( s == "y" || s == "yaw" ) return 2;
		return s == "r" || s == "roll" || s == "z" ? 3 : 0;
	}
	public override object Field( object key )
	{
		int part = Part( key );
		if ( part > 0 ) return LuaOps.Num( part == 1 ? P : part == 2 ? Y : R );
		return key is string s ? GmcApi.AngMethods.RawGetStr( s ) : null;
	}
	public override void SetField( object key, object value )
	{
		double v = value is double n ? n : GmcMath.Num( new object[] { value }, 0 );
		int part = Part( key );
		if ( part == 1 ) P = v; else if ( part == 2 ) Y = v; else if ( part == 3 ) R = v;
		else throw new LuaError( "attempt to set an unknown key on an Angle" );
	}
	public LuaAng Copy() => new LuaAng( P, Y, R );
}

/// <summary>
/// type() and the is*() functions. GMod defines them in Lua on top of the engine's type(); called for almost every
/// value addons touch, that costs several times as much for the same answer.
/// </summary>
public sealed class GmcTypeFn : LuaFunction
{
	readonly string _name, _want;
	public GmcTypeFn( string name, string want ) { _name = name; _want = want; }
	public override string Name => _name;
	public override object Invoke0() => Invoke1( null );
	public override object InvokeN( object[] args ) => Invoke1( args.Length > 0 ? args[0] : null );
	public override object Invoke2( object a, object b ) => Invoke1( a );
	public override object Invoke3( object a, object b, object c ) => Invoke1( a );
	public override object Invoke1( object a )
	{
		LuaOps.S.Multi = null;
		if ( _want is null ) return GmcApi.TypeNameOf( a );
		if ( _want == "entity" ) return a is LuaEntity ? LuaOps.True : LuaOps.False;
		return GmcApi.TypeNameOf( a ) == _want ? LuaOps.True : LuaOps.False;
	}

	/// <summary>Run after GMod's includes/util.lua, which put its own versions in place.</summary>
	public static void Install( LuaEnv env )
	{
		var g = env.G;
		g.RawSet( "type", new GmcTypeFn( "type", null ) );
		g.RawSet( "isstring", new GmcTypeFn( "isstring", "string" ) );
		g.RawSet( "isnumber", new GmcTypeFn( "isnumber", "number" ) );
		g.RawSet( "istable", new GmcTypeFn( "istable", "table" ) );
		g.RawSet( "isfunction", new GmcTypeFn( "isfunction", "function" ) );
		g.RawSet( "isbool", new GmcTypeFn( "isbool", "boolean" ) );
		g.RawSet( "isangle", new GmcTypeFn( "isangle", "Angle" ) );
		g.RawSet( "isvector", new GmcTypeFn( "isvector", "Vector" ) );
		g.RawSet( "ismatrix", new GmcTypeFn( "ismatrix", "VMatrix" ) );
		var ent = new GmcTypeFn( "isentity", "entity" );
		g.RawSet( "isentity", ent );
		g.RawSet( "IsEntity", ent );
		if ( g.RawGetStr( "IsValid" ) is LuaFunction valid && valid is not GmcIsValidFn ) g.RawSet( "IsValid", new GmcIsValidFn( valid ) );
	}
}

/// <summary>hook.Run: straight back when no addon listens and the gamemode has no such function, which is most calls.</summary>
public sealed class GmcHookRun : LuaFunction
{
	readonly LuaEnv _env;
	readonly LuaTable _lib, _hooks;
	readonly LuaFunction _run;
	readonly object _call;

	GmcHookRun( LuaEnv env, LuaTable lib, LuaTable hooks, LuaFunction run ) { _env = env; _lib = lib; _hooks = hooks; _run = run; _call = lib.RawGetStr( "Call" ); }

	public override string Name => "hook.Run";

	/// <summary>Nobody listens to this hook, so calling it would do nothing.</summary>
	public bool Unheard( object name )
	{
		if ( name is not string s || _hooks.RawGetStr( s ) is not null || _lib.RawGetStr( "Call" ) != _call ) return false;
		var gamemode = _env.G.RawGetStr( "GAMEMODE" );
		if ( gamemode is not null && ( gamemode is not LuaTable gm || gm.Meta is not null || gm.RawGetStr( s ) is not null ) ) return false;
		LuaOps.S.Multi = LuaOps.Empty;
		return true;
	}

	public override object Invoke1( object a ) => Unheard( a ) ? null : _run.Invoke1( a );
	public override object Invoke2( object a, object b ) => Unheard( a ) ? null : _run.Invoke2( a, b );
	public override object Invoke3( object a, object b, object c ) => Unheard( a ) ? null : _run.Invoke3( a, b, c );
	public override object InvokeN( object[] args ) => args.Length > 0 && Unheard( args[0] ) ? null : _run.InvokeN( args );

	/// <summary>Run after GMod's includes/modules/hook.lua.</summary>
	public static void Install( LuaEnv env )
	{
		if ( env.G.RawGetStr( "hook" ) is not LuaTable lib || lib.RawGetStr( "Run" ) is not LuaFunction run || run is GmcHookRun ) return;
		if ( LuaOps.Call0( lib.RawGetStr( "GetTable" ) ) is LuaTable hooks ) lib.RawSet( "Run", new GmcHookRun( env, lib, hooks, run ) );
	}
}

/// <summary>A native (C#) function callable from Lua: one class, dispatching on Id in GmcApi.</summary>
public sealed class GmcNative : LuaFunction
{
	public readonly int Id;
	public readonly string FnName;
	public readonly LuaEnv Env;

	/// <summary>Its case in GmcFast, or 0.</summary>
	readonly int _fast;

	public GmcNative( LuaEnv env, int id, string name ) { Env = env; Id = id; FnName = name; _fast = GmcFast.KindOf( id, name ); }

	public override string Name => FnName;

	// isstring, isnumber, isbool, isfunction and istable without the trip through Dispatch (10-20 us): Lua code that
	// walks tables calls them for every field. The ids are literals on purpose (see LuaBuiltin); they match GmcApi's.
	public override object Invoke0()
	{
		if ( _fast > 0 )
		{
			var r = GmcFast.None( this, _fast );
			if ( r != GmcFast.Ask ) return r;
		}
		return InvokeN( LuaOps.Empty );
	}

	public override object Invoke2( object a, object b )
	{
		if ( _fast > 0 )
		{
			var r = GmcFast.Two( _fast, a, b );
			if ( r != GmcFast.Ask ) return r;
		}
		return InvokeN( new object[] { a, b } );
	}

	public override object Invoke3( object a, object b, object c )
	{
		if ( _fast > 0 )
		{
			var r = GmcFast.Three( _fast, a, b, c );
			if ( r != GmcFast.Ask ) return r;
		}
		return InvokeN( new object[] { a, b, c } );
	}

	public override object Invoke1( object a )
	{
		if ( _fast > 0 )
		{
			var r = GmcFast.One( this, _fast, a );
			if ( r != GmcFast.Ask ) return r;
		}
		if ( Id < 105 || Id > 109 ) return InvokeN( new object[] { a } );
		LuaOps.S.Multi = null;
		bool yes = Id == 109 ? a is LuaTable : Id == 105 ? a is string : Id == 106 ? a is double : Id == 107 ? a is bool : a is LuaFunction;
		return yes ? LuaOps.True : LuaOps.False;
	}

	public override object InvokeN( object[] args )
	{
		if ( ++GmcApi.State.Calls >= 50000 ) GmcApi.Watch();
		return LuaOps.Ret( GmcApi.Dispatch( this, args ) );
	}
}

/// <summary>
/// The engine functions weapon code calls hundreds of times a frame, straight from the call: no argument or result arrays,
/// no walk through the Dispatch methods. Each does exactly what its normal version does; whatever is out of the ordinary
/// (another type, a missing entity, a view model) answers Ask, and the normal version runs. Kinds are the functions' ids,
/// or 2000 and up where several names share one id. Literals: see "What keeps a method slow" in CLAUDE.md.
/// </summary>
public static class GmcFast
{
	public static readonly object Ask = new LuaCell( null );
	static readonly GmcFastState S = new GmcFastState();

	public static int KindOf( int id, string name )
	{
		// On models Lua places itself, and on view models.
		if ( name == "LookupBone" ) return 2030;
		if ( name == "GetBoneMatrix" ) return 2031;
		if ( name == "SetupBones" ) return 2032;
		if ( name == "DrawModel" ) return 2033;
		if ( name == "SetPos" || name == "SetRenderOrigin" ) return 2034;
		if ( id != 1203 && ( name == "SetAngles" || name == "SetRenderAngles" ) ) return 2035;
		if ( id >= 1200 )
		{
			if ( name == "RealFrameTime" ) return 117;
			if ( name == "GetAbsVelocity" ) return 225;
			if ( name == "ManipulateBoneScale" && id == 1211 ) return 2010;
			if ( name == "SetSubMaterial" && id == 1211 ) return 2011;
			if ( id == 1200 ) return name == "Matrix" ? 2027 : name == "EyeAngles" ? 2028 : name == "EyePos" ? 2029 : 0;
			if ( id != 1203 ) return 0;
			if ( name == "Translate" ) return 2024;
			if ( name == "Mul" ) return 2025;
			if ( name == "Invert" || name == "InvertTR" ) return 2026;
			return name == "GetTranslation" ? 2020 : name == "SetTranslation" ? 2021 : name == "GetAngles" ? 2022 : name == "SetAngles" ? 2023 : 0;
		}
		if ( id == 968 || id == 969 ) return 2012;      // ManipulateBonePosition, ManipulateBoneAngles
		if ( id == 55 && name == "__div" ) return 0;
		if ( id >= 4 && id <= 6 || id == 11 || id == 1 || id == 26 || id == 28 || id == 50 || id == 53 || id == 54 || id == 55 || id >= 58 && id <= 60 || id == 69 ) return id;
		if ( id == 114 || id == 117 || id == 127 || id >= 182 && id <= 184 ) return id;
		if ( id == 204 || id == 217 || id == 219 || id == 220 || id == 223 || id == 225 || id == 226 || id == 236 || id == 306 ) return id;
		if ( id == 600 || id == 601 || id == 602 || id == 609 || id == 610 || id == 658 || id >= 659 && id <= 661 || id == 666 || id == 667 || id == 673 || id == 679 || id == 689 || id == 694 ) return id;
		return id == 802 ? id : 0;
	}

	/// <summary>One result.</summary>
	static object R( object v ) { LuaOps.S.Multi = null; return v; }
	/// <summary>No result.</summary>
	static object Done() { LuaOps.S.Multi = LuaOps.Empty; return null; }

	/// <summary>The watch for loops that never end counts these calls too.</summary>
	static void Count() { if ( ++GmcApi.State.Calls >= 50000 ) GmcApi.Watch(); }

	public static Player PlayerOf( LuaEntity e )
	{
		var p = e.PlayerComp;
		if ( p is not null && p.IsValid() ) return p;
		p = e.Go.Components.Get<Player>();
		e.PlayerComp = p;
		return p;
	}

	public static PlayerInventory InventoryOf( LuaEntity e )
	{
		var i = e.Inventory;
		if ( i is not null && i.IsValid() ) return i;
		i = e.Go.Components.Get<PlayerInventory>();
		e.Inventory = i;
		return i;
	}

	public static object None( GmcNative f, int kind )
	{
		Count();
		if ( kind == 114 ) return R( GmcApi.State.Now );
		if ( kind == 117 ) return R( GmcApi.State.Delta );
		if ( kind == 127 ) return R( Math.Floor( GmcApi.State.Now * 60 ) );
		if ( kind == 2027 ) return R( new LuaMatrix() );
		if ( kind == 2028 ) { var turn = GmcRender.Current().Rot; var an = turn.Angles(); return R( new LuaAng( an.pitch, an.yaw, an.roll ) ); }
		if ( kind == 2029 ) { var eye = GmcRender.Current().Pos; return R( new LuaVec( eye.x, eye.y, eye.z ) ); }
		if ( kind == 306 )
		{
			var me = S.Me;
			if ( me is not null && me.Alive && S.MeAt == Time.Now ) return R( me );
			var got = LuaOps.At( GmcApi.Dispatch( f, LuaOps.Empty ), 0 );
			S.Me = got as LuaEntity; S.MeAt = Time.Now;
			return R( got );
		}
		return Ask;
	}

	public static object One( GmcNative f, int kind, object a )
	{
		Count();
		if ( a is LuaEntity e )
		{
			if ( e.VmOwner is not null ) return kind == 204 || kind == 689 ? ViewValid( e ) : kind == 2032 ? Done() : Ask;
			var cs = e.Cs;
			if ( cs is not null )
			{
				if ( kind == 204 ) return R( e.Removed ? LuaOps.False : LuaOps.True );
				if ( kind == 2033 ) GmcModels.Draw( cs );
				return kind == 2032 || kind == 2033 ? Done() : Ask;
			}
			if ( kind >= 600 && kind < 650 ) return Weapon( e, kind );
			if ( kind == 802 ) return R( GmcPhys.DtGet( e, f.FnName ) );
			return kind >= 650 && kind < 700 ? OfPlayer( f, e, kind ) : Entity( e, kind );
		}
		if ( a is LuaTable t && kind >= 182 && kind <= 184 ) return Number( t, kind );
		if ( a is LuaAng g )
		{
			double x, y, z;
			if ( kind == 58 ) GmcMath.Forward( g, out x, out y, out z );
			else if ( kind == 59 ) GmcMath.Right( g, out x, out y, out z );
			else if ( kind == 60 ) GmcMath.Up( g, out x, out y, out z );
			else return kind == 50 ? R( g.Copy() ) : Ask;
			return R( new LuaVec( x, y, z ) );
		}
		if ( a is LuaVec v )
		{
			if ( kind == 11 ) return R( Math.Sqrt( v.X * v.X + v.Y * v.Y + v.Z * v.Z ) );
			return kind == 1 ? R( v.Copy() ) : Ask;
		}
		if ( a is not LuaMatrix m ) return Ask;
		if ( kind == 2022 ) return R( GmcRender.AnglesOf( m ) );
		if ( kind == 2026 )
		{
			var back = GmcRender.Inverse( m );
			if ( back is not null ) GmcRender.Become( m, back );
			return R( back is not null ? LuaOps.True : LuaOps.False );
		}
		if ( kind != 2020 ) return Ask;
		var at = m.T;
		return R( new LuaVec( at.x, at.y, at.z ) );
	}

	/// <summary>A convar's value as a number; its text is only read once.</summary>
	static object Number( LuaTable cv, int kind )
	{
		if ( cv.RawGetStr( "_v" ) is not string text ) return Ask;
		var boxed = Parsed( text );
		if ( kind == 183 ) return R( boxed );
		double n = (double)boxed;
		return R( kind == 182 ? Math.Truncate( n ) : n != 0 ? LuaOps.True : LuaOps.False );
	}

	public static double ConVar( LuaTable cv ) => cv.RawGetStr( "_v" ) is string text ? (double)Parsed( text ) : 0;

	static object Parsed( string text )
	{
		Dictionary<string, object> known = S.Numbers;
		if ( !known.TryGetValue( text, out var boxed ) )
		{
			boxed = LuaOps.ParseNumber( text ) ?? LuaOps.Zero;
			if ( known.Count > 2000 ) known.Clear();
			known[text] = boxed;
		}
		return boxed;
	}

	static object Entity( LuaEntity e, int kind )
	{
		if ( kind == 204 ) return R( e.Alive ? LuaOps.True : LuaOps.False );
		if ( kind == 219 ) return R( e.IsPlayerEnt && e.Alive ? LuaOps.True : LuaOps.False );
		if ( kind == 217 ) return R( e.Fields.RawGetStr( "_owner" ) ?? GmcWorld.State.Null );
		if ( kind == 220 ) return e.IsPlayerEnt ? R( LuaOps.False ) : Ask;
		if ( !e.Alive ) return Ask;
		if ( kind == 223 ) return R( e.Fields );
		if ( kind == 236 && e.IsPlayerEnt )
		{
			var walk = PlayerOf( e )?.Controller;
			return walk is not null && walk.IsValid() ? R( walk.IsOnGround ? LuaOps.True : LuaOps.False ) : Ask;
		}
		if ( kind == 226 ) { var stands = e.Go.WorldPosition; return R( new LuaVec( stands.x, stands.y, (double)( stands.z + 64f ) ) ); }
		if ( kind != 225 ) return Ask;
		var b = e.Body;
		if ( b is null || !b.IsValid() ) { b = e.Go.Components.Get<Rigidbody>(); e.Body = b; }
		if ( b is null ) return R( new LuaVec( 0, 0, 0 ) );
		var v = b.Velocity;
		return R( new LuaVec( v.x, v.y, v.z ) );
	}

	static object Weapon( LuaEntity e, int kind )
	{
		var s = e.Swep;
		if ( s is null ) return Ask;
		if ( kind == 600 )
		{
			// The owner's entity is kept with the weapon; GmcWeapons.OwnerGo still says who it is.
			var go = GmcWeapons.OwnerGo( s );
			if ( go is null ) return R( GmcWorld.State.Null );
			var held = s.OwnerEnt;
			if ( held is null || held.Go != go || held.Removed ) { held = GmcWorld.Wrap( go ); s.OwnerEnt = held; }
			return R( held );
		}
		return R( kind == 601 ? s.Clip1 : kind == 602 ? s.Clip2 : kind == 609 ? s.Next1 : s.Next2 );
	}

	static object OfPlayer( GmcNative f, LuaEntity e, int kind )
	{
		if ( kind == 679 ) return R( LuaOps.True );
		if ( !e.IsPlayerEnt || !e.Alive ) return Ask;
		var p = PlayerOf( e );
		if ( kind == 694 ) return R( GmcInput.Down( p, "Run" ) ? LuaOps.True : LuaOps.False );
		if ( kind == 666 ) return R( GmcInput.Down( p, "Duck" ) ? LuaOps.True : LuaOps.False );
		if ( kind == 667 ) return R( GmcWeapons.ViewModelOf( f.Env, e, 0 ) );
		if ( p is null ) return Ask;
		if ( kind == 673 )
		{
			var eye = p.EyeTransform;
			var r = eye.Rotation;
			var an = r.Angles();
			return R( new LuaAng( an.pitch, an.yaw, an.roll ) );
		}
		if ( kind != 658 ) return Ask;
		var w = GmcWeapons.HeldIn( InventoryOf( e ) );
		if ( w is null ) return R( GmcWorld.State.Null );
		if ( GmcWeapons.State.Client && GmcWeapons.State.Insts.TryGetValue( w.GameObject.Id, out var s ) && s.Client is not null ) return R( s.Client );
		return R( GmcWorld.Wrap( w.GameObject ) );
	}

	static object ViewValid( LuaEntity vm )
	{
		var i = GmcWeapons.InstOfView( vm );
		return R( i is not null && ( GmcSwep.RemoteHeld( i ) || i.Vm is not null && i.Vm.IsValid() ) ? LuaOps.True : LuaOps.False );
	}

	public static object Two( int kind, object a, object b )
	{
		Count();
		if ( kind >= 659 && kind <= 661 ) return Key( kind, a, b );
		if ( kind >= 2030 ) return OfModel( kind, a, b );
		if ( a is LuaVec v )
		{
			if ( b is LuaVec w )
			{
				if ( kind == 4 ) return R( new LuaVec( v.X + w.X, v.Y + w.Y, v.Z + w.Z ) );
				if ( kind == 5 ) return R( new LuaVec( v.X - w.X, v.Y - w.Y, v.Z - w.Z ) );
				if ( kind == 26 ) { double wx = w.X, wy = w.Y, wz = w.Z; v.X += wx; v.Y += wy; v.Z += wz; return Done(); }
				return Ask;
			}
			if ( b is not double n ) return Ask;
			if ( kind == 6 ) return R( new LuaVec( v.X * n, v.Y * n, v.Z * n ) );
			if ( kind == 28 ) { v.X *= n; v.Y *= n; v.Z *= n; return Done(); }
			return Ask;
		}
		if ( a is LuaAng g )
		{
			if ( b is LuaAng h )
			{
				if ( kind == 53 ) return R( new LuaAng( g.P + h.P, g.Y + h.Y, g.R + h.R ) );
				return kind == 54 ? R( new LuaAng( g.P - h.P, g.Y - h.Y, g.R - h.R ) ) : Ask;
			}
			return kind == 55 && b is double by ? R( new LuaAng( g.P * by, g.Y * by, g.R * by ) ) : Ask;
		}
		if ( kind == 6 && a is double f && b is LuaVec o ) return R( new LuaVec( o.X * f, o.Y * f, o.Z * f ) );
		if ( kind == 2023 && a is LuaMatrix t && b is LuaAng g2 ) { GmcRender.Turn( t, g2 ); return Done(); }
		if ( a is LuaMatrix o1 && kind == 2025 && b is LuaMatrix o2 ) { GmcRender.Become( o1, GmcRender.Mul( o1, o2 ) ); return Done(); }
		if ( a is LuaMatrix o3 && kind == 2024 && b is LuaVec by3 ) { o3.T = o3.Point( new Vector3( (float)by3.X, (float)by3.Y, (float)by3.Z ) ); return Done(); }
		if ( a is LuaMatrix m && kind == 2021 && b is LuaVec to ) { m.T = new Vector3( (float)to.X, (float)to.Y, (float)to.Z ); return Done(); }
		return Ask;
	}

	static object OfModel( int kind, object a, object b )
	{
		if ( a is not LuaEntity e ) return Ask;
		var c = e.Cs;
		if ( kind >= 2034 )
		{
			if ( c is null ) return Ask;
			if ( kind == 2034 ) { if ( b is LuaVec to ) c.Pos = new Vector3( (float)to.X, (float)to.Y, (float)to.Z ); }
			else if ( b is LuaAng turn ) c.Rot = Rotation.From( (float)turn.P, (float)turn.Y, (float)turn.R );
			return Done();
		}
		if ( c is null )
		{
			if ( e.VmOwner is null ) return Ask;
			var s = GmcWeapons.InstOfView( e );
			if ( s?.Ent is null ) return Ask;
			c = GmcModels.ViewOf( s );
		}
		if ( kind == 2030 ) return b is string name ? R( GmcModels.FindBone( c, name ) ) : Ask;
		return kind == 2031 && b is double bone ? R( GmcModels.BoneMatrix( c, bone ) ) : Ask;
	}

	static object Key( int kind, object a, object b )
	{
		if ( a is not LuaEntity e || b is not double key || !e.IsPlayerEnt || !e.Alive ) return Ask;
		var n = GmcWeapons.InputName( (int)key );
		if ( n is null ) return R( LuaOps.False );
		var p = PlayerOf( e );
		if ( kind == 661 ) return R( GmcInput.Released( p, n ) ? LuaOps.True : LuaOps.False );
		if ( kind == 660 ) return R( GmcInput.Pressed( p, n ) ? LuaOps.True : LuaOps.False );
		var st = GmcWeapons.State;
		return R( GmcInput.Down( p, n ) || st.ForceAttack1 && n == "attack1" || st.ForceAttack2 && n == "attack2" ? LuaOps.True : LuaOps.False );
	}

	public static object Three( int kind, object a, object b, object c )
	{
		Count();
		if ( kind == 1 || kind == 50 )
		{
			if ( a is not double x || b is not double y || c is not double z ) return Ask;
			return kind == 1 ? R( new LuaVec( x, y, z ) ) : R( new LuaAng( x, y, z ) );
		}
		if ( kind == 69 )
		{
			if ( a is not LuaAng g || b is not LuaVec axis || c is not double by ) return Ask;
			GmcMath.Rotate( g, axis, by );
			return Done();
		}
		if ( kind < 2010 || kind > 2012 || a is not LuaEntity vm || b is not double at ) return Ask;
		// Weapon bases put every bone back to zero each frame before they move a few: nothing to keep.
		if ( kind == 2012 ) return !vm.BonesMoved && vm.Cs is null && ( c is LuaVec p && p.X == 0 && p.Y == 0 && p.Z == 0 || c is LuaAng t && t.P == 0 && t.Y == 0 && t.R == 0 ) ? Done() : Ask;
		if ( vm.VmOwner is null ) return Ask;
		var s = GmcWeapons.InstOfView( vm );
		if ( s?.Ent is null ) return Ask;
		var cs = s.View ?? GmcModels.ViewOf( s );
		if ( kind == 2011 )
		{
			// Setting the material it already has, most often none.
			var had = cs.SubMats;
			if ( c is not null && c is not string ) return Ask;
			var name = c as string ?? "";
			return ( had.Count == 0 ? "" : had.TryGetValue( (int)at, out var was ) ? was : "" ) == name ? Done() : Ask;
		}
		if ( c is not LuaVec size ) return Ask;
		var bones = cs.BoneScale;
		if ( size.X == 1 && size.Y == 1 && size.Z == 1 ) { if ( bones.Count > 0 ) bones.Remove( (int)at ); }
		else bones[(int)at] = new Vector3( (float)size.X, (float)size.Y, (float)size.Z );
		return Done();
	}
}

public sealed class GmcFastState
{
	public LuaEntity Me;                                       // LocalPlayer(), for the rest of the frame
	public float MeAt = -1f;
	public readonly Dictionary<string, object> Numbers = new();   // convar texts as numbers
}

/// <summary>GMod's IsValid( object ), which is a few lines of Lua there: nil, false and things without an IsValid of their own aren't.</summary>
public sealed class GmcIsValidFn : LuaFunction
{
	readonly LuaFunction _inner;
	public GmcIsValidFn( LuaFunction inner ) { _inner = inner; }
	public override string Name => "IsValid";
	public override object Invoke0() => Invoke1( null );
	public override object InvokeN( object[] args ) => Invoke1( args.Length > 0 ? args[0] : null );
	public override object Invoke2( object a, object b ) => Invoke1( a );
	public override object Invoke3( object a, object b, object c ) => Invoke1( a );
	public override object Invoke1( object a )
	{
		if ( a is LuaUserdata || a is LuaTable )
		{
			if ( LuaOps.IndexStr( a, "IsValid" ) is LuaFunction f ) return f.Invoke1( a );
		}
		else if ( a is not null && !( a is false ) ) return _inner.Invoke1( a );
		else { LuaOps.S.Multi = null; return LuaOps.False; }
		return _inner.Invoke1( a );
	}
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

	/// <summary>ang:RotateAroundAxis: rotates the angle's basis around an axis (Rodrigues), then reads the angle back.</summary>
	public static void Rotate( LuaAng x, LuaVec ax, double deg )
	{
		double l = Math.Sqrt( ax.X * ax.X + ax.Y * ax.Y + ax.Z * ax.Z );
		if ( l == 0 ) return;
		double kx = ax.X / l, ky = ax.Y / l, kz = ax.Z / l, th = deg * 0.017453292519943295, c = Math.Cos( th ), s = Math.Sin( th );
		double p = x.P * 0.017453292519943295, w = x.Y * 0.017453292519943295, r = x.R * 0.017453292519943295;
		double sp = Math.Sin( p ), cp = Math.Cos( p ), sy = Math.Sin( w ), cy = Math.Cos( w ), sr = Math.Sin( r ), cr = Math.Cos( r );
		double fx = cp * cy, fy = cp * sy, fz = -sp;
		double rx = -sr * sp * cy + cr * sy, ry = -sr * sp * sy - cr * cy, rz = -sr * cp;
		double ux = cr * sp * cy + sr * sy, uy = cr * sp * sy - sr * cy, uz = cr * cp;
		RotAxis( kx, ky, kz, c, s, ref fx, ref fy, ref fz );
		RotAxis( kx, ky, kz, c, s, ref rx, ref ry, ref rz );
		RotAxis( kx, ky, kz, c, s, ref ux, ref uy, ref uz );
		var ang = AngleOf( fx, fy, fz );
		// Roll: compare the rotated up vector with the roll-0 up vector for this forward.
		Up( ang, out var u0x, out var u0y, out var u0z );
		double roll = Math.Atan2( rx * u0x + ry * u0y + rz * u0z, ux * u0x + uy * u0y + uz * u0z ) / 0.017453292519943295;
		x.P = NormAngle( ang.P ); x.Y = NormAngle( ang.Y ); x.R = NormAngle( -roll );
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
		i < p.Length && double.TryParse( p[i], GmcK.FloatStyle, System.Globalization.CultureInfo.InvariantCulture, out var d ) ? d : 0;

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

