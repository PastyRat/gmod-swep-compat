/// <summary>The clock and the frame count: read twice, they give the average frame time.</summary>
public static class GmcFrames
{
	public static string Now() => GmcModels.State.Frame + " " + Math.Round( GmcApi.Sys.Elapsed.TotalMilliseconds );
}

/// <summary>What the held weapon's client side says about itself.</summary>
public static class GmcClientCheck
{
	static string Text( object v ) => v is LuaVec p ? "(" + Math.Round( p.X, 2 ) + " " + Math.Round( p.Y, 2 ) + " " + Math.Round( p.Z, 2 ) + ")" : v is LuaAng a ? "[" + Math.Round( a.P, 2 ) + " " + Math.Round( a.Y, 2 ) + " " + Math.Round( a.R, 2 ) + "]" : LuaOps.ToStringRaw( v ) ?? LuaOps.TypeName( v );

	/// <summary>Calls "Method" on the client's (or "sv:Method" on the server's) instance, or reads that field; lists the errors its hooks had.</summary>
	public static string Ask( string names )
	{
		GmcSwepInst s = null;
		foreach ( var x in GmcWeapons.State.Insts.Values ) if ( x.Deployed && x.Client is not null ) s = x;
		if ( s is null ) return "no Lua weapon in hand";
		var text = s.ClassName;
		foreach ( var p in s.ClientErrors ) text += " | errors " + p.Key + " x" + p.Value;
		foreach ( var n in names.Split( ',' ) ) text += "\n" + n + " = " + One( s, n );
		return text;
	}

	/// <summary>A global of the client state, dots for fields: "render.SetBlend", "GAMEMODE.Name".</summary>
	public static string Global( string path )
	{
		object v = GmcState.Box.ClientEnv.G;
		foreach ( var k in path.Split( '.' ) ) v = LuaOps.Index( v, k );
		return Text( v ) + Inside( v );
	}

	/// <summary>The same for a field path of the held weapon: "Primary.Ammo". A number is an index.</summary>
	public static string Path( string path )
	{
		object v = null;
		foreach ( var x in GmcWeapons.State.Insts.Values ) if ( x.Deployed && x.Client is not null ) v = x.Client;
		foreach ( var k in path.Split( '.' ) ) v = LuaOps.Index( v, double.TryParse( k, out var n ) ? n : (object)k );
		return Text( v ) + Inside( v );
	}

	static string One( GmcSwepInst s, string name )
	{
		bool server = name.StartsWith( "sv:" );
		var e = server ? s.Ent : s.Client;
		var parts = ( server ? name.Substring( 3 ) : name ).Split( ' ' );
		GmcWeapons.State.Client = !server;
		try
		{
			var v = e.Field( parts[0] );
			if ( v is not LuaFunction f ) return Text( v ) + Inside( v );
			var args = new object[parts.Length];
			args[0] = e;
			for ( int i = 1; i < parts.Length; i++ ) args[i] = parts[i] == "true" ? LuaOps.True : parts[i] == "eye" ? new LuaVec( 0, 0, 0 ) : parts[i] == "ang" ? new LuaAng( 0, 0, 0 ) : (object)parts[i];
			var text = "";
			foreach ( var r in LuaOps.Call( f, args ) ) text += ( text == "" ? "" : ", " ) + Text( r ) + Inside( r );
			return text;
		}
		catch ( LuaError err ) { return "ERROR " + err.Traceback(); }
		finally { GmcWeapons.State.Client = false; }
	}

	static string Inside( object v )
	{
		if ( v is not LuaTable t ) return "";
		var text = " {";
		int n = 0;
		for ( int p = t.NextPosition( -1 ); p >= 0 && n < 40; p = t.NextPosition( p ) ) { n++; text += " " + LuaOps.ToStringRaw( t.KeyAt( p ) ) + "=" + Text( t.ValueAt( p ) ); }
		return text + " }";
	}
}

/// <summary>The models Lua has drawn with the view model this frame, and the pictures on their lenses.</summary>
public static class GmcLensCheck
{
	public static string Report()
	{
		var st = GmcModels.State;
		var text = "frame " + st.Frame + " scope camera used " + st.CamUsed + " fov " + st.CamFov + " target " + ( st.Target is not null );
		foreach ( var e in st.All.ToList() )
		{
			var c = e.Cs;
			if ( c is null || c.Go is null || !c.Go.IsValid() || !c.Go.Enabled ) continue;
			text += "\n" + c.Path + " drawn " + c.Drawn + " mats=" + string.Join( ",", GmcModels.Skel( c.Path )?.Materials ?? new string[0] ) + " subs=" + string.Join( ",", c.SubMats.Select( x => x.Key + ":" + x.Value ) );
			if ( c.LensTex is not null ) text += " LENS " + c.LensIndex + " " + c.LensTex + " " + Pic( GmcRender.PicOf( c.LensTex ) );
			if ( c.Lens.Quads.Count > 0 ) text += " RETICLE " + c.LensDrawn + " " + Pic( c.Lens );
		}
		return text;
	}

	static string Pic( GmcPic p )
	{
		if ( p is null ) return "no picture";
		var text = "view=" + p.View + " fov=" + p.Fov + " dark=" + p.Dark;
		foreach ( var q in p.Quads ) text += " [" + q.Tex + ( q.Tex == "" || GmcDraw.Load( q.Tex ) is not null ? "" : " MISSING" ) + " " + Math.Round( q.X, 2 ) + "," + Math.Round( q.Y, 2 ) + " size " + Math.Round( q.Ax, 2 ) + "," + Math.Round( q.By, 2 ) + " a=" + q.Color.a + "]";
		return text;
	}
}

public static class GmcMissing
{
	/// <summary>Which of these (comma-separated) no metatable has; "lib.name" is looked up in the globals.</summary>
	public static string Of( string names )
	{
		var env = GmcState.Box.ClientEnv;
		var find = env.GetGlobal( "FindMetaTable" );
		var metas = new List<LuaTable>();
		foreach ( var m in "Entity,Player,Weapon,NPC,PhysObj,CTakeDamageInfo,CEffectData,CLuaEmitter,CLuaParticle,CSEnt,Vector,Angle,VMatrix,CUserCmd,CMoveData,IMaterial,ITexture,File,ConVar,CSoundPatch,CNewParticleEffect,ProjectedTexture".Split( ',' ) )
			if ( LuaOps.Call1( find, m ) is LuaTable t ) metas.Add( t );
		var missing = "";
		foreach ( var n in names.Split( ',' ) ) if ( !Has( env, metas, n ) ) missing += n + " ";
		return metas.Count + " metatables; missing: " + missing;
	}

	static bool Has( LuaEnv env, List<LuaTable> metas, string n )
	{
		int dot = n.IndexOf( '.' );
		if ( dot > 0 ) return env.GetGlobal( n.Substring( 0, dot ) ) is LuaTable lib && LuaOps.Index( lib, n.Substring( dot + 1 ) ) is not null;
		foreach ( var m in metas ) if ( LuaOps.Index( m, n ) is not null ) return true;
		return false;
	}
}
