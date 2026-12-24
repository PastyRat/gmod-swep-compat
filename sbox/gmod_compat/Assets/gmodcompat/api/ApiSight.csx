//
// Iron sights and scopes: what a SWEP's client side does to its holder's screen.
//
// GMod runs every weapon twice, on the server and on the holder's machine, and sights live on the client side:
// GetViewModelPosition moves the gun to the eye, DrawHUD paints the scope with the surface library, TranslateFOV and
// AdjustMouseSensitivity do the rest. So a held weapon gets a second Lua instance here, in the client state (GmcClient).
// Its table is its own; networked values, ammo and timing are read from the server's instance and can't be changed from it.
//
// The host works the results out every frame (GmcSight) and puts them in LuaSwep's synced Look* properties, which the
// holder's machine applies (GmcLooks), so a guest needs no Lua for them.
//

/// <summary>One thing a SWEP drew on the HUD, in pixels of the screen Lua was told about.</summary>
public sealed class GmcHudOp
{
	public char Kind;                     // r rectangle or texture, l line, t text
	public string Tex = "";               // "materials/x.vtf" in the mount; "" for a plain colour
	public bool Add;                      // additive material
	public double A, B, C, D, E, F;       // r: centre x, y, width, height, degrees; l: x1, y1, x2, y2; t: x, y, size, align x, align y
	public Color Color;
	public string Text = "";
}

/// <summary>An addon material Lua can draw with.</summary>
public sealed class GmcMat
{
	public string Name, Tex;
	public bool Tinted = true, Add;       // Tinted: the draw colour applies ($vertexcolor); without it only its alpha does
	public bool Glass;                     // a model's see-through material that the mount draws solid
	public double Alpha = -1;              // how solid its texture is, 0 to 255 (GmcModels.Clear); -1 not looked at
	public string Shader = "UnlitGeneric";
	public readonly Dictionary<string, object> Props = new();      // what Lua set on it, "$name" -> value
}

/// <summary>A panel showing one GmcHudOp, and what it was last set up for.</summary>
public sealed class GmcHudPanel
{
	public Sandbox.UI.Label Panel;
	public string Key = "";
}

public sealed class GmcDrawState
{
	public ScreenPanel Screen;                                     // what Lua draws on the HUD is shown on this
	public readonly List<GmcHudPanel> Panels = new();
	public readonly Dictionary<string, GmcMat> Mats = new();       // material name -> what the packager read in its .vmt
	public readonly List<GmcMat> Ids = new();                      // surface.GetTextureID numbers (1-based)
	public readonly Dictionary<string, Texture> Textures = new();
	public readonly Dictionary<string, double> TextureNext = new();
	public readonly Dictionary<string, double> Fonts = new();      // surface.CreateFont name -> size
	public List<GmcHudOp> Ops;                                     // what is being drawn; null outside DrawHUD
	public double W, H;                                            // the screen of the player Lua is running for; 0: this machine's
	public GmcMat Mat;                                             // null: a plain colour
	public Color Color, TextColor;
	public double TextX, TextY, FontSize = 16;
}

/// <summary>The surface and draw libraries, ScrW/ScrH and Material().</summary>
public static class GmcDraw
{
	public static readonly GmcDrawState State = new GmcDrawState();
	// The place in the list is the id; "" (11, DrawPoly) is not supported and stays a logged stub.
	static readonly string[] Names = { "SetDrawColor", "SetTexture", "SetMaterial", "GetTextureID", "DrawRect", "DrawTexturedRect", "DrawTexturedRectRotated", "DrawTexturedRectUV",
		"DrawLine", "DrawOutlinedRect", "DrawCircle", "", "ScreenWidth", "ScreenHeight", "GetTextureSize", "CreateFont", "SetFont", "SetTextColor", "SetTextPos",
		"DrawText", "GetTextSize", "GetDrawColor", "GetTextColor" };
	static readonly string[] DrawNames = { "NoTexture", "SimpleText", "SimpleTextOutlined", "DrawText", "RoundedBox", "RoundedBoxEx", "GetFontHeight" };

	static object[] R( object v ) => new object[] { v };
	static double N( object[] a, int i, double def = 0 ) => LuaOps.ToNumberObj( LuaOps.At( a, i ) ) is double d ? d : def;

