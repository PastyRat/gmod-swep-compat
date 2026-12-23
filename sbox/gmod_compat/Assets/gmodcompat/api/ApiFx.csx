//
// What Lua asks of engine classes and the client's effects: env_explosion, env_fire and particle systems made with ents.Create,
// prop_physics made by Lua, an addon's own effects (lua/effects, util.Effect), ParticleEmitter, and the HUDPaint hook.
// Ids 1100+. Runs on the host: guests don't see Lua's own particles or fires.
//

/// <summary>One entity of an engine class (env_fire ...) or a delayed input to an entity.</summary>
public sealed class GmcPoint
{
	public LuaEntity Ent;
	public string Input = "";            // waiting for At
	public double At, NextBurn, EndAt;
	public bool Lit;
	public GameObject Fx;
}

public sealed class GmcParticle
{
	public GameObject Go;
	public SpriteRenderer Sprite;
	public Vector3 Vel, Gravity;
	public double Born, Life = 1, StartAlpha = 255, EndAlpha, StartSize = 5, EndSize = 5, Air, Bounce, Roll, RollDelta;
	public Color Color = Color.White;
	public bool Collide;
}

/// <summary>A running Lua effect: kept while its Think returns true.</summary>
public sealed class GmcLuaEffect
{
	public string Name;
	public LuaEntity Ent;
}

public sealed class GmcFxState
{
	public readonly Dictionary<LuaEntity, GmcPoint> Lit = new();
	public readonly List<GmcPoint> Waiting = new();
	public readonly List<GmcParticle> Particles = new();
	public readonly List<GmcLuaEffect> Running = new();
	public readonly Dictionary<string, LuaTable> Effects = new();          // lower-case name -> its EFFECT table
	public readonly Dictionary<string, int> EffectErrors = new();
	public readonly Dictionary<object, int> HudErrors = new();
	public readonly Dictionary<string, Sprite> Sprites = new();
	public bool Painted;
	public int EffectsRun, ParticlesMade, FiresLit;        // for tests
}

public static class GmcEngine
{
	public static readonly GmcFxState State = new GmcFxState();
	static readonly LuaTable EmitterMeta = new LuaTable();
	static readonly LuaTable ParticleMeta = new LuaTable();

