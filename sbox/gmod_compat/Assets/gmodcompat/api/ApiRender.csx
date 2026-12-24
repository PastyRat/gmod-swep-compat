//
// Materials, render targets, matrices and the render and cam libraries (ids 1200-1299).
//
// There is no immediate drawing here: the engine draws models and pictures by itself. What Lua draws is written down
// instead. A render target keeps a description of its contents (GmcPic): a view of the world from RenderView or a copy of
// the screen, with drawings (GmcQuad) on top. A model drawn into the stencil collects the drawings that only show through
// it. GmcModels then shows both on the lens itself, with the gmc_lens shader.
//

/// <summary>Matrix(): three axes and a place. Forward is x, left y, up z, as in Source.</summary>
public sealed class LuaMatrix : LuaUserdata
{
	public Vector3 F = new Vector3( 1, 0, 0 ), L = new Vector3( 0, 1, 0 ), U = new Vector3( 0, 0, 1 ), T;
	public LuaMatrix() { Meta = GmcRender.MatrixMeta; }
	public override string TypeName => "VMatrix";
	public LuaMatrix Copy() => new LuaMatrix { F = F, L = L, U = U, T = T };
	public Vector3 Turn( Vector3 v ) => F * v.x + L * v.y + U * v.z;
	public Vector3 Point( Vector3 v ) => Turn( v ) + T;
}

/// <summary>One textured rectangle in a picture, in screen heights from its middle, y up.</summary>
public sealed class GmcQuad
{
	public string Tex = "";             // as in GmcMat.Tex; "" for a plain colour
	public bool Add, Edge, Beside;              // Edge: what is at its edge goes on outside it. Beside: it is known not to cover the middle
	public Color Color = Color.White;
	public double X, Y;                 // the middle
	public double Ax, Ay, Bx, By;       // its whole width (u) and height (v, down the texture)

	public GmcQuad Copy() => new GmcQuad { Tex = Tex, Add = Add, Edge = Edge, Beside = Beside, Color = Color, X = X, Y = Y, Ax = Ax, Ay = Ay, Bx = Bx, By = By };
}

/// <summary>What a render target shows.</summary>
public sealed class GmcPic
{
	public bool View;                   // the world, seen from the eye
	public double Fov = 60;             // of that view, top to bottom
	public double Dark;                 // 0 to 1: plain black over all of it
	public readonly List<GmcQuad> Quads = new();

	public void Reset() { View = false; Dark = 0; Quads.Clear(); }

	public void CopyFrom( GmcPic o )
	{
		if ( o == this ) return;
		View = o.View; Fov = o.Fov; Dark = o.Dark;
		Quads.Clear();
		foreach ( var q in o.Quads ) Quads.Add( q.Copy() );
	}
}

/// <summary>A cam.Start3D in force.</summary>
public sealed class GmcCam
{
	public Vector3 Pos;
	public Rotation Rot = Rotation.Identity;
	public double Fov = 90;             // left to right
	public double Aspect = 1.7778;
	public bool Flat;                   // cam.Start2D
}

/// <summary>A PushRenderTarget in force, and the HUD drawing it interrupted.</summary>
public sealed class GmcTarget
{
	public string Name;
	public List<GmcHudOp> WasOps;
	public double WasW, WasH;
}

public sealed class GmcRenderState
{
	public readonly Dictionary<string, GmcPic> Pics = new();                 // render target (lower case) -> contents
	public readonly Dictionary<string, Vector2> Sizes = new();
	public readonly Dictionary<string, LuaTable> Objects = new();            // materials and textures handed out, one per name and Lua state
	public readonly Dictionary<string, Texture> Baked = new();
	public readonly List<GmcTarget> Targets = new();
	public readonly List<GmcCam> Cams = new();
	public readonly GmcCam Eye = new();                                      // the player's own view
	public string Mat;                                                       // render.SetMaterial
	public string Override;                                                  // render.MaterialOverride
	public double Blend = 1;
	public bool Stencil;
	public int Compare = 8;                                                  // STENCIL_ALWAYS; 3 is STENCIL_EQUAL
	public GmcCs StencilModel;
	public double Frame;
}

public static class GmcRender
{
	public static readonly GmcRenderState State = new GmcRenderState();
	public static readonly LuaTable MatrixMeta = new LuaTable();
	public const string Screen = "_rt_fullframefb";