	/// <summary>Ids: surface 1000 + index, draw 1050 + index, globals and materials from 1080.</summary>
	public static void Install( LuaEnv env )
	{
		if ( env.Realm != "server" ) LoadMaterials();
		State.Textures.Clear();
		State.TextureNext.Clear();
		var surface = (LuaTable)env.G.RawGetStr( "surface" );
		for ( int i = 0; i < Names.Length; i++ ) if ( Names[i] != "" ) surface.RawSet( Names[i], new GmcNative( env, 1000 + i, Names[i] ) );
		var draw = (LuaTable)env.G.RawGetStr( "draw" );
		for ( int i = 0; i < DrawNames.Length; i++ ) draw.RawSet( DrawNames[i], new GmcNative( env, 1050 + i, DrawNames[i] ) );
		env.G.RawSet( "ScrW", new GmcNative( env, 1012, "ScrW" ) );
		env.G.RawSet( "ScrH", new GmcNative( env, 1013, "ScrH" ) );
		env.G.RawSet( "Material", new GmcNative( env, 1080, "Material" ) );
	}

	/// <summary>The packager's materials.txt files: name, texture, and v (takes the draw colour) / a (additive) / g (see-through on a model, but drawn solid by the mount).</summary>
	static void LoadMaterials()
	{
		State.Mats.Clear();
		if ( !FileSystem.Data.FileExists( "gmodcompat/index.txt" ) ) return;
		foreach ( var line in FileSystem.Data.ReadAllText( "gmodcompat/index.txt" ).Split( '\n' ) )
		{
			if ( !line.StartsWith( "A\t" ) ) continue;
			var path = "gmodcompat/addons/" + line.Split( '\t' )[1] + "/materials.txt";
			if ( !FileSystem.Data.FileExists( path ) ) continue;
			foreach ( var row in FileSystem.Data.ReadAllText( path ).Split( '\n' ) ) MaterialRow( row.TrimEnd( '\r' ).Split( '\t' ) );
		}
	}

	static void MaterialRow( string[] p )
	{
		if ( p.Length == 3 ) State.Mats[p[0]] = new GmcMat { Name = p[0], Tex = p[1], Tinted = p[2].Contains( "v" ), Add = p[2].Contains( "a" ), Glass = p[2].Contains( "g" ) };
	}

	/// <summary>"scope/lens", "scope/lens.vmt", "materials/icons/x.png" ...: the listed material, else the texture of the same name.</summary>
	public static GmcMat Find( string name )
	{
		name = ( name ?? "" ).Replace( '\\', '/' ).ToLowerInvariant().Trim( '/' );
		if ( name.StartsWith( "materials/" ) ) name = name.Substring( 10 );
		if ( name.EndsWith( ".vmt" ) || name.EndsWith( ".vtf" ) ) name = name.Substring( 0, name.Length - 4 );
		if ( State.Mats.TryGetValue( name, out var have ) ) return have;
		have = new GmcMat { Name = name, Tex = "materials/" + name + ( name.EndsWith( ".png" ) || name.EndsWith( ".jpg" ) ? "" : ".vtf" ) };
		State.Mats[name] = have;
		return have;
	}

	/// <summary>A texture from the GMod mount; null while it can't be found (asked again every few seconds).</summary>
	public static Texture Load( string tex )
	{
		if ( tex.StartsWith( "rt:" ) ) return null;      // a render target: a description (GmcPic), not a texture
		if ( State.Textures.TryGetValue( tex, out var have ) ) return have;
		if ( State.TextureNext.TryGetValue( tex, out var next ) && Time.Now < next && next - Time.Now < 6 ) return null;
		State.TextureNext[tex] = Time.Now + 5;
		var t = Texture.Load( "mount://gmod/" + tex + ".vtex", false );
		if ( t is null || t.IsError ) return null;
		State.Textures[tex] = t;
		return t;
	}

	public static double ScreenW() => State.W > 0 ? State.W : Math.Max( 1.0, Screen.Width );
	public static double ScreenH() => State.H > 0 ? State.H : Math.Max( 1.0, Screen.Height );

	public static Color ColorOf( object[] a, int i, Color def )
	{
		if ( LuaOps.At( a, i ) is LuaTable t )
			return new Color( (float)( Num( t, "r", 255 ) / 255 ), (float)( Num( t, "g", 255 ) / 255 ), (float)( Num( t, "b", 255 ) / 255 ), (float)( Num( t, "a", 255 ) / 255 ) );
		if ( LuaOps.ToNumberObj( LuaOps.At( a, i ) ) is not double r ) return def;
		return new Color( (float)( r / 255 ), (float)( N( a, i + 1 ) / 255 ), (float)( N( a, i + 2 ) / 255 ), (float)( N( a, i + 3, 255 ) / 255 ) );
	}