	static object[] R( object v ) => new object[] { v };
	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 V3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );

	static void Methods( LuaTable meta, LuaEnv env, string[] names, int id )
	{
		var t = new LuaTable();
		foreach ( var n in names ) t.RawSet( n, new GmcNative( env, id, n ) );
		meta.RawSet( "__index", t );
	}

	public static void Install( LuaEnv env, LuaTable ent )
	{
		ent.RawSet( "SetKeyValue", new GmcNative( env, 1100, "SetKeyValue" ) );
		if ( env.Realm == "server" ) return;
		// A new load, in a new play session: what the last one had running went with its scene.
		State.Lit.Clear(); State.Waiting.Clear(); State.Particles.Clear(); State.Running.Clear();
		State.Effects.Clear(); State.EffectErrors.Clear(); State.HudErrors.Clear();
		Methods( EmitterMeta, env, new[] { "Add", "Finish", "SetPos", "GetPos", "SetNoDraw", "SetNearClip", "SetParticleCullRadius", "Draw", "GetNumActiveParticles", "IsValid", "SetBBox", "Is3D" }, 1101 );
		Methods( ParticleMeta, env, new[] { "SetVelocity", "GetVelocity", "SetGravity", "SetDieTime", "SetLifeTime", "SetStartAlpha", "SetEndAlpha", "SetStartSize", "SetEndSize", "SetColor", "SetRoll", "SetRollDelta",
			"SetAirResistance", "SetCollide", "SetBounce", "SetPos", "GetPos", "SetStartLength", "SetEndLength", "SetAngles", "SetAngleVelocity", "SetLighting", "SetNextThink", "SetThinkFunction",
			"SetCollideCallback", "SetVelocityScale", "SetMaterial" }, 1102 );
		env.G.RawSet( "ParticleEmitter", new GmcNative( env, 1103, "ParticleEmitter" ) );
		if ( env.G.RawGetStr( "DrawMotionBlur" ) is null ) env.G.RawSet( "DrawMotionBlur", new GmcNative( env, 899, "DrawMotionBlur" ) );
		( env.G.RawGetStr( "effects" ) as LuaTable )?.RawSet( "Register", new GmcNative( env, 1104, "Register" ) );
	}

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		if ( id == 1100 ) { KeyValue( a ); return LuaOps.Empty; }
		if ( id == 1101 ) return Emitter( f, a );
		if ( id == 1102 ) return Particle( f, a );
		if ( id == 1103 )
		{
			var t = new LuaTable();
			t.RawSet( "\u0001pos", LuaOps.At( a, 0 ) as LuaVec ?? new LuaVec( 0, 0, 0 ) );
			t.Meta = EmitterMeta;
			return R( t );
		}
		if ( id == 1104 && LuaOps.At( a, 0 ) is LuaTable e && LuaOps.At( a, 1 ) is string name ) State.Effects[name.ToLowerInvariant()] = e;
		return LuaOps.Empty;
	}

	// ---- engine classes --------------------------------------------------------------------

	static bool IsProp( string cls ) => cls == "prop_physics" || cls == "prop_physics_multiplayer" || cls == "prop_physics_override";

	/// <summary>ents.Create( "prop_physics" ): a scripted entity without any Lua of its own, so models and PhysObj work. Null for other classes.</summary>
	public static LuaEntity Create( LuaEnv env, string cls ) => IsProp( cls ) ? GmcEnts.Make( env, cls, new LuaTable() ) : null;

	/// <summary>ent:Spawn() on one of them.</summary>
	public static void Spawned( GmcEntInst inst )
	{
		if ( !IsProp( inst.ClassName ) ) return;
		inst.Physics = true;
		GmcPhys.Build( inst.Ent, null );
	}

	/// <summary>ent:SetKeyValue( key, value ): kept for the engine classes, and told to ENT:KeyValue.</summary>
	static void KeyValue( object[] a )
	{
		if ( LuaOps.At( a, 0 ) is not LuaEntity e || LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ) is not { } key ) return;
		var value = LuaOps.ToStringRaw( LuaOps.At( a, 2 ) );
		e.Fields.RawSet( "_kv_" + key.ToLowerInvariant(), value );
		if ( e.Scripted is not null ) GmcEnts.Call( e.Scripted, "KeyValue", key, value );
	}

	static double Key( LuaEntity e, string key, double def ) => LuaOps.ToNumberObj( e.Fields.RawGetStr( "_kv_" + key ) ) is double d ? d : def;

	/// <summary>ent:Fire( input, param, delay ) on anything but a scripted entity's "kill" (GmcPhys keeps that).</summary>
	public static void Fire( LuaEntity e, string input, double delay )
	{
		if ( delay <= 0 ) { Do( e, input ); return; }
		State.Waiting.Add( new GmcPoint { Ent = e, Input = input, At = GmcApi.State.Now + delay } );
	}

	static void Do( LuaEntity e, string input )
	{
		if ( !e.Alive || e.IsPlayerEnt ) return;
		if ( input == "kill" ) { e.Go.Destroy(); return; }
		if ( e.ClassName == "env_explosion" && input == "explode" ) Explode( e );
		else if ( e.ClassName == "env_fire" && ( input == "startfire" || input == "enable" ) ) Light( e );
		else if ( e.ClassName == "env_fire" && ( input == "extinguish" || input == "disable" || input == "extinguishtemporary" ) ) PutOut( e );
		else if ( e.ClassName == "info_particle_system" && input == "start" ) Particles( e );
	}

	/// <summary>Looks and sound; damage only when iMagnitude was set (without it, as in Source, it does none).</summary>
	static void Explode( LuaEntity e )
	{
		Boom( e.Go.WorldPosition );
		double power = Key( e, "imagnitude", 0 ), radius = Key( e, "iradiusoverride", 0 );
		if ( power > 0 ) GmcWeapons.Blast( e.Go.WorldPosition, radius > 0 ? radius : power * 2.5, power, e.Fields.RawGetStr( "_owner" ) as LuaEntity, e );
		if ( ( (int)Key( e, "spawnflags", 0 ) & 2 ) == 0 ) e.Go.Destroy();      // SF_ENVEXPLOSION_REPEATABLE
	}

	public static void Boom( Vector3 at )
	{
		Explosion.Spawn( new ExplosionEvent { Position = at, Rotation = Rotation.Identity, Radius = 1f, Damage = 0f, ForceScale = 0f } );
		GmcWorld.State.Explosions++;
	}

	/// <summary>Source's own particle systems (.pcf) can't be shown; the stock explosion stands in for one that is an explosion.</summary>
	static void Particles( LuaEntity e )
	{
		var name = ( LuaOps.ToStringRaw( e.Fields.RawGetStr( "_kv_effect_name" ) ) ?? "" ).ToLowerInvariant();
		if ( name.Contains( "explo" ) ) Boom( e.Go.WorldPosition );
	}

	static void Light( LuaEntity e )
	{
		if ( State.Lit.ContainsKey( e ) ) return;
		int flags = (int)Key( e, "spawnflags", 0 );
		if ( ( flags & 16 ) == 0 )      // SF_FIRE_DONT_DROP
		{
			var at = e.Go.WorldPosition + Vector3.Up * 16f;
			var tr = Game.ActiveScene.Trace.Ray( at, at + Vector3.Down * 1024f ).WithTag( "world" ).Run();
			if ( tr.Hit ) e.Go.WorldPosition = tr.HitPosition;
		}
		double fuel = Key( e, "health", 0 );
		var p = new GmcPoint { Ent = e, Lit = true, NextBurn = GmcApi.State.Now + Game.Random.Float( 0f, 0.5f ), EndAt = fuel > 0 && ( flags & 1 ) == 0 ? GmcApi.State.Now + fuel : 0 };
		State.Lit[e] = p;
		State.FiresLit++;
		Flames( p, (float)Key( e, "firesize", 64 ) );
	}

	/// <summary>Fires are laid down in dozens on top of each other: one that would burn inside another's flames shows none of its own.</summary>
	static void Flames( GmcPoint p, float size )
	{
		var at = p.Ent.Go.WorldPosition;
		bool light = true;
		foreach ( var o in State.Lit.Values )
		{
			if ( o.Fx is null || !o.Fx.IsValid() ) continue;
			float d = ( o.Fx.WorldPosition - at ).Length;
			if ( d < size * 0.5f ) return;
			if ( d < size * 2.5f ) light = false;
		}
		var prefab = GameObject.GetPrefab( "particles/fire.prefab" );
		if ( prefab is null ) return;
		p.Fx = prefab.Clone( at );
		p.Fx.SetParent( p.Ent.Go, true );
		if ( !light ) foreach ( var l in p.Fx.GetComponentsInChildren<ParticleLightRenderer>( true ) ) l.Enabled = false;
	}

	static void PutOut( LuaEntity e )
	{
		if ( !State.Lit.TryGetValue( e, out var p ) ) return;
		State.Lit.Remove( e );
		if ( p.Fx is not null && p.Fx.IsValid() ) p.Fx.Destroy();
	}

	/// <summary>Burns what stands in the flames: damagescale points a second, dealt twice a second.</summary>
	static void Burn( GmcPoint p )
	{
		double now = GmcApi.State.Now;
		if ( now < p.NextBurn ) return;
		p.NextBurn = now + 0.5;
		var e = p.Ent;
		float size = (float)Key( e, "firesize", 64 );
		var at = e.Go.WorldPosition;
		var owner = e.Fields.RawGetStr( "_owner" ) as LuaEntity;
		var seen = new HashSet<LuaEntity>();
		foreach ( var go in Game.ActiveScene.FindInPhysics( new Sphere( at + Vector3.Up * size * 0.4f, size * 0.5f ) ).ToList() )
		{
			var target = GmcWorld.EntOf( go );
			if ( target.Alive && seen.Add( target ) ) GmcWorld.ApplyDamage( target, Math.Max( 1, Key( e, "damagescale", 1 ) ) * 0.5, owner, e, 8 );
		}
	}

	// ---- effects ---------------------------------------------------------------------------

	/// <summary>util.Effect( name, data ) for an effect of an addon: runs its Init as the client. False when there is none of that name.</summary>
	public static bool RunEffect( string name, LuaTable data )
	{
		if ( !State.Effects.TryGetValue( name, out var table ) ) return false;
		if ( State.EffectErrors.TryGetValue( name, out var bad ) && bad >= 3 ) return true;
		State.EffectsRun++;
		var go = new GameObject( true, name );
		go.NetworkMode = NetworkMode.Never;
		if ( data.RawGetStr( "\u0001Origin" ) is LuaVec at ) go.WorldPosition = V3( at );
		var e = GmcWorld.Wrap( go );
		e.ClassName = "class CLuaEffect";
		int pos = -1;
		while ( ( pos = table.NextPosition( pos ) ) >= 0 ) e.Fields.RawSet( table.KeyAt( pos ), table.ValueAt( pos ) );
		e.Fields.RawSet( "Entity", e );
		var fx = new GmcLuaEffect { Name = name, Ent = e };
		CallEffect( fx, "Init", data );
		if ( e.Alive && table.RawGetStr( "Think" ) is not null && State.Running.Count < 200 ) State.Running.Add( fx );
		else if ( e.Alive ) go.Destroy();
		return true;
	}

	static object CallEffect( GmcLuaEffect fx, string fn, object arg )
	{
		var f = fx.Ent.Fields.RawGetStr( fn );
		if ( f is null ) return null;
		var st = GmcWeapons.State;
		bool was = st.Client;
		st.Client = true;
		try { return LuaOps.At( LuaOps.Call( f, new object[] { fx.Ent, arg } ), 0 ); }
		catch ( LuaError err )
		{
			State.EffectErrors.TryGetValue( fx.Name, out var n );
			State.EffectErrors[fx.Name] = n + 1;
			if ( n == 0 ) Log.Info( "[gmodcompat] effect " + fx.Name + ":" + fn + ": " + err.Traceback() );      // only looks: the weapon works without it
			return null;
		}
		finally { st.Client = was; }
	}

	static object[] Emitter( GmcNative f, object[] a )
	{
		if ( LuaOps.At( a, 0 ) is not LuaTable t ) return LuaOps.Empty;
		switch ( f.FnName )
		{
			case "Add": return R( AddParticle( LuaOps.At( a, 1 ), LuaOps.At( a, 2 ) as LuaVec ?? t.RawGetStr( "\u0001pos" ) as LuaVec ) );
			case "SetPos": t.RawSet( "\u0001pos", LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case "GetPos": return R( t.RawGetStr( "\u0001pos" ) );
			case "IsValid": return R( LuaOps.True );
			case "GetNumActiveParticles": return R( (double)State.Particles.Count );
		}
		return LuaOps.Empty;
	}

	static LuaTable AddParticle( object material, LuaVec at )
	{
		var name = material is LuaTable m ? m.RawGetStr( "\u0001mat" ) as string : LuaOps.ToStringRaw( material );
		var p = new GmcParticle { Born = GmcApi.State.Now };
		var mat = GmcDraw.Find( name );
		if ( SpriteOf( mat ) is { } sprite )
		{
			if ( State.Particles.Count >= 300 ) { State.Particles[0].Go.Destroy(); State.Particles.RemoveAt( 0 ); }
			p.Go = new GameObject( true, "gmod_particle" );
			p.Go.NetworkMode = NetworkMode.Never;
			p.Go.WorldPosition = V3( at );
			p.Sprite = p.Go.Components.Create<SpriteRenderer>();
			p.Sprite.Sprite = sprite;
			p.Sprite.Additive = mat.Add;
			p.Sprite.Shadows = false;
			p.Sprite.Color = Color.Transparent;
			State.Particles.Add( p );
			State.ParticlesMade++;
		}
		var t = new LuaTable();
		t.RawSet( "\u0001particle", p );
		t.Meta = ParticleMeta;
		return t;
	}

	static Sprite SpriteOf( GmcMat mat )
	{
		if ( State.Sprites.TryGetValue( mat.Tex, out var have ) ) return have;
		var tex = GmcDraw.Load( mat.Tex );
		if ( tex is null ) return null;
		have = Sprite.FromTexture( tex );
		State.Sprites[mat.Tex] = have;
		return have;
	}

	static object[] Particle( GmcNative f, object[] a )
	{
		if ( ( LuaOps.At( a, 0 ) as LuaTable )?.RawGetStr( "\u0001particle" ) is not GmcParticle p ) return LuaOps.Empty;
		bool shown = p.Go is not null && p.Go.IsValid();
		switch ( f.FnName )
		{
			case "SetVelocity": p.Vel = V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case "GetVelocity": return R( V( p.Vel ) );
			case "SetGravity": p.Gravity = V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case "SetPos": if ( shown ) p.Go.WorldPosition = V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case "GetPos": return R( shown ? V( p.Go.WorldPosition ) : new LuaVec( 0, 0, 0 ) );
			case "SetCollide": p.Collide = LuaOps.Truthy( LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case "SetColor": p.Color = new Color( (float)GmcMath.Num( a, 1, 255 ) / 255f, (float)GmcMath.Num( a, 2, 255 ) / 255f, (float)GmcMath.Num( a, 3, 255 ) / 255f ); return LuaOps.Empty;
		}
		if ( LuaOps.ToNumberObj( LuaOps.At( a, 1 ) ) is not double v ) return LuaOps.Empty;
		switch ( f.FnName )
		{
			case "SetDieTime": p.Life = v; break;
			case "SetLifeTime": p.Born = GmcApi.State.Now - v; break;
			case "SetStartAlpha": p.StartAlpha = v; break;
			case "SetEndAlpha": p.EndAlpha = v; break;
			case "SetStartSize": p.StartSize = v; break;
			case "SetEndSize": p.EndSize = v; break;
			case "SetRoll": p.Roll = v; break;
			case "SetRollDelta": p.RollDelta = v; break;
			case "SetAirResistance": p.Air = v; break;
			case "SetBounce": p.Bounce = v; break;
		}
		return LuaOps.Empty;
	}

	/// <summary>Moves and fades one particle; false once it is over.</summary>
	static bool Move( GmcParticle p, float dt )
	{
		if ( !p.Go.IsValid() ) return false;
		double t = p.Life <= 0 ? 1 : ( GmcApi.State.Now - p.Born ) / p.Life;
		if ( t >= 1 || t < 0 ) { p.Go.Destroy(); return false; }
		p.Vel += p.Gravity * dt;
		if ( p.Air > 0 ) p.Vel *= (float)Math.Max( 0, 1 - p.Air * 0.01 * dt );
		if ( p.Vel != Vector3.Zero )
		{
			var from = p.Go.WorldPosition;
			var to = from + p.Vel * dt;
			if ( p.Collide )
			{
				var tr = Game.ActiveScene.Trace.Ray( from, to ).WithTag( "world" ).Run();
				if ( tr.Hit ) { to = tr.HitPosition + tr.Normal; p.Vel = Vector3.Reflect( p.Vel, tr.Normal ) * (float)p.Bounce; }
			}
			p.Go.WorldPosition = to;
		}
		// A Source particle's size is from its middle to its edge.
		float size = (float)( p.StartSize + ( p.EndSize - p.StartSize ) * t ) * 2f;
		p.Sprite.Size = new Vector2( size, size );
		p.Sprite.Color = p.Color.WithAlpha( (float)Math.Clamp( ( p.StartAlpha + ( p.EndAlpha - p.StartAlpha ) * t ) / 255, 0, 1 ) );
		if ( p.Roll != 0 || p.RollDelta != 0 ) p.Go.WorldRotation = Rotation.FromRoll( (float)( ( p.Roll + p.RollDelta * ( GmcApi.State.Now - p.Born ) ) * 180 / Math.PI ) );
		return true;
	}

	// ---- per frame -------------------------------------------------------------------------

	static void Due( int i )
	{
		var w = State.Waiting[i];
		if ( w.Ent.Alive && GmcApi.State.Now < w.At ) return;
		State.Waiting.RemoveAt( i );
		Do( w.Ent, w.Input );
	}

	static void Fires()
	{
		foreach ( var p in State.Lit.Values.ToList() )
		{
			if ( !p.Ent.Alive || p.EndAt > 0 && GmcApi.State.Now > p.EndAt ) PutOut( p.Ent );
			else Burn( p );
		}
	}

	static void EffectThink( int i )
	{
		var fx = State.Running[i];
		if ( fx.Ent.Alive && LuaOps.Truthy( CallEffect( fx, "Think", null ) ) ) return;
		State.Running.RemoveAt( i );
		if ( fx.Ent.Alive ) fx.Ent.Go.Destroy();
	}

	public static void Update()
	{
		for ( int i = State.Waiting.Count - 1; i >= 0; i-- ) Due( i );
		if ( State.Lit.Count > 0 ) Fires();
		for ( int i = State.Running.Count - 1; i >= 0; i-- ) EffectThink( i );
		for ( int i = State.Particles.Count - 1; i >= 0; i-- ) if ( !Move( State.Particles[i], Time.Delta ) ) State.Particles.RemoveAt( i );
		if ( LocalWeapon() is LuaSwep w && w.IsValid() ) { State.Painted = false; return; }      // GmcSight paints the hook together with the weapon's own HUD
		var ops = new List<GmcHudOp>();
		HudPaint( ops );
		if ( ops.Count > 0 || State.Painted ) GmcDraw.Paint( ops, Screen.Width, Screen.Height );
		State.Painted = ops.Count > 0;
	}

	static BaseInventoryItem LocalWeapon()
	{
		foreach ( var p in Game.ActiveScene.GetAllComponents<Player>() ) if ( !p.IsProxy ) return p.GetComponent<PlayerInventory>()?.ActiveWeapon;
		return null;
	}

	/// <summary>hook.Add( "HUDPaint", ... ): each hook by itself, so a broken one (dropped after 5 errors) doesn't take the others along.</summary>
	public static void HudPaint( List<GmcHudOp> into )
	{
		var env = GmcState.Box.ClientEnv;
		if ( env is null || ( env.GetGlobal( "hook" ) as LuaTable )?.RawGetStr( "GetTable" ) is not { } get ) return;
		if ( ( LuaOps.Call( get, LuaOps.Empty ) is { } all ? LuaOps.At( all, 0 ) as LuaTable : null )?.RawGetStr( "HUDPaint" ) is not LuaTable hooks ) return;
		var d = GmcDraw.State;
		var st = GmcWeapons.State;
		bool was = st.Client;
		st.Client = true;
		d.Ops = into; d.W = Screen.Width; d.H = Screen.Height; d.Mat = null; d.Color = Color.White; d.TextColor = Color.White;
		try
		{
			int pos = -1;
			while ( ( pos = hooks.NextPosition( pos ) ) >= 0 ) HudHook( hooks.KeyAt( pos ), hooks.ValueAt( pos ) );
		}
		finally { st.Client = was; d.Ops = null; d.W = 0; d.H = 0; }
	}

	static void HudHook( object key, object fn )
	{
		if ( key is null || fn is null || State.HudErrors.TryGetValue( fn, out var bad ) && bad >= 5 ) return;
		try { LuaOps.Call( fn, key is string ? LuaOps.Empty : new object[] { key } ); }
		catch ( LuaError e )
		{
			State.HudErrors.TryGetValue( fn, out var n );
			State.HudErrors[fn] = n + 1;
			if ( n > 0 ) return;
			var msg = "hook HUDPaint " + LuaOps.ToStringRaw( key ) + ": " + e.Traceback();
			GmcState.Box.Errors.Add( msg );
			Log.Warning( "[gmodcompat] " + msg );
		}
	}

	/// <summary>For tests.</summary>
	public static string Report() => "effects=" + State.EffectsRun + " particles made=" + State.ParticlesMade + " alive=" + State.Particles.Count + " fires lit=" + State.FiresLit + " burning=" + State.Lit.Count
		+ " flames=" + State.Lit.Values.Count( p => p.Fx is not null ) + " effect errors=" + string.Join( ",", State.EffectErrors.Select( p => p.Key + ":" + p.Value ) );
}