	static object[] R( object v ) => new object[] { v };
	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 V3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );
	static LuaAng A( Rotation r ) { var an = r.Angles(); return new LuaAng( an.pitch, an.yaw, an.roll ); }
	static Rotation Rot( LuaAng a ) => Rotation.From( (float)a.P, (float)a.Y, (float)a.R );
	static double N( object[] a, int i, double def = 0 ) => LuaOps.ToNumberObj( LuaOps.At( a, i ) ) is double d ? d : def;
	static void F( LuaTable t, LuaEnv env, string name, int id ) => t.RawSet( name, new GmcNative( env, id, name ) );

	static readonly string[] RenderNames = { "SetMaterial", "MaterialOverride", "SetBlend", "GetBlend", "SetColorModulation", "GetColorModulation", "PushRenderTarget", "PopRenderTarget", "SetRenderTarget", "GetRenderTarget",
		"RenderView", "Clear", "DrawScreenQuad", "DrawScreenQuadEx", "DrawQuad", "DrawQuadEasy", "UpdateScreenEffectTexture", "GetScreenEffectTexture", "GetPowerOfTwoTexture", "GetFullScreenDepthTexture",
		"CopyRenderTargetToTexture", "CopyTexture", "SetStencilEnable", "SetStencilCompareFunction", "SetStencilReferenceValue", "GetViewSetup", "GetDXLevel", "ReadPixel", "GetLightColor",
		"ComputeLighting", "GetToneMappingScaleLinear", "ComputePixelDiameterOfSphere", "GetFogMode", "SupportsPixelShaders_2_0", "SupportsVertexShaders_2_0", "GetHDREnabled", "ClearStencil" };
	static readonly string[] CamNames = { "Start3D", "End3D", "Start2D", "End2D", "Start", "End", "Start3D2D", "End3D2D" };
	static readonly string[] MatrixNames = { "GetTranslation", "SetTranslation", "GetAngles", "SetAngles", "GetForward", "GetRight", "GetUp", "SetForward", "SetRight", "SetUp", "GetScale", "SetScale",
		"Scale", "ScaleTranslation", "Translate", "Rotate", "Identity", "Zero", "Invert", "InvertTR", "GetInverse", "GetInverseTR", "IsIdentity", "IsZero", "IsRotationMatrix", "Set", "GetField", "SetField", "ToTable", "Unpack", "Mul" };
	static readonly string[] MatNames = { "SetFloat", "SetInt", "SetVector", "SetVector4D", "SetString", "SetTexture", "SetMatrix", "SetUndefined", "SetShader", "SetDynamicImage", "Recompute",
		"GetFloat", "GetInt", "GetVector", "GetVector4D", "GetVectorLinear", "GetString", "GetTexture", "GetMatrix", "GetShader", "GetKeyValues", "GetColor", "GetName", "Width", "Height", "IsError" };
	static readonly string[] TexNames = { "GetName", "Width", "Height", "GetMappingWidth", "GetMappingHeight", "IsError", "IsErrorTexture", "Download", "GetColor" };
	static readonly string[] Globals = { "Matrix", "CreateMaterial", "GetRenderTarget", "GetRenderTargetEx", "EyePos", "EyeAngles", "EyeVector", "MainEyePos", "MainEyeAngles" };

	public static void Install( LuaEnv env )
	{
		var g = env.G;
		// Nothing drawn before a reload is still meant.
		State.Pics.Clear(); State.Objects.Clear(); State.Targets.Clear(); State.Cams.Clear(); State.Baked.Clear(); State.StencilModel = null; State.Stencil = false; State.Blend = 1;
		foreach ( var n in Globals ) F( g, env, n, 1200 );
		var render = (LuaTable)g.RawGetStr( "render" );
		foreach ( var n in RenderNames ) F( render, env, n, 1201 );
		var cam = (LuaTable)g.RawGetStr( "cam" );
		foreach ( var n in CamNames ) F( cam, env, n, 1202 );
		var methods = new LuaTable();
		foreach ( var n in MatrixNames ) F( methods, env, n, 1203 );
		MatrixMeta.RawSet( "__index", methods );
		MatrixMeta.RawSet( "MetaName", "VMatrix" );
		F( GmcApi.VecMethods, env, "ToScreen", 1200 );
		F( MatrixMeta, env, "__mul", 1204 ); F( MatrixMeta, env, "__tostring", 1204 ); F( MatrixMeta, env, "__eq", 1204 );
	}

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		switch ( id )
		{
			case 1200: return GlobalFn( f, a );
			case 1201: return RenderFn( f, a );
			case 1202: return CamFn( f, a );
			case 1203: return MatrixFn( f, a );
			case 1204: return MatrixOp( f, a );
			case 1205: return MatFn( f, a );
			case 1206: return TexFn( f, a );
		}
		return LuaOps.Empty;
	}

	// ---- globals ---------------------------------------------------------------------------

	static object[] GlobalFn( GmcNative f, object[] a )
	{
		switch ( f.FnName )
		{
			case "Matrix": return R( LuaOps.At( a, 0 ) is LuaMatrix from ? from.Copy() : LuaOps.At( a, 0 ) is LuaTable rows ? FromRows( rows ) : new LuaMatrix() );
			case "CreateMaterial":
			{
				var name = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				var m = GmcDraw.Find( name );
				m.Shader = LuaOps.ToStringRaw( LuaOps.At( a, 1 ) );
				m.Tex = "";
				m.Tinted = false;
				if ( LuaOps.At( a, 2 ) is LuaTable t )
				{
					int pos = -1;
					while ( ( pos = t.NextPosition( pos ) ) >= 0 ) SetProp( m, LuaOps.ToStringRaw( t.KeyAt( pos ) ), t.ValueAt( pos ) );
				}
				return R( MaterialObject( f.Env, name ) );
			}
			case "GetRenderTarget": case "GetRenderTargetEx":
			{
				var name = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				var key = name.ToLowerInvariant();
				if ( !State.Pics.ContainsKey( key ) ) State.Pics[key] = new GmcPic();
				State.Sizes[key] = new Vector2( (float)Math.Max( 1, N( a, 1, 256 ) ), (float)Math.Max( 1, N( a, 2, 256 ) ) );
				return R( TextureObject( f.Env, name ) );
			}
			case "EyeAngles": case "MainEyeAngles": return R( A( f.FnName == "EyeAngles" ? Current().Rot : EyeNow().Rot ) );
			case "ToScreen":
			{
				bool front = Project( Current(), V3( GmcMath.Vec( a, 0 ) ), out var sx, out var sy );
				var t = new LuaTable();
				t.RawSet( "x", GmcDraw.ScreenW() / 2 + sx * GmcDraw.ScreenH() ); t.RawSet( "y", GmcDraw.ScreenH() / 2 - sy * GmcDraw.ScreenH() );
				t.RawSet( "visible", LuaOps.Bool( front && Math.Abs( sx ) < Aspect() / 2 && Math.Abs( sy ) < 0.5 ) );
				return R( t );
			}
			case "EyeVector": return R( V( Current().Rot.Forward ) );
		}
		return R( V( f.FnName == "EyePos" ? Current().Pos : EyeNow().Pos ) );
	}

	/// <summary>The player's view; brought up to date when nothing is being drawn.</summary>
	static GmcCam EyeNow()
	{
		if ( !GmcModels.State.Drawing )
			foreach ( var p in Game.ActiveScene.GetAllComponents<Player>() )
				if ( !p.IsProxy ) { State.Eye.Pos = p.EyeTransform.Position; State.Eye.Rot = p.EyeTransform.Rotation; break; }
		return State.Eye;
	}

	public static GmcCam Current()
	{
		for ( int i = State.Cams.Count - 1; i >= 0; i-- ) if ( !State.Cams[i].Flat ) return State.Cams[i];
		return EyeNow();
	}

	// ---- materials and textures --------------------------------------------------------------

	public static string PropKey( string k ) => k.StartsWith( "$" ) ? k.ToLowerInvariant() : "$" + k.ToLowerInvariant();

	static bool On( object v ) => v is bool b ? b : LuaOps.ToNumberObj( v ) is double d && d != 0;

	public static void SetProp( GmcMat m, string key, object v )
	{
		key = PropKey( key );
		if ( v is LuaVec vec ) v = vec.Copy();
		if ( v is LuaMatrix mx ) v = mx.Copy();
		if ( v is null ) m.Props.Remove( key ); else m.Props[key] = v;
		if ( key == "$basetexture" ) m.Tex = v is null ? "" : TexPath( TextureName( v ) );
		else if ( key == "$vertexcolor" ) m.Tinted = On( v );
		else if ( key == "$additive" ) m.Add = On( v );
	}

	/// <summary>"rt:name" for a render target, else the texture's file in the mount.</summary>
	static string TexPath( string name )
	{
		name = name.Replace( '\\', '/' ).ToLowerInvariant();
		if ( name == Screen || State.Pics.ContainsKey( name ) ) return "rt:" + name;
		if ( name.StartsWith( "materials/" ) ) name = name.Substring( 10 );
		if ( name.EndsWith( ".vtf" ) ) name = name.Substring( 0, name.Length - 4 );
		return "materials/" + name + ( name.EndsWith( ".png" ) || name.EndsWith( ".jpg" ) ? "" : ".vtf" );
	}

	static string TextureName( object v ) => ( v as LuaTable )?.RawGetStr( "\u0001tex" ) as string ?? LuaOps.ToStringRaw( v );

	public static LuaTable MaterialObject( LuaEnv env, string name )
	{
		var key = env.Realm + " m " + name.Replace( '\\', '/' ).ToLowerInvariant();
		if ( State.Objects.TryGetValue( key, out var have ) ) return have;
		var o = GmcApi.StubObject( new GmcNative( env, 0, "Material" ) );
		o.RawSet( "\u0001mat", name );
		foreach ( var n in MatNames ) F( o, env, n, 1205 );
		o.Meta.RawSet( "MetaName", "IMaterial" );
		State.Objects[key] = o;
		return o;
	}

	public static LuaTable TextureObject( LuaEnv env, string name )
	{
		var key = env.Realm + " t " + name.ToLowerInvariant();
		if ( State.Objects.TryGetValue( key, out var have ) ) return have;
		var o = GmcApi.StubObject( new GmcNative( env, 0, "Texture" ) );
		o.RawSet( "\u0001tex", name );
		foreach ( var n in TexNames ) F( o, env, n, 1206 );
		o.Meta.RawSet( "MetaName", "ITexture" );
		State.Objects[key] = o;
		return o;
	}

	/// <summary>FindMetaTable( "VMatrix" / "IMaterial" / "ITexture" ).</summary>
	public static LuaTable MethodsOf( LuaEnv env, string type )
	{
		if ( type == "VMatrix" ) return (LuaTable)MatrixMeta.RawGetStr( "__index" );
		var t = new LuaTable();
		if ( type == "IMaterial" ) foreach ( var n in MatNames ) F( t, env, n, 1205 );
		else foreach ( var n in TexNames ) F( t, env, n, 1206 );
		return t;
	}

	/// <summary>The name an IMaterial stands for; null when it is something else.</summary>
	public static string MaterialName( object v ) => ( v as LuaTable )?.RawGetStr( "\u0001mat" ) as string;

	static object[] MatFn( GmcNative f, object[] a )
	{
		var name = MaterialName( LuaOps.At( a, 0 ) );
		if ( name is null ) throw new LuaError( "bad argument #1 (IMaterial expected)" );
		GmcMat m = GmcDraw.Find( name );
		var fn = f.FnName;
		if ( fn == "GetName" ) return R( m.Name );
		if ( fn == "IsError" ) return R( LuaOps.False );
		if ( fn == "GetShader" ) return R( m.Shader );
		if ( fn == "Width" || fn == "Height" )
		{
			var size = SizeOf( m.Tex );
			return R( fn == "Width" ? (double)size.x : (double)size.y );
		}
		if ( fn == "GetKeyValues" )
		{
			var t = new LuaTable();
			foreach ( var kv in m.Props ) t.RawSet( kv.Key, kv.Value );
			return R( t );
		}
		if ( fn == "GetColor" ) return R( null );
		if ( LuaOps.At( a, 1 ) is null ) return LuaOps.Empty;      // Recompute
		var key = LuaOps.ToStringRaw( LuaOps.At( a, 1 ) );
		if ( fn == "SetUndefined" ) { SetProp( m, key, null ); return LuaOps.Empty; }
		if ( fn.StartsWith( "Set" ) ) { SetProp( m, key, LuaOps.At( a, 2 ) ); return LuaOps.Empty; }
		Dictionary<string, object> props = m.Props;
		props.TryGetValue( PropKey( key ), out var v );
		switch ( fn )
		{
			case "GetFloat": return R( LuaOps.ToNumberObj( v ) is double d ? d : 0.0 );
			case "GetInt": return R( LuaOps.ToNumberObj( v ) is double n ? Math.Truncate( n ) : 0.0 );
			case "GetVector": case "GetVectorLinear": case "GetVector4D": return R( v is LuaVec vec ? vec.Copy() : new LuaVec( 1, 1, 1 ) );
			case "GetString": return R( v is null ? null : v is LuaTable tt ? TextureName( tt ) : LuaOps.ToStringRaw( v ) );
			case "GetTexture": return R( v is LuaTable tex ? tex : v is not null ? TextureObject( f.Env, LuaOps.ToStringRaw( v ) ) : TextureObject( f.Env, m.Tex.StartsWith( "materials/" ) ? m.Tex.Substring( 10 ).Replace( ".vtf", "" ) : m.Name ) );
			case "GetMatrix": return R( v is LuaMatrix mx ? mx.Copy() : new LuaMatrix() );
		}
		return LuaOps.Empty;
	}

	static Vector2 SizeOf( string tex )
	{
		if ( tex.StartsWith( "rt:" ) ) return State.Sizes.TryGetValue( tex.Substring( 3 ), out var s ) ? s : new Vector2( (float)GmcDraw.ScreenW(), (float)GmcDraw.ScreenH() );
		var t = tex == "" ? null : GmcDraw.Load( tex );
		return t is null ? new Vector2( 64, 64 ) : new Vector2( t.Width, t.Height );
	}

	static object[] TexFn( GmcNative f, object[] a )
	{
		var name = ( LuaOps.At( a, 0 ) as LuaTable )?.RawGetStr( "\u0001tex" ) as string;
		if ( name is null ) throw new LuaError( "bad argument #1 (ITexture expected)" );
		switch ( f.FnName )
		{
			case "GetName": return R( name );
			case "IsError": case "IsErrorTexture": return R( LuaOps.False );
			case "Download": case "GetColor": return R( null );
		}
		var size = SizeOf( TexPath( name ) );
		return R( f.FnName.EndsWith( "Width" ) ? (double)size.x : (double)size.y );
	}

	// ---- pictures ----------------------------------------------------------------------------

	public static GmcPic PicOf( string tex ) => tex is not null && tex.StartsWith( "rt:" ) && State.Pics.TryGetValue( tex.Substring( 3 ), out var p ) ? p : null;

	static GmcPic Target()
	{
		if ( State.Targets.Count == 0 || State.Targets[State.Targets.Count - 1].Name is not { } name ) return null;
		return Pic( name );
	}

	static GmcPic Pic( string name )
	{
		if ( !State.Pics.TryGetValue( name, out var p ) ) { p = new GmcPic(); State.Pics[name] = p; }
		return p;
	}

	static void Push( string name )
	{
		Flush();
		var d = GmcDraw.State;
		var t = new GmcTarget { Name = name, WasOps = d.Ops, WasW = d.W, WasH = d.H };
		State.Targets.Add( t );
		d.Ops = new List<GmcHudOp>();
		if ( name is not null && State.Sizes.TryGetValue( name, out var size ) ) { d.W = size.x; d.H = size.y; }
	}

	static void Pop()
	{
		if ( State.Targets.Count == 0 ) return;
		Flush();
		var t = State.Targets[State.Targets.Count - 1];
		State.Targets.RemoveAt( State.Targets.Count - 1 );
		var d = GmcDraw.State;
		d.Ops = t.WasOps; d.W = t.WasW; d.H = t.WasH;
	}

	/// <summary>Turns what the surface library drew since the last time into parts of the picture being drawn.</summary>
	static void Flush()
	{
		var pic = Target();
		var ops = GmcDraw.State.Ops;
		if ( State.Targets.Count == 0 || ops is null || ops.Count == 0 ) return;
		if ( pic is not null )
		{
			double w = GmcDraw.ScreenW(), h = GmcDraw.ScreenH();
			foreach ( var op in ops ) if ( op.Kind == 'r' ) AddFlat( pic, op, w, h );
		}
		ops.Clear();
	}

	static void AddFlat( GmcPic pic, GmcHudOp op, double w, double h )
	{
		double turn = op.E * GmcK.Pi / 180, c = Math.Cos( turn ), s = Math.Sin( turn );
		Add( pic, new GmcQuad { Tex = op.Tex, Add = op.Add, Color = op.Color, X = ( op.A - w / 2 ) / h, Y = ( h / 2 - op.B ) / h,
			Ax = c * op.C / h, Ay = -s * op.C / h, Bx = -s * op.D / h, By = -c * op.D / h } );
	}

	static void Add( GmcPic pic, GmcQuad q )
	{
		if ( q.Color.a <= 0f || pic.Quads.Count >= 24 ) return;
		double det = q.Ax * q.By - q.Ay * q.Bx;
		if ( Math.Abs( det ) < 1e-9 ) return;
		if ( PicOf( q.Tex ) is { } inner )
		{
			// A drawing of another render target: its drawings, placed inside this one.
			var size = SizeOf( q.Tex );
			double across = size.y / size.x;
			var quads = inner.Quads;
			foreach ( var i in quads.ToList() )
			{
				if ( i.Tex.StartsWith( "rt:" ) ) continue;
				var n = i.Copy();
				n.Color = i.Color * q.Color;
				n.X = q.X + i.X * across * q.Ax - i.Y * q.Bx; n.Y = q.Y + i.X * across * q.Ay - i.Y * q.By;
				n.Ax = i.Ax * across * q.Ax - i.Ay * q.Bx; n.Ay = i.Ax * across * q.Ay - i.Ay * q.By;
				n.Bx = i.Bx * across * q.Ax - i.By * q.Bx; n.By = i.Bx * across * q.Ay - i.By * q.By;
				pic.Quads.Add( n );
			}
			return;
		}
		if ( q.Tex == "rt:" + Screen )
		{
			// The screen itself, drawn larger: a magnified view of the world.
			pic.View = true;
			pic.Fov = Math.Atan( Math.Tan( Tall( State.Eye.Fov, State.Eye.Aspect ) * GmcK.Pi / 360 ) / Math.Max( 0.01, Math.Abs( q.By ) ) ) * 360 / GmcK.Pi;
			return;
		}
		if ( q.Tex == "materials/vgui/black.vtf" ) { q.Tex = ""; q.Color = GmcCalls.Faded( Color.Black, q.Color.a ); }
		if ( q.Tex == "" )
		{
			// Plain colour: black over the middle darkens the picture. Black beside the middle frames the drawing before it, whose
			// own edge then goes on instead (a lens has room for few drawings).
			double u = ( -q.X * q.By + q.Y * q.Bx ) / det, v = ( q.X * q.Ay - q.Y * q.Ax ) / det;
			if ( q.Beside || Math.Abs( u ) > 0.5 || Math.Abs( v ) > 0.5 )
			{
				if ( Math.Abs( det ) > 1 && pic.Quads.Count > 0 ) pic.Quads[pic.Quads.Count - 1].Edge = true;
				return;
			}
			if ( Math.Abs( det ) >= 0.9 && q.Color.r + q.Color.g + q.Color.b < 0.05f ) { pic.Dark = 1 - ( 1 - pic.Dark ) * ( 1 - q.Color.a ); return; }
		}
		pic.Quads.Add( q );
	}

	/// <summary>Covers all of a picture with a material.</summary>
	static void Fill( GmcPic pic, GmcMat m )
	{
		if ( pic is null || m is null ) return;
		if ( m.Tex == "rt:" + Screen && !State.Pics.ContainsKey( Screen ) ) { pic.Reset(); pic.View = true; pic.Fov = Tall( State.Eye.Fov, State.Eye.Aspect ); return; }
		if ( PicOf( m.Tex ) is { } from ) { pic.CopyFrom( from ); return; }
		if ( m.Tex == "" || GmcDraw.Load( m.Tex ) is null ) return;       // a screen effect: the picture stays what it is
		double wide = Aspect();
		Add( pic, new GmcQuad { Tex = m.Tex, Add = m.Add, Ax = wide, By = -1 } );
	}

	static double Aspect() => GmcDraw.ScreenW() / Math.Max( 1, GmcDraw.ScreenH() );

	/// <summary>A field of view from top to bottom, from the one across.</summary>
	public static double Tall( double across, double aspect ) => Math.Atan( Math.Tan( Math.Clamp( across, 0.1, 170 ) * GmcK.Pi / 360 ) / aspect ) * 360 / GmcK.Pi;

	/// <summary>Where a point of the world is on the screen, in screen heights from the middle; false behind the camera.</summary>
	static bool Project( GmcCam cam, Vector3 at, out double x, out double y )
	{
		var d = cam.Rot.Inverse * ( at - cam.Pos );
		x = y = 0;
		if ( d.x < 0.01f ) return false;
		double k = Aspect() / 2 / Math.Tan( Math.Clamp( cam.Fov, 1, 170 ) * GmcK.Pi / 360 );
		x = -d.y / d.x * k; y = d.z / d.x * k;
		return true;
	}

	static void WorldQuad( Vector3 v1, Vector3 v2, Vector3 v3, Vector3 v4, Color c )
	{
		// Through a lens (the stencil) when nothing else is being drawn to.
		var pic = Target() ?? ( State.Stencil && State.Compare == 3 ? State.StencilModel?.Lens : null );
		if ( pic is null || State.Mat is null ) return;
		Flush();
		var cam = Current();
		if ( !Project( cam, v1, out var x1, out var y1 ) || !Project( cam, v2, out var x2, out var y2 ) || !Project( cam, v3, out var x3, out var y3 ) || !Project( cam, v4, out var x4, out var y4 ) ) return;
		var m = GmcDraw.Find( State.Mat );
		// Which side of the four edges the middle is on: the same for all when the quad covers it. Worked out from the corners,
		// because a big tilted quad is far from the parallelogram kept of it.
		bool s1 = x1 * y2 - x2 * y1 > 0, s2 = x2 * y3 - x3 * y2 > 0, s3 = x3 * y4 - x4 * y3 > 0, s4 = x4 * y1 - x1 * y4 > 0;
		Add( pic, new GmcQuad { Tex = m.Tex, Add = m.Add, Color = c, Beside = s1 != s2 || s2 != s3 || s3 != s4, X = ( x1 + x2 + x3 + x4 ) / 4, Y = ( y1 + y2 + y3 + y4 ) / 4,
			Ax = ( x2 - x1 + x3 - x4 ) / 2, Ay = ( y2 - y1 + y3 - y4 ) / 2, Bx = ( x4 - x1 + x3 - x2 ) / 2, By = ( y4 - y1 + y3 - y2 ) / 2 } );
	}

	/// <summary>Everything of the last frame is done with.</summary>
	/// <summary>Closes the render targets Lua left open.</summary>
	public static void EndFrame() { while ( State.Targets.Count > 0 ) Pop(); }

	public static void BeginFrame()
	{
		EndFrame();
		State.Cams.Clear();
		State.Blend = 1; State.Override = null; State.Stencil = false; State.StencilModel = null; State.Compare = 8;
		State.Pics.Remove( Screen );
	}

	// ---- render ------------------------------------------------------------------------------

	static object[] RenderFn( GmcNative f, object[] a )
	{
		switch ( f.FnName )
		{
			case "SetMaterial": State.Mat = MaterialName( LuaOps.At( a, 0 ) ); return LuaOps.Empty;
			case "MaterialOverride": State.Override = MaterialName( LuaOps.At( a, 0 ) ); return LuaOps.Empty;
			case "SetBlend": State.Blend = N( a, 0, 1 ); return LuaOps.Empty;
			case "GetBlend": return R( State.Blend );
			case "SetStencilEnable": State.Stencil = LuaOps.Truthy( LuaOps.At( a, 0 ) ); if ( !State.Stencil ) State.StencilModel = null; return LuaOps.Empty;
			case "SetStencilCompareFunction": State.Compare = (int)N( a, 0, 8 ); return LuaOps.Empty;
			case "PushRenderTarget": Push( ( LuaOps.At( a, 0 ) is LuaTable t ? TextureName( t ).ToLowerInvariant() : null ) ); return LuaOps.Empty;
			case "PopRenderTarget": Pop(); return LuaOps.Empty;
			case "SetRenderTarget":
			{
				bool to = LuaOps.At( a, 0 ) is LuaTable;
				if ( State.Targets.Count > 0 ) Pop();
				if ( to ) Push( TextureName( LuaOps.At( a, 0 ) ).ToLowerInvariant() );
				return LuaOps.Empty;
			}
			case "GetRenderTarget": return R( State.Targets.Count > 0 && State.Targets[State.Targets.Count - 1].Name is { } cur ? TextureObject( f.Env, cur ) : null );
			case "GetScreenEffectTexture": case "GetPowerOfTwoTexture": case "GetFullScreenDepthTexture": return R( TextureObject( f.Env, Screen ) );
			case "Clear": { var p = Target(); if ( p is not null ) { Flush(); p.Reset(); } return LuaOps.Empty; }
			case "RenderView":
			{
				var p = Target();
				if ( p is null || LuaOps.At( a, 0 ) is not LuaTable view ) return LuaOps.Empty;
				Flush();
				p.Reset();
				p.View = true;
				double w = Field( view, "w", GmcDraw.ScreenW() ), h = Math.Max( 1, Field( view, "h", GmcDraw.ScreenH() ) );
				p.Fov = Tall( Field( view, "fov", State.Eye.Fov ), Field( view, "aspectratio", Field( view, "aspect", w / h ) ) );
				return LuaOps.Empty;
			}
			case "DrawScreenQuad": case "DrawScreenQuadEx": Flush(); if ( State.Mat is not null ) Fill( Target(), GmcDraw.Find( State.Mat ) ); return LuaOps.Empty;
			case "DrawQuad":
				WorldQuad( V3( GmcMath.Vec( a, 0 ) ), V3( GmcMath.Vec( a, 1 ) ), V3( GmcMath.Vec( a, 2 ) ), V3( GmcMath.Vec( a, 3 ) ), GmcDraw.ColorOf( a, 4, Color.White ) );
				return LuaOps.Empty;
			case "DrawQuadEasy":
			{
				var at = V3( GmcMath.Vec( a, 0 ) );
				var facing = Rotation.LookAt( -V3( GmcMath.Vec( a, 1 ) ) ) * Rotation.FromRoll( (float)N( a, 5 ) );
				var side = facing.Right * (float)N( a, 2 ) / 2; var top = facing.Up * (float)N( a, 3 ) / 2;
				WorldQuad( at + top - side, at + top + side, at - top + side, at - top - side, GmcDraw.ColorOf( a, 4, Color.White ) );
				return LuaOps.Empty;
			}
			case "UpdateScreenEffectTexture": CopyTo( Screen ); return LuaOps.Empty;
			case "CopyRenderTargetToTexture": if ( LuaOps.At( a, 0 ) is LuaTable ct ) CopyTo( TextureName( ct ).ToLowerInvariant() ); return LuaOps.Empty;
			case "CopyTexture":
				if ( LuaOps.At( a, 0 ) is LuaTable x && LuaOps.At( a, 1 ) is LuaTable y ) { Flush(); Pic( TextureName( y ).ToLowerInvariant() ).CopyFrom( Pic( TextureName( x ).ToLowerInvariant() ) ); }
				return LuaOps.Empty;
			case "GetViewSetup":
			{
				var e = EyeNow();
				var v = new LuaTable();
				v.RawSet( "origin", V( e.Pos ) ); v.RawSet( "angles", A( e.Rot ) );
				v.RawSet( "fov", e.Fov ); v.RawSet( "fov_unscaled", e.Fov ); v.RawSet( "fovviewmodel", e.Fov ); v.RawSet( "fovviewmodel_unscaled", e.Fov );
				v.RawSet( "x", 0.0 ); v.RawSet( "y", 0.0 ); v.RawSet( "width", GmcDraw.ScreenW() ); v.RawSet( "height", GmcDraw.ScreenH() );
				v.RawSet( "aspect", Aspect() ); v.RawSet( "aspectratio", Aspect() ); v.RawSet( "znear", 7.0 ); v.RawSet( "zfar", 28000.0 );
				return R( v );
			}
			case "GetDXLevel": return R( 95.0 );
			case "GetColorModulation": return new object[] { 1.0, 1.0, 1.0 };
			case "GetLightColor": case "ComputeLighting": case "GetToneMappingScaleLinear": return R( new LuaVec( 1, 1, 1 ) );
			case "ReadPixel": return new object[] { 0.0, 0.0, 0.0, 255.0 };
			case "ComputePixelDiameterOfSphere":
			{
				var e = EyeNow();
				double far = Math.Max( 1, ( V3( GmcMath.Vec( a, 0 ) ) - e.Pos ).Length );
				return R( GmcDraw.ScreenW() * N( a, 1, 1 ) / ( far * Math.Tan( e.Fov * GmcK.Pi / 360 ) ) );
			}
			case "GetFogMode": return R( 0.0 );
			case "SupportsPixelShaders_2_0": case "SupportsVertexShaders_2_0": return R( LuaOps.True );
			case "GetHDREnabled": return R( LuaOps.False );
		}
		return LuaOps.Empty;
	}

	static double Field( LuaTable t, string k, double def ) => LuaOps.ToNumberObj( t.RawGetStr( k ) ) is double d ? d : def;

	static void CopyTo( string name )
	{
		Flush();
		var from = Target();
		if ( from is not null ) { Pic( name ).CopyFrom( from ); return; }
		if ( name == Screen ) { State.Pics.Remove( Screen ); return; }
		var p = Pic( name );
		p.Reset(); p.View = true; p.Fov = Tall( State.Eye.Fov, State.Eye.Aspect );
	}

	// ---- cam ---------------------------------------------------------------------------------

	static object[] CamFn( GmcNative f, object[] a )
	{
		if ( f.FnName.StartsWith( "End" ) )
		{
			Flush();
			if ( State.Cams.Count > 0 ) State.Cams.RemoveAt( State.Cams.Count - 1 );
			return LuaOps.Empty;
		}
		if ( State.Cams.Count > 32 ) State.Cams.RemoveAt( 0 );
		var was = Current();
		var c = new GmcCam { Pos = was.Pos, Rot = was.Rot, Fov = was.Fov, Flat = f.FnName != "Start3D" && f.FnName != "Start" };
		if ( f.FnName == "Start3D" )
		{
			if ( LuaOps.At( a, 0 ) is LuaVec p ) c.Pos = V3( p );
			if ( LuaOps.At( a, 1 ) is LuaAng r ) c.Rot = Rot( r );
			c.Fov = N( a, 2, State.Eye.Fov );
			GmcModels.CamStarted( c );
		}
		State.Cams.Add( c );
		return LuaOps.Empty;
	}

	// ---- matrices ----------------------------------------------------------------------------

	static LuaMatrix M( object[] a, int i ) => LuaOps.At( a, i ) as LuaMatrix ?? throw new LuaError( "bad argument #" + ( i + 1 ) + " (VMatrix expected, got " + LuaOps.TypeName( LuaOps.At( a, i ) ) + ")" );

	static LuaMatrix FromRows( LuaTable rows )
	{
		var m = new LuaMatrix();
		for ( int r = 1; r <= 3; r++ ) for ( int c = 1; c <= 4; c++ ) if ( ( rows.RawGet( (double)r ) as LuaTable )?.RawGet( (double)c ) is double d ) Put( m, r, c, d );
		return m;
	}

	static Vector3 Column( LuaMatrix m, int c ) => c == 1 ? m.F : c == 2 ? m.L : c == 3 ? m.U : m.T;
	static double Cell( LuaMatrix m, int r, int c ) { var v = Column( m, c ); return r == 1 ? v.x : r == 2 ? v.y : r == 3 ? v.z : c == 4 ? 1 : 0; }

	static void Put( LuaMatrix m, int r, int c, double d )
	{
		if ( r < 1 || r > 3 ) return;
		var v = Column( m, c );
		if ( r == 1 ) v.x = (float)d; else if ( r == 2 ) v.y = (float)d; else v.z = (float)d;
		if ( c == 1 ) m.F = v; else if ( c == 2 ) m.L = v; else if ( c == 3 ) m.U = v; else m.T = v;
	}

	public static LuaMatrix Of( Vector3 at, Rotation r, Vector3 scale ) => new LuaMatrix { F = r.Forward * scale.x, L = r.Left * scale.y, U = r.Up * scale.z, T = at };

	public static Rotation Turned( LuaMatrix m ) => m.F.Length < 1e-6f || m.U.Length < 1e-6f ? Rotation.Identity : Rotation.LookAt( m.F.Normal, m.U.Normal );

	public static LuaMatrix Mul( LuaMatrix x, LuaMatrix y ) => new LuaMatrix { F = x.Turn( y.F ), L = x.Turn( y.L ), U = x.Turn( y.U ), T = x.Point( y.T ) };

	public static void Become( LuaMatrix m, LuaMatrix o ) { m.F = o.F; m.L = o.L; m.U = o.U; m.T = o.T; }

	public static LuaMatrix Inverse( LuaMatrix m )
	{
		var c1 = Vector3.Cross( m.L, m.U ); var c2 = Vector3.Cross( m.U, m.F ); var c3 = Vector3.Cross( m.F, m.L );
		float det = Vector3.Dot( m.F, c1 );
		if ( MathF.Abs( det ) < 1e-12f ) return null;
		c1 /= det; c2 /= det; c3 /= det;
		var inv = new LuaMatrix { F = new Vector3( c1.x, c2.x, c3.x ), L = new Vector3( c1.y, c2.y, c3.y ), U = new Vector3( c1.z, c2.z, c3.z ) };
		inv.T = -inv.Turn( m.T );
		return inv;
	}

	public static LuaAng AnglesOf( LuaMatrix m ) => A( Turned( m ) );

	public static void Turn( LuaMatrix m, LuaAng to )
	{
		var r = Rot( to );
		m.F = r.Forward; m.L = r.Left; m.U = r.Up;
	}

	static object[] MatrixFn( GmcNative f, object[] a )
	{
		var m = M( a, 0 );
		switch ( f.FnName )
		{
			case "GetTranslation": return R( V( m.T ) );
			case "Mul": Become( m, Mul( m, M( a, 1 ) ) ); return LuaOps.Empty;
			case "SetTranslation": m.T = V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case "GetAngles": return R( AnglesOf( m ) );
			case "SetAngles": Turn( m, GmcMath.Ang( a, 1 ) ); return LuaOps.Empty;
			case "GetForward": return R( V( m.F ) );
			case "GetRight": return R( V( -m.L ) );
			case "GetUp": return R( V( m.U ) );
			case "SetForward": m.F = V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case "SetRight": m.L = -V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case "SetUp": m.U = V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case "GetScale": return R( new LuaVec( m.F.Length, m.L.Length, m.U.Length ) );
			case "SetScale": { var s = V3( GmcMath.Vec( a, 1 ) ); m.F = m.F.Normal * s.x; m.L = m.L.Normal * s.y; m.U = m.U.Normal * s.z; return LuaOps.Empty; }
			case "Scale": { var s = V3( GmcMath.Vec( a, 1 ) ); m.F *= s.x; m.L *= s.y; m.U *= s.z; return LuaOps.Empty; }
			case "ScaleTranslation": m.T *= (float)N( a, 1, 1 ); return LuaOps.Empty;
			case "Translate": m.T = m.Point( V3( GmcMath.Vec( a, 1 ) ) ); return LuaOps.Empty;
			case "Rotate": Become( m, Mul( m, Of( Vector3.Zero, Rot( GmcMath.Ang( a, 1 ) ), Vector3.One ) ) ); return LuaOps.Empty;
			case "Identity": Become( m, new LuaMatrix() ); return LuaOps.Empty;
			case "Zero": m.F = m.L = m.U = m.T = Vector3.Zero; return LuaOps.Empty;
			case "Set": Become( m, M( a, 1 ) ); return LuaOps.Empty;
			case "Invert": case "InvertTR": { var i = Inverse( m ); if ( i is not null ) Become( m, i ); return R( LuaOps.Bool( i is not null ) ); }
			case "GetInverse": case "GetInverseTR": return R( Inverse( m ) );
			case "IsIdentity": return R( LuaOps.Bool( Same( m, new LuaMatrix() ) ) );
			case "IsZero": return R( LuaOps.Bool( m.F.Length + m.L.Length + m.U.Length + m.T.Length == 0f ) );
			case "IsRotationMatrix": return R( LuaOps.Bool( MathF.Abs( m.F.Length - 1f ) < 0.01f && MathF.Abs( m.U.Length - 1f ) < 0.01f && MathF.Abs( Vector3.Dot( m.F, m.U ) ) < 0.01f ) );
			case "GetField": return R( Cell( m, (int)N( a, 1 ), (int)N( a, 2 ) ) );
			case "SetField": Put( m, (int)N( a, 1 ), (int)N( a, 2 ), N( a, 3 ) ); return LuaOps.Empty;
			case "ToTable":
			{
				var t = new LuaTable();
				for ( int r = 1; r <= 4; r++ ) t.RawSet( (double)r, GmcMath.ArrayTable( Cell( m, r, 1 ), Cell( m, r, 2 ), Cell( m, r, 3 ), Cell( m, r, 4 ) ) );
				return R( t );
			}
			case "Unpack":
			{
				var all = new object[16];
				for ( int i = 0; i < 16; i++ ) all[i] = Cell( m, i / 4 + 1, i % 4 + 1 );
				return all;
			}
		}
		return LuaOps.Empty;
	}

	static bool Same( LuaMatrix x, LuaMatrix y ) => ( x.F - y.F ).Length + ( x.L - y.L ).Length + ( x.U - y.U ).Length + ( x.T - y.T ).Length < 1e-4f;

	static object[] MatrixOp( GmcNative f, object[] a )
	{
		if ( f.FnName == "__eq" ) return R( LuaOps.Bool( LuaOps.At( a, 0 ) is LuaMatrix x && LuaOps.At( a, 1 ) is LuaMatrix y && Same( x, y ) ) );
		var m = M( a, 0 );
		if ( f.FnName == "__mul" ) return R( LuaOps.At( a, 1 ) is LuaVec v ? V( m.Point( V3( v ) ) ) : Mul( m, M( a, 1 ) ) );
		var s = new System.Text.StringBuilder();
		for ( int r = 1; r <= 4; r++ )
		{
			s.Append( "[" );
			for ( int c = 1; c <= 4; c++ ) { if ( c > 1 ) s.Append( ",\t" ); s.Append( LuaOps.NumberToString( Cell( m, r, c ) ) ); }
			s.Append( "]\n" );
		}
		return R( s.ToString() );
	}
}