	static double Num( LuaTable t, string k, double def ) => LuaOps.ToNumberObj( t.RawGetStr( k ) ) is double d ? d : def;

	static LuaTable ToColor( Color c, LuaEnv env )
	{
		var t = new LuaTable();
		t.RawSet( "r", Math.Round( c.r * 255.0 ) ); t.RawSet( "g", Math.Round( c.g * 255.0 ) ); t.RawSet( "b", Math.Round( c.b * 255.0 ) ); t.RawSet( "a", Math.Round( c.a * 255.0 ) );
		return t;
	}

	static void Put( GmcHudOp op )
	{
		if ( State.Ops is not null && State.Ops.Count < 2000 && op.Color.a > 0f ) State.Ops.Add( op );
	}

	/// <summary>A rectangle around its centre, in the current material when textured.</summary>
	static void Box( double cx, double cy, double w, double h, double angle, bool textured )
	{
		var op = new GmcHudOp { Kind = 'r', A = cx, B = cy, C = w, D = h, E = angle, Color = State.Color };
		if ( textured && State.Mat is { } m )
		{
			op.Tex = m.Tex;
			op.Add = m.Add;
			if ( !m.Tinted ) op.Color = GmcCalls.Faded( Color.White, State.Color.a );
		}
		Put( op );
	}

	static void Line( double x1, double y1, double x2, double y2 ) => Put( new GmcHudOp { Kind = 'l', A = x1, B = y1, C = x2, D = y2, Color = State.Color } );

	static double TextWidth( string s, double size ) => s.Length * size * 0.5;

	static void Text( string s, double x, double y, double size, double ax, double ay, Color c )
	{
		if ( s != "" ) Put( new GmcHudOp { Kind = 't', A = x, B = y, C = size, D = ax, E = ay, Color = c, Text = s.Replace( '\t', ' ' ).Replace( '\n', ' ' ) } );
	}

	static double SizeOf( string font ) => font is not null && State.Fonts.TryGetValue( font, out var s ) ? s : font == "DermaLarge" ? 32 : font == "Trebuchet24" ? 24 : font == "Trebuchet18" ? 18 : 16;

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		if ( id >= 1080 ) return MatFn( f, a );
		if ( id >= 1050 ) return DrawFn( id - 1050, a );
		switch ( id - 1000 )
		{
			case 0: State.Color = ColorOf( a, 0, State.Color ); return LuaOps.Empty;
			case 1: { int n = (int)N( a, 0 ); State.Mat = n >= 1 && n <= State.Ids.Count ? State.Ids[n - 1] : null; return LuaOps.Empty; }
			case 2: State.Mat = ( LuaOps.At( a, 0 ) as LuaTable )?.RawGetStr( "\u0001mat" ) is string mn ? Find( mn ) : null; return LuaOps.Empty;
			case 3:
			{
				var m = Find( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) );
				int at = State.Ids.IndexOf( m );
				if ( at < 0 ) { State.Ids.Add( m ); at = State.Ids.Count - 1; }
				return R( at + 1.0 );
			}
			case 4: case 5: case 7: Box( N( a, 0 ) + N( a, 2 ) / 2, N( a, 1 ) + N( a, 3 ) / 2, N( a, 2 ), N( a, 3 ), 0, id != 1004 ); return LuaOps.Empty;
			case 6: Box( N( a, 0 ), N( a, 1 ), N( a, 2 ), N( a, 3 ), -N( a, 4 ), true ); return LuaOps.Empty;      // GMod turns the other way
			case 8: Line( N( a, 0 ), N( a, 1 ), N( a, 2 ), N( a, 3 ) ); return LuaOps.Empty;
			case 9: Outline( N( a, 0 ), N( a, 1 ), N( a, 2 ), N( a, 3 ), Math.Max( 1, N( a, 4, 1 ) ) ); return LuaOps.Empty;
			case 10: Circle( N( a, 0 ), N( a, 1 ), N( a, 2 ), ColorOf( a, 3, State.Color ) ); return LuaOps.Empty;
			case 12: return R( ScreenW() );
			case 13: return R( ScreenH() );
			case 14: { int n = (int)N( a, 0 ); var t = n >= 1 && n <= State.Ids.Count ? Load( State.Ids[n - 1].Tex ) : null; return new object[] { t is null ? 64.0 : (double)t.Width, t is null ? 64.0 : (double)t.Height }; }
			case 15: if ( LuaOps.At( a, 1 ) is LuaTable font ) State.Fonts[LuaOps.ToStringRaw( LuaOps.At( a, 0 ) )] = Num( font, "size", 13 ); return LuaOps.Empty;
			case 16: State.FontSize = SizeOf( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) ); return LuaOps.Empty;
			case 17: State.TextColor = ColorOf( a, 0, State.TextColor ); return LuaOps.Empty;
			case 18: State.TextX = N( a, 0 ); State.TextY = N( a, 1 ); return LuaOps.Empty;
			case 19: { var s = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ); Text( s, State.TextX, State.TextY, State.FontSize, 0, 0, State.TextColor ); State.TextX += TextWidth( s, State.FontSize ); return LuaOps.Empty; }
			case 20: return new object[] { TextWidth( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), State.FontSize ), State.FontSize };
			case 21: return R( ToColor( State.Color, f.Env ) );
			case 22: return R( ToColor( State.TextColor, f.Env ) );
		}
		return LuaOps.Empty;
	}

	static void Outline( double x, double y, double w, double h, double t )
	{
		Box( x + w / 2, y + t / 2, w, t, 0, false );
		Box( x + w / 2, y + h - t / 2, w, t, 0, false );
		Box( x + t / 2, y + h / 2, t, h - 2 * t, 0, false );
		Box( x + w - t / 2, y + h / 2, t, h - 2 * t, 0, false );
	}

	static void Circle( double x, double y, double r, Color c )
	{
		var was = State.Color;
		State.Color = c;
		for ( int i = 0; i < 48; i++ )
			Line( x + r * Math.Cos( i * GmcK.Pi / 24 ), y + r * Math.Sin( i * GmcK.Pi / 24 ), x + r * Math.Cos( ( i + 1 ) * GmcK.Pi / 24 ), y + r * Math.Sin( ( i + 1 ) * GmcK.Pi / 24 ) );
		State.Color = was;
	}

	static object[] DrawFn( int n, object[] a )
	{
		if ( n == 0 ) { State.Mat = null; return LuaOps.Empty; }
		if ( n == 6 ) return R( SizeOf( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) ) );
		if ( n == 4 || n == 5 )
		{
			// draw.RoundedBox( radius, x, y, w, h, color ), with square corners
			var was = State.Color;
			State.Color = ColorOf( a, 5, Color.White );
			Box( N( a, 1 ) + N( a, 3 ) / 2, N( a, 2 ) + N( a, 4 ) / 2, N( a, 3 ), N( a, 4 ), 0, false );
			State.Color = was;
			return LuaOps.Empty;
		}
		// draw.SimpleText( text, font, x, y, color, alignX, alignY )
		var s = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
		double size = SizeOf( LuaOps.At( a, 1 ) is string font ? font : null );
		Text( s, N( a, 2 ), N( a, 3 ), size, N( a, 5 ), n == 3 ? 0 : N( a, 6, 3 ), ColorOf( a, 4, Color.White ) );
		return new object[] { TextWidth( s, size ), size };
	}

	// Material( name, flags ): the same object for the same name, so what one file sets on it another sees.
	static object[] MatFn( GmcNative f, object[] a ) => new object[] { GmcRender.MaterialObject( f.Env, LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) ), 0.0 };

	// ---- painting, on the holder's machine ---------------------------------------------------

	/// <summary>
	/// Shows what Lua drew. The engine's painters are unavailable in scripts, so each drawing is a UI panel, kept and
	/// updated from frame to frame. Places are percentages of the screen: w and h are the one Lua was told about.
	/// </summary>
	public static void Paint( List<GmcHudOp> ops, double w, double h )
	{
		int n = ops is null || w < 1 || h < 1 ? 0 : ops.Count;
		if ( n == 0 && State.Panels.Count == 0 ) return;
		var root = Root();
		if ( root is null ) return;
		int used = 0;
		for ( int i = 0; i < n; i++ ) used = PaintOp( root, ops[i], used, w, h );
		for ( int i = used; i < State.Panels.Count; i++ ) Hide( State.Panels[i] );
	}

	/// <summary>The layer all of it sits on: a screen panel of our own, under the game's HUD.</summary>
	static Sandbox.UI.Panel Root()
	{
		if ( State.Screen is null || !State.Screen.IsValid() )
		{
			State.Panels.Clear();
			if ( Game.ActiveScene is null ) return null;
			var go = new GameObject( true, "gmod_hud" );
			go.NetworkMode = GmcK.NoNet;
			go.Flags |= GmcK.NotSaved;
			State.Screen = go.Components.Create<ScreenPanel>();
			State.Screen.ZIndex = -10;
			State.Screen.AutoScreenScale = false;
			State.Screen.Scale = 1f;
		}
		return State.Screen.GetPanel();
	}

	static void Hide( GmcHudPanel p )
	{
		if ( p.Key == "" ) return;
		p.Key = "";
		p.Panel.Style.Display = GmcK.Hidden;
	}

	static int PaintOp( Sandbox.UI.Panel root, GmcHudOp op, int used, double w, double h )
	{
		var tex = op.Tex == "" ? null : Load( op.Tex );
		if ( op.Tex != "" && tex is null ) return used;
		if ( used >= State.Panels.Count )
		{
			var made = new GmcHudPanel { Panel = new Sandbox.UI.Label() };
			made.Panel.Parent = root;
			State.Panels.Add( made );
		}
		var p = State.Panels[used];
		var key = OpKey( op, w, h );
		if ( p.Key == key ) return used + 1;
		p.Key = key;
		Style( p.Panel, op, tex, w, h );
		return used + 1;
	}

	static string OpKey( GmcHudOp op, double w, double h )
	{
		var s = new System.Text.StringBuilder();
		s.Append( w ).Append( ' ' ).Append( h ).Append( ' ' );
		OpText( s, op );
		return s.ToString();
	}

	static void Style( Sandbox.UI.Label panel, GmcHudOp op, Texture tex, double w, double h )
	{
		double x = op.A, y = op.B, wide = op.C, tall = op.D, turn = op.E;
		if ( op.Kind == 'l' )
		{
			double dx = op.C - op.A, dy = op.D - op.B;
			x = ( op.A + op.C ) / 2; y = ( op.B + op.D ) / 2;
			wide = Math.Max( 1, Math.Sqrt( dx * dx + dy * dy ) ); tall = 1;
			turn = Math.Atan2( dy, dx ) * 180 / GmcK.Pi;
		}
		else if ( op.Kind == 't' )
		{
			// TEXT_ALIGN_*: 0 left, 1 centre, 2 right, 3 top, 4 bottom
			wide = w; tall = op.C * 1.5; turn = 0;
			x = op.D == 1 ? op.A : op.D == 2 ? op.A - wide / 2 : op.A + wide / 2;
			y = op.E == 1 ? op.B : op.E == 4 ? op.B - tall / 2 : op.B + tall / 2;
		}
		var st = panel.Style;
		st.Display = GmcK.Shown;
		st.Position = GmcK.Placed;
		st.PointerEvents = GmcK.NoMouse;
		st.Left = Sandbox.UI.Length.Percent( (float)( ( x - wide / 2 ) * 100 / w ) );
		st.Top = Sandbox.UI.Length.Percent( (float)( ( y - tall / 2 ) * 100 / h ) );
		st.Width = Sandbox.UI.Length.Percent( (float)( wide * 100 / w ) );
		st.Height = Sandbox.UI.Length.Percent( (float)( tall * 100 / h ) );
		st.MixBlendMode = op.Add ? "lighten" : "normal";
		st.BackgroundImage = tex;
		st.BackgroundSizeX = Sandbox.UI.Length.Percent( 100f );
		st.BackgroundSizeY = Sandbox.UI.Length.Percent( 100f );
		st.BackgroundRepeat = GmcK.OneImage;
		st.BackgroundTint = tex is null ? Color.White : op.Color;
		st.BackgroundColor = tex is null && op.Kind != 't' ? op.Color : Color.Transparent;
		st.Set( "transform", turn == 0 ? "none" : "rotate( " + turn.ToString( "F2" ) + "deg )" );      // PanelTransform is unavailable in scripts
		panel.Text = op.Text;
		st.FontColor = op.Color;
		st.FontSize = Sandbox.UI.Length.Pixels( (float)( op.Kind == 't' ? op.C * 0.8 * Screen.Height / h : 12 ) );
		st.TextAlign = op.D == 1 ? GmcK.Middle : op.D == 2 ? GmcK.RightSide : GmcK.LeftSide;
	}

	// ---- for a guest's machine: the same as text ---------------------------------------------

	public static string ToText( List<GmcHudOp> ops )
	{
		if ( ops is null || ops.Count == 0 ) return "";
		var s = new System.Text.StringBuilder();
		foreach ( var o in ops ) OpText( s, o );
		return s.ToString();
	}

	static void OpText( System.Text.StringBuilder s, GmcHudOp o )
	{
		s.Append( o.Kind ).Append( '\t' ).Append( o.Tex ).Append( '\t' ).Append( o.Add ? "1" : "0" );
		foreach ( var v in new[] { o.A, o.B, o.C, o.D, o.E, o.F, o.Color.r * 255.0, o.Color.g * 255.0, o.Color.b * 255.0, o.Color.a * 255.0 } ) s.Append( '\t' ).Append( (int)Math.Round( v ) );
		s.Append( '\t' ).Append( o.Text ).Append( '\n' );
	}

	public static List<GmcHudOp> FromText( string text )
	{
		var ops = new List<GmcHudOp>();
		foreach ( var line in ( text ?? "" ).Split( '\n' ) )
		{
			var p = line.Split( '\t' );
			if ( p.Length != 14 || p[0].Length != 1 ) continue;
			ops.Add( new GmcHudOp { Kind = p[0][0], Tex = p[1], Add = p[2] == "1", A = I( p[3] ), B = I( p[4] ), C = I( p[5] ), D = I( p[6] ), E = I( p[7] ), F = I( p[8] ),
				Color = new Color( I( p[9] ) / 255f, I( p[10] ) / 255f, I( p[11] ) / 255f, I( p[12] ) / 255f ), Text = p[13] } );
		}
		return ops;
	}

	static int I( string s ) => int.TryParse( s, out var v ) ? v : 0;
}

/// <summary>The client side of a held weapon.</summary>
public static class GmcClient
{
	/// <summary>The weapon as the client state sees it, made (Initialize) on first use; null when the client has no such class.</summary>
	public static LuaEntity Of( GmcSwepInst s )
	{
		var env = GmcState.Box.ClientEnv;
		if ( env is null || s.Ent is null ) return null;
		bool remote = GmcSwep.RemoteHeld( s );
		double w = remote ? 1920 : Screen.Width, h = remote ? 1080 : Screen.Height;
		// Many SWEPs work their scope's size out once, in Initialize: another screen needs a new instance.
		if ( s.ClientMade && s.ClientW == w && s.ClientH == h ) return s.Client;
		if ( w < 1 || h < 1 ) return s.Client;
		s.ClientMade = true; s.ClientW = w; s.ClientH = h; s.Client = null;
		var get = ( env.GetGlobal( "weapons" ) as LuaTable )?.RawGetStr( "Get" );
		if ( get is null || LuaOps.Call1( get, s.ClassName ) is not LuaTable table ) return null;
		var e = new LuaEntity( s.Swep.GameObject );
		e.ClassName = s.ClassName;
		e.Swep = s;
		e.Shared = s.Ent;
		e.Lib = null;
		GmcModels.AddDt( e, env );
		e.Index = s.Ent.Index;
		int pos = -1;
		while ( ( pos = table.NextPosition( pos ) ) >= 0 ) e.Fields.RawSet( table.KeyAt( pos ), table.ValueAt( pos ) );
		e.Fields.RawSet( "Weapon", e );
		s.Client = e;
		s.ClientErrors.Clear();
		Call( s, "SetupDataTables" );
		Call( s, "Initialize" );
		return e;
	}

	public static bool Has( GmcSwepInst s, string fn ) => s.Client is not null && s.Client.Fields.RawGetStr( fn ) is not null;

	public static object[] Call( GmcSwepInst s, string fn ) => Call( s, fn, new object[] { s.Client } );

	/// <summary>Runs one of its functions as the client would: what it does to the world is left to the server's run (GmcWeapons.State.Client).</summary>
	public static object[] Call( GmcSwepInst s, string fn, object[] args )
	{
		var e = s.Client;
		var f = e?.Fields.RawGetStr( fn );
		if ( f is null ) return LuaOps.Empty;
		if ( s.ClientErrors.TryGetValue( fn, out var bad ) && bad >= 5 ) return LuaOps.Empty;      // it won't get better
		e.Fields.RawSet( "Owner", s.Ent.Fields.RawGetStr( "Owner" ) );
		e.Fields.RawSet( "_owner", s.Ent.Fields.RawGetStr( "_owner" ) );
		var st = GmcWeapons.State;
		bool was = st.Client;
		st.Client = true;
		GmcDraw.State.W = s.ClientW; GmcDraw.State.H = s.ClientH;
		try { return LuaOps.Call( f, args ); }
		catch ( LuaError err )
		{
			s.ClientErrors[fn] = bad + 1;
			var msg = s.ClassName + ":" + fn + " (client): " + err.Traceback();
			if ( bad == 0 ) { GmcState.Box.Errors.Add( msg ); Log.Warning( "[gmodcompat] " + msg ); }
			return LuaOps.Empty;
		}
		finally { st.Client = was; GmcDraw.State.W = 0; GmcDraw.State.H = 0; }
	}
}

/// <summary>What the held weapon does to its holder's view, worked out by the host every frame.</summary>
public static class GmcSight
{
	/// <summary>GMod's default field of view. ply:SetFOV numbers are read against it, so zoom is the same at any FOV preference.</summary>
	public const float DefaultFov = 75f;

	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	// Lua divides by zero without complaint (75 / ScopeZoom with no zoom set): one infinite number here would leave the player's view broken for good.
	static bool Finite( double d ) => d > -1e6 && d < 1e6;
	static double N( object v, double def ) => LuaOps.ToNumberObj( v ) is double d && Finite( d ) ? d : def;

	/// <summary>ply:SetFOV( fov, seconds ); 0 is back to normal.</summary>
	public static void SetFov( GmcSwepInst s, double fov, double time )
	{
		if ( !( fov > 0 && fov < 180 ) ) fov = 75;
		if ( !Finite( time ) ) time = 0;
		if ( fov == s.FovTo ) return;
		s.FovFrom = FovNow( s );
		s.FovTo = fov;
		s.FovStart = GmcApi.State.Now;
		s.FovTime = time;
	}

	public static double FovNow( GmcSwepInst s )
	{
		double t = s.FovTime <= 0 ? 1 : Math.Min( 1, Math.Max( 0, ( GmcApi.State.Now - s.FovStart ) / s.FovTime ) );
		return s.FovFrom + ( s.FovTo - s.FovFrom ) * t * t * ( 3 - 2 * t );
	}

	/// <summary>Drawn or put away: nothing of the last use of the sights is left.</summary>
	public static void Reset( GmcSwepInst s )
	{
		s.FovFrom = s.FovTo = 75; s.FovTime = 0;
		s.HideView = false;
		var w = s.Swep;
		if ( w is null || !w.IsValid() || w.LookAim == 75f && !w.LookHide && w.LookSightPos == Vector3.Zero && w.LookHud == "" ) return;
		w.LookTilt = Rotation.Identity; w.LookViewFov = 0f;
		w.LookAim = 75f; w.LookHide = false; w.LookSightPos = Vector3.Zero; w.LookSightRot = Rotation.Identity; w.LookHud = "";
		GmcLooks.Of( w ).Hud = null;
	}

	public static void Update( GmcSwepInst s, Player player )
	{
		var w = s.Swep;
		var c = GmcClient.Of( s );
		double fov = FovNow( s );
		if ( c is null ) { Set( w, fov, Vector3.Zero, Rotation.Identity, s.HideView ); return; }
		var f = c.Fields;
		var vt = GmcClient.Call( s, "TranslateFOV", new object[] { c, fov } );
		fov = Math.Clamp( N( LuaOps.At( vt, 0 ), fov ), 1, 170 );
		var tilt = Rotation.Identity;
		if ( GmcClient.Has( s, "CalcView" ) )
		{
			// SWEP:CalcView( ply, pos, ang, fov ). Its angles and field of view are used; a moved eye is not (few weapons do that).
			var eye = player.EyeTransform;
			var ea = GmcCalls.Euler( eye.Rotation );
			var cv = GmcClient.Call( s, "CalcView", new object[] { c, GmcWorld.Wrap( player.GameObject ), V( eye.Position ), new LuaAng( ea.pitch, ea.yaw, ea.roll ), fov } );
			if ( LuaOps.At( cv, 1 ) is LuaAng ca && Finite( ca.P ) && Finite( ca.Y ) && Finite( ca.R ) ) tilt = Rotation.From( ea.pitch, ea.yaw, ea.roll ).Inverse * Rotation.From( (float)ca.P, (float)ca.Y, (float)ca.R );
			fov = Math.Clamp( N( LuaOps.At( cv, 2 ), fov ), 1, 170 );
		}
		if ( w.LookTilt != tilt ) w.LookTilt = tilt;
		bool hide = s.HideView || GmcClient.Has( s, "ShouldDrawViewModel" ) && LuaOps.At( GmcClient.Call( s, "ShouldDrawViewModel" ), 0 ) is bool show && !show;
		Place( s, c, player, out var pos, out var rot );
		Set( w, fov, pos, rot, hide );

		float turn = (float)Math.Clamp( N( LuaOps.At( GmcClient.Call( s, "AdjustMouseSensitivity" ), 0 ), fov / 75 ), 0.01, 4 );      // the engine's own rule when the weapon has none
		float sway = (float)Math.Clamp( N( f.RawGetStr( "SwayScale" ), 1 ), 0, 3 ), bob = (float)Math.Clamp( N( f.RawGetStr( "BobScale" ), 1 ), 0, 3 );
		if ( w.LookTurn != turn ) w.LookTurn = turn;
		if ( w.LookSway != sway ) w.LookSway = sway;
		if ( w.LookBob != bob ) w.LookBob = bob;
		Hud( s, c, w );
	}

	static void Set( LuaSwep w, double fov, Vector3 pos, Rotation rot, bool hide )
	{
		if ( w.LookAim != (float)fov ) w.LookAim = (float)fov;
		if ( w.LookSightPos != pos ) w.LookSightPos = pos;
		if ( w.LookSightRot != rot ) w.LookSightRot = rot;
		if ( w.LookHide != hide ) w.LookHide = hide;
	}

	/// <summary>Where GetViewModelPosition / CalcViewModelView put the view model, relative to the eye.</summary>
	static void Place( GmcSwepInst s, LuaEntity c, Player player, out Vector3 pos, out Rotation rot )
	{
		var eye = player.EyeTransform;
		var an = GmcCalls.Euler( eye.Rotation );
		var p0 = V( eye.Position );
		var a0 = new LuaAng( an.pitch, an.yaw, an.roll );
		var p = p0; var a = a0;
		Take( GmcClient.Call( s, "GetViewModelPosition", new object[] { c, p0.Copy(), a0.Copy() } ), ref p, ref a );
		if ( GmcClient.Has( s, "CalcViewModelView" ) )
			Take( GmcClient.Call( s, "CalcViewModelView", new object[] { c, GmcWeapons.ViewModelOf( GmcState.Box.ClientEnv, GmcWorld.Wrap( player.GameObject ), 0 ), p0.Copy(), a0.Copy(), p.Copy(), a.Copy() } ), ref p, ref a );
		var back = Rotation.From( (float)a0.P, (float)a0.Y, (float)a0.R ).Inverse;
		pos = back * new Vector3( (float)( p.X - p0.X ), (float)( p.Y - p0.Y ), (float)( p.Z - p0.Z ) );
		rot = back * Rotation.From( (float)a.P, (float)a.Y, (float)a.R );
	}

	static void Take( object[] r, ref LuaVec p, ref LuaAng a )
	{
		if ( LuaOps.At( r, 0 ) is LuaVec v && Finite( v.X ) && Finite( v.Y ) && Finite( v.Z ) ) p = v;
		if ( LuaOps.At( r, 1 ) is LuaAng n && Finite( n.P ) && Finite( n.Y ) && Finite( n.R ) ) a = n;
	}

	/// <summary>Runs DrawHUD and keeps what it drew; says whether the engine's crosshair shows.</summary>
	static void Hud( GmcSwepInst s, LuaEntity c, LuaSwep w )
	{
		var ops = new List<GmcHudOp>();
		var d = GmcDraw.State;
		d.Ops = ops; d.Mat = null; d.Color = Color.White; d.TextColor = Color.White;
		bool own = false;
		try
		{
			if ( GmcClient.Has( s, "DoDrawCrosshair" ) )
				own = LuaOps.Truthy( LuaOps.At( GmcClient.Call( s, "DoDrawCrosshair", new object[] { c, s.ClientW / 2, s.ClientH / 2 } ), 0 ) );
			GmcClient.Call( s, "DrawHUDBackground" );
			GmcClient.Call( s, "DrawHUD" );
		}
		finally { d.Ops = null; }
		if ( !GmcSwep.RemoteHeld( s ) ) GmcEngine.HudPaint( ops );
		bool cross = !own && LuaOps.Truthy( c.Fields.RawGetStr( "DrawCrosshair" ) );
		if ( w.LookCross != cross ) w.LookCross = cross;
		if ( !GmcSwep.RemoteHeld( s ) ) { var look = GmcLooks.Of( w ); look.Hud = ops; look.HudW = s.ClientW; look.HudH = s.ClientH; return; }
		var text = GmcDraw.ToText( ops );
		if ( w.LookHud != text ) w.LookHud = text;
	}

	/// <summary>A camera field of view (degrees) as the zoom fov narrows it.</summary>
	public static float Zoomed( float camera, float fov )
	{
		if ( fov == 75f ) return camera;
		float ratio = MathF.Tan( fov * GmcK.PiF / 360f ) / MathF.Tan( 75f * GmcK.PiF / 360f );
		return MathF.Atan( MathF.Tan( camera * GmcK.PiF / 360f ) * ratio ) * 360f / GmcK.PiF;
	}
}
