//
// Physics and the entity methods projectiles need: PhysObj (a table backed by the entity's Rigidbody),
// PhysicsInit*, collision -> PhysicsCollide / StartTouch / Touch / EndTouch, damage to scripted entities
// (OnTakeDamage), Fire( "kill" ), data-table vars (GetDTFloat, NetworkVar), the world entity, and the
// few util.Effect names that have a stock Sandbox counterpart (explosions, tracers).
// Ids 800+. State lives on GmcEntInst / LuaEntity, so script reloads don't lose it.
//

public static class GmcPhys
{
	static readonly LuaTable ObjMethods = new LuaTable();
	static readonly LuaTable ObjMeta = new LuaTable();

	static void F( LuaTable t, LuaEnv env, string name, int id ) => t.RawSet( name, new GmcNative( env, id, name ) );
	static object[] R( object v ) => new object[] { v };
	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 V3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );

	public static void Install( LuaEnv env, LuaTable ent )
	{
		// ---- data tables: self:SetDTFloat( 0, x ) and NetworkVar share the same slots, as in GMod
		foreach ( var kind in new[] { "Int", "Float", "Bool", "String", "Vector", "Angle", "Entity" } )
		{
			F( ent, env, "GetDT" + kind, 800 );
			F( ent, env, "SetDT" + kind, 801 );
		}
		foreach ( var t in new[] { ent, GmcWeapons.Methods } )
		{
			F( t, env, "NetworkVar", 804 );
			F( t, env, "NetworkVarElement", 805 );
			F( t, env, "NetworkVarNotify", 899 );
		}

		// ---- entity methods
		string[] en = { "NearestPoint", "OBBCenter", "OBBMins", "OBBMaxs", "BodyTarget", "WaterLevel", "GetBloodColor", "GetSolid", "GetMoveType", "SetMoveType",
			"SetVelocity", "SetLocalVelocity", "SetAbsVelocity", "PhysicsInitBox", "PhysicsInitSphere", "PhysicsInit", "PhysicsInitStatic", "PhysicsDestroy", "PhysWake",
			"SetCollisionGroup", "GetCollisionGroup", "SetTrigger", "SetModelScale", "GetModelScale", "SetParent", "GetParent", "LookupAttachment", "GetAttachment", "Fire", "Input",
			"GetPhysicsObject", "IsInWorld", "IsWorld", "GetGroundEntity", "BoundingRadius", "WorldSpaceAABB" };
		for ( int i = 0; i < en.Length; i++ ) F( ent, env, en[i], 810 + i );
		foreach ( var n in new[] { "IsNextBot", "IsRagdoll", "IsOnFire", "IsEffect", "IsWidget", "IsConstrained", "IsPlayerHolding" } ) F( ent, env, n, 898 );
		foreach ( var n in new[] { "ResetSequenceInfo", "SetMoveCollide", "UseTriggerBounds", "SetRenderFX", "SetCollisionBounds", "SetCollisionBoundsWS", "SetBloodColor", "SetElasticity",
			"SetSaveValue", "FrameAdvance", "SetRenderBounds", "SetRenderBoundsWS", "TakePhysicsDamage", "AddFlags", "RemoveFlags", "SetLocalAngularVelocity", "SetPhysicsAttacker",
			"CollisionRulesChanged", "Extinguish", "Ignite", "RemoveCallOnRemove", "CallOnRemove", "EnableMatrix", "SetSubMaterial", "SetPoseParameter", "ClearPoseParameters", "SetBoneMatrix",
			"StartEngineTask", "ClearSchedule", "GetEnemy", "StartLoopingSound", "StopLoopingSound",
			"SetupBones", "InvalidateBoneCache", "DrawModel", "CreateShadow", "DestroyShadow" } )
			F( ent, env, n, 899 );

		// ---- bones, attachments and the parts of an animated model Lua asks about
		string[] bn = { "LookupBone", "GetBoneCount", "GetBoneName", "GetBoneParent", "GetBonePosition", "GetAttachments", "GetBoneMatrix",
			"ManipulateBoneScale", "ManipulateBonePosition", "ManipulateBoneAngles", "GetManipulateBoneScale", "GetManipulateBonePosition", "GetManipulateBoneAngles",
			"GetBodyGroups", "GetCycle", "GetPoseParameter", "GetNumPoseParameters", "GetBodygroup", "GetNumBodyGroups", "GetPlaybackRate", "GetSequence" };
		for ( int i = 0; i < bn.Length; i++ ) F( ent, env, bn[i], 960 + i );

		string[] xn = { "GetCollisionBounds", "GetRotatedAABB", "GetModelRadius", "IsLineOfSightClear", "GetChildren", "IsScripted" };
		F( ent, env, "DontDeleteOnRemove", 899 );
		for ( int i = 0; i < xn.Length; i++ ) F( ent, env, xn[i], 990 + i );

		// ---- physics object
		string[] pn = { "IsValid", "Wake", "Sleep", "EnableMotion", "EnableGravity", "SetMass", "GetMass", "SetVelocity", "SetVelocityInstantaneous", "AddVelocity", "GetVelocity",
			"ApplyForceCenter", "ApplyForceOffset", "SetDamping", "SetPos", "GetPos", "SetAngles", "GetAngles", "AddAngleVelocity", "SetAngleVelocity", "SetAngleVelocityInstantaneous",
			"GetAngleVelocity", "IsMoveable", "IsMotionEnabled", "IsGravityEnabled", "IsAsleep", "GetEntity", "GetMassCenter", "LocalToWorld", "WorldToLocal", "ApplyTorqueCenter" };
		for ( int i = 0; i < pn.Length; i++ ) F( ObjMethods, env, pn[i], 850 + i );
		foreach ( var n in new[] { "EnableCollisions", "SetMaterial", "SetBuoyancyRatio", "EnableDrag", "SetContents", "RecheckCollisionFilter", "SetDragCoefficient",
			"SetAngleDragCoefficient", "AddGameFlag", "ClearGameFlag", "SetInertia", "UpdateShadow", "ComputeShadowControl", "OutputDebugInfo" } ) F( ObjMethods, env, n, 899 );
		foreach ( var n in new[] { "HasGameFlag", "IsPenetrating", "IsDragEnabled", "IsCollisionEnabled" } ) F( ObjMethods, env, n, 898 );
		F( ObjMethods, env, "GetMaterial", 897 );
		ObjMeta.RawSet( "__index", ObjMethods );
		ObjMeta.RawSet( "MetaName", "PhysObj" );

		// ---- libraries and globals
		var util = env.G.RawGetStr( "util" ) as LuaTable;
		F( util, env, "Effect", 890 ); F( util, env, "Decal", 893 );
		var game = env.G.RawGetStr( "game" ) as LuaTable;
		F( game, env, "GetWorld", 891 );
		F( env.G, env, "EmitSound", 892 );
	}

	// ---- helpers ---------------------------------------------------------------------------

	static LuaEntity E( object[] a )
	{
		if ( LuaOps.At( a, 0 ) is LuaEntity e ) return e;
		throw new LuaError( "bad argument #1 (Entity expected, got " + LuaOps.TypeName( LuaOps.At( a, 0 ) ) + ")" );
	}

	static Rigidbody Body( LuaEntity e )
	{
		if ( e is null || !e.Alive ) return null;
		return e.Go.Components.Get<Rigidbody>( GmcK.Everything );
	}

	static LuaEntity ObjEnt( object[] a ) => ( LuaOps.At( a, 0 ) as LuaTable )?.RawGetStr( "\u0001ent" ) as LuaEntity;

	/// <summary>ent:GetPhysicsObject(): one table per entity; its IsValid is false without a rigidbody, as in GMod.</summary>
	public static LuaTable ObjectOf( LuaEntity e )
	{
		if ( e.Phys is not null ) { e.Phys.Meta = ObjMeta; return e.Phys; }
		var t = new LuaTable();
		t.RawSet( "\u0001ent", e );
		t.Meta = ObjMeta;
		e.Phys = t;
		return t;
	}

	static BBox BoundsOf( LuaEntity e ) => e.Go.GetBounds();

	static object DtDefault( string key )
	{
		// key is "_dt" + type + slot
		var c = key.Length > 3 ? key[3] : 'F';
		if ( c == 'B' ) return LuaOps.False;
		if ( c == 'S' ) return "";
		if ( c == 'V' ) return new LuaVec( 0, 0, 0 );
		if ( c == 'A' ) return new LuaAng( 0, 0, 0 );
		if ( c == 'E' ) return GmcWorld.State.Null;
		return 0.0;
	}

	public static object DtGet( LuaEntity e, string key )
	{
		var v = ( e.Shared ?? e ).Fields.RawGetStr( key );
		if ( v is null ) return DtDefault( key );
		if ( v is LuaVec vec ) return vec.Copy();
		return v;
	}

	public static void DtSet( LuaEntity e, string key, object v )
	{
		if ( e.Shared is not null ) return;      // the server's to change
		if ( key.StartsWith( "_dtInt" ) && v is double d ) v = Math.Truncate( d );
		if ( v is LuaVec vec ) v = vec.Copy();
		e.Fields.RawSet( key, v );
	}

	static string Slot( object v ) => v is double d ? ( (int)d ).ToString() : "0";

	// ---- bodies ----------------------------------------------------------------------------

	/// <summary>Gives a scripted entity its collider and rigidbody. Safe before the model has loaded: a small box stands in until it has.</summary>
	public static void Build( LuaEntity e, Model model )
	{
		var inst = e.Scripted;
		if ( inst is null || !inst.Physics || !e.Alive ) return;
		var go = e.Go;
		bool useModel = !inst.HasBox && model is not null && model.Physics is not null && model.Physics.Parts.Count > 0;
		if ( useModel )
		{
			var old = go.Components.Get<BoxCollider>();
			if ( old is not null ) old.Destroy();
			var c = go.Components.Get<ModelCollider>();
			if ( c is null ) c = go.Components.Create<ModelCollider>();
			c.Model = model;
		}
		else
		{
			var old = go.Components.Get<ModelCollider>();
			if ( old is not null ) old.Destroy();
			var c = go.Components.Get<BoxCollider>();
			if ( c is null ) c = go.Components.Create<BoxCollider>();
			var mins = inst.BoxMins;
			var maxs = inst.BoxMaxs;
			if ( !inst.HasBox )
			{
				mins = model is not null ? model.Bounds.Mins : new Vector3( -2, -2, -2 );
				maxs = model is not null ? model.Bounds.Maxs : new Vector3( 2, 2, 2 );
			}
			var size = maxs - mins;
			c.Center = ( mins + maxs ) * 0.5f;
			c.Scale = new Vector3( Math.Max( 1f, size.x ), Math.Max( 1f, size.y ), Math.Max( 1f, size.z ) );
		}
		var rb = go.Components.Get<Rigidbody>();
		if ( rb is null )
		{
			rb = go.Components.Create<Rigidbody>();
			rb.EnhancedCcd = true;   // bolts and rockets move far in one step
			rb.EnableImpactDamage = false;   // GMod addons deal their own damage on contact
		}
		if ( !inst.MassSet && model is not null && model.Physics is not null )
		{
			// The mass the model was made with (Source's .phy), not one guessed from its volume: throws are forces.
			float mass = 0;
			foreach ( var part in model.Physics.Parts ) mass += part.Mass;
			if ( mass > 0 ) rb.MassOverride = mass;
		}
		if ( inst.Static ) rb.MotionEnabled = false;
		ApplyTags( inst );
	}

	/// <summary>Collision groups that never collide with players in Source: debris, weapon, world...</summary>
	static bool SkipsPlayers( double group ) => group == 1 || group == 2 || group == 10 || group == 11 || group == 20;

	/// <summary>
	/// Sandbox's "bolt" tag turns contact with players into a trigger. Used for those groups, and for the first moments
	/// of a thrown entity, which starts inside its thrower.
	/// </summary>
	static void ApplyTags( GmcEntInst inst )
	{
		if ( inst.Comp is null || !inst.Comp.IsValid() ) return;
		inst.Comp.GameObject.Tags.Set( "bolt", SkipsPlayers( inst.Group ) || inst.Thrower is not null );
	}

	/// <summary>On Spawn: remembers a player the entity starts inside of (its thrower), so it doesn't hit them on the way out.</summary>
	public static void Spawned( GmcEntInst inst )
	{
		inst.SpawnTime = GmcApi.State.Now;
		inst.LastPos = inst.Ent.Go.WorldPosition;
		var at = inst.Ent.Go.WorldPosition;
		foreach ( var p in Game.ActiveScene.GetAllComponents<Player>() )
			if ( ( p.WorldPosition + Vector3.Up * 36f - at ).Length < 80f ) inst.Thrower = GmcWorld.Wrap( p.GameObject );
		ApplyTags( inst );
	}

	/// <summary>Per frame, from GmcEnts.Update: ends the thrower's grace, Touch, and a pending Fire( "kill" ).</summary>
	public static void Tick( GmcEntInst inst )
	{
		double now = GmcApi.State.Now;
		if ( inst.Thrower is not null && now - inst.SpawnTime > 0.4 ) { inst.Thrower = null; ApplyTags( inst ); }
		if ( inst.KillAt > 0 && now >= inst.KillAt ) { inst.Removing = true; inst.Ent.Go.Destroy(); return; }
		if ( inst.Touching.Count == 0 || inst.Ent.Fields.RawGetStr( "Touch" ) is null ) return;
		for ( int i = inst.Touching.Count - 1; i >= 0; i-- )
		{
			var other = inst.Touching[i];
			if ( !other.Alive ) { inst.Touching.RemoveAt( i ); continue; }
			GmcEnts.Call( inst, "Touch", other );
			if ( !inst.Ent.Alive ) return;
		}
	}

	// ---- collisions ------------------------------------------------------------------------

	static bool Ignored( GmcEntInst inst, LuaEntity other )
		=> other == inst.Ent || other == inst.Thrower || ( other.Alive && inst.Ent.Fields.RawGetStr( "_owner" ) as LuaEntity == other );

	static bool IsLiving( LuaEntity e ) => e.IsPlayerEnt || GmcWorld.IsNpc( e );

	static void StartTouch( GmcEntInst inst, LuaEntity other )
	{
		if ( other == GmcWorld.State.World || inst.Touching.Contains( other ) ) return;
		inst.Touching.Add( other );
		GmcEnts.Call( inst, "StartTouch", other );
	}

	public static void EndTouch( GmcEntInst inst, GameObject go )
	{
		if ( inst.Touching.Count == 0 ) return;
		var other = GmcWorld.EntOf( go );
		if ( inst.Touching.Remove( other ) && inst.Spawned ) GmcEnts.Call( inst, "EndTouch", other );
	}

	public static void Triggered( GmcEntInst inst, GameObject go )
	{
		if ( !inst.Spawned || inst.Removing ) return;
		var other = GmcWorld.EntOf( go );
		if ( Ignored( inst, other ) ) return;
		StartTouch( inst, other );
	}

	/// <summary>
	/// After each physics step: a body newly in contact, or a sudden change of velocity (a bounce that was over within the
	/// step), is a collision. The contact point and normal come from a trace along the velocity it had before.
	/// </summary>
	public static void Step( GmcEntInst inst )
	{
		if ( !inst.Spawned || !inst.Physics || inst.Removing || !inst.Ent.Alive ) return;
		var rb = inst.Ent.Go.Components.Get<Rigidbody>();
		if ( rb is null ) return;
		var was = inst.LastVel;
		var from = inst.LastPos;
		bool set = inst.VelSet;
		var now = rb.Velocity;
		float limit = (float)GmcModels.State.MaxSpeed;
		if ( now.Length > limit ) { now = now.Normal * limit; rb.Velocity = now; }
		inst.LastVel = now;
		inst.LastPos = rb.WorldPosition;
		inst.VelSet = false;

		var touching = new List<LuaEntity>();
		foreach ( var col in rb.Touching )
		{
			if ( col is null || !col.IsValid() || col.IsTrigger ) continue;
			var e = GmcWorld.EntOf( col.GameObject );
			if ( !Ignored( inst, e ) && !touching.Contains( e ) ) touching.Add( e );
		}
		for ( int i = inst.Contacts.Count - 1; i >= 0; i-- )
		{
			var gone = inst.Contacts[i];
			if ( touching.Contains( gone ) ) continue;
			inst.Contacts.RemoveAt( i );
			if ( inst.Touching.Remove( gone ) && gone.Alive ) GmcEnts.Call( inst, "EndTouch", gone );
			if ( inst.Removing || !inst.Ent.Alive ) return;
		}
		if ( set ) was = now;      // Lua's own change: there is no "before the hit" velocity to use
		bool any = false;
		foreach ( var e in touching )
		{
			if ( inst.Contacts.Contains( e ) ) continue;
			inst.Contacts.Add( e );
			any = true;
			Collided( inst, e, from, was );
			if ( inst.Removing || !inst.Ent.Alive ) return;
		}
		// Gravity changes the velocity by about 13 units a step; a bounce by far more.
		if ( any || set || !rb.MotionEnabled || was.Length < 60f || ( now - was ).Length < Math.Max( 40f, was.Length * 0.15f ) ) return;
		var hit = Ahead( inst, from, was );
		if ( hit.Hit && !Ignored( inst, GmcWorld.EntOf( hit.GameObject ) ) ) Collided( inst, GmcWorld.EntOf( hit.GameObject ), from, was );
	}

	/// <summary>What the entity runs into from a position, moving at a velocity.</summary>
	static SceneTraceResult Ahead( GmcEntInst inst, Vector3 from, Vector3 vel )
	{
		var dir = vel.Length > 1f ? vel.Normal : Vector3.Down;
		float reach = vel.Length * Time.Delta * 2f + BoundsOf( inst.Ent ).Size.Length + 8f;
		var tr = GmcCalls.Ray( from - dir * 2f, from + dir * reach ).IgnoreGameObjectHierarchy( inst.Ent.Go );
		if ( inst.Thrower is not null && inst.Thrower.Alive ) tr = tr.IgnoreGameObjectHierarchy( inst.Thrower.Go );
		return tr.Run();
	}

	static void Collided( GmcEntInst inst, LuaEntity other, Vector3 from, Vector3 before )
	{
		// A trigger hears StartTouch before PhysicsCollide: damage on touch is often skipped once the entity has "hit something".
		if ( inst.Trigger )
		{
			StartTouch( inst, other );
			if ( inst.Removing || !inst.Ent.Alive ) return;
		}
		if ( !( SkipsPlayers( inst.Group ) && IsLiving( other ) ) ) PhysicsCollide( inst, other, from, before );
		if ( !inst.Trigger && !inst.Removing && inst.Ent.Alive ) StartTouch( inst, other );
	}

	static void PhysicsCollide( GmcEntInst inst, LuaEntity other, Vector3 from, Vector3 before )
	{
		if ( inst.Ent.Fields.RawGetStr( "PhysicsCollide" ) is null ) return;
		double now = GmcApi.State.Now;
		var hit = Ahead( inst, from, before );
		bool found = hit.Hit && GmcWorld.EntOf( hit.GameObject ) == other;
		var point = found ? hit.HitPosition : inst.Ent.Go.WorldPosition;
		// GMod's HitNormal points into the thing that was hit.
		var normal = found ? -hit.Normal : before.Length > 1f ? before.Normal : Vector3.Down;
		var rb = Body( inst.Ent );
		var d = new LuaTable();
		d.RawSet( "HitPos", V( point ) );
		d.RawSet( "HitNormal", V( normal ) );
		d.RawSet( "HitEntity", other );
		d.RawSet( "HitObject", ObjectOf( other ) );
		d.RawSet( "PhysObject", ObjectOf( inst.Ent ) );
		d.RawSet( "OurOldVelocity", V( before ) );
		d.RawSet( "OurNewVelocity", V( rb is not null ? rb.Velocity : before ) );
		d.RawSet( "TheirOldVelocity", new LuaVec( 0, 0, 0 ) );
		d.RawSet( "HitSpeed", V( before ) );
		d.RawSet( "Speed", (double)before.Length );
		d.RawSet( "DeltaTime", inst.LastHit > 0 ? now - inst.LastHit : 1.0 );
		inst.LastHit = now;
		GmcEnts.Call( inst, "PhysicsCollide", d, ObjectOf( inst.Ent ) );
	}

	// ---- damage ----------------------------------------------------------------------------

	/// <summary>Damage to a scripted entity goes to its OnTakeDamage. True when the target was one.</summary>
	public static bool DamageScripted( LuaEntity target, double amount, LuaEntity attacker, LuaEntity inflictor, double type )
	{
		if ( target.Scripted is null ) return false;
		if ( target.Scripted.Removing || target.Fields.RawGetStr( "OnTakeDamage" ) is null ) return true;
		var di = GmcApi.PropObject( target.Scripted.Env );
		di.RawSet( "\u0001Damage", amount );
		di.RawSet( "\u0001Attacker", attacker ?? GmcWorld.State.Null );
		di.RawSet( "\u0001Inflictor", inflictor ?? GmcWorld.State.Null );
		di.RawSet( "\u0001DamageType", type );
		di.RawSet( "\u0001DamagePosition", V( target.Go.WorldPosition ) );
		GmcEnts.Call( target.Scripted, "OnTakeDamage", di );
		return true;
	}

	// ---- dispatch --------------------------------------------------------------------------

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		if ( id == 899 ) return LuaOps.Empty;
		if ( id == 898 ) return R( LuaOps.False );
		if ( id == 897 ) return R( "" );
		if ( id == 896 )
		{
			// dmginfo:IsExplosionDamage(), IsDamageType( DMG_X ) ...
			long type = ( LuaOps.At( a, 0 ) as LuaTable )?.RawGetStr( "\u0001DamageType" ) is double dt ? (long)dt : 0;
			long want = f.FnName == "IsExplosionDamage" ? 64 : f.FnName == "IsBulletDamage" ? 2 : f.FnName == "IsFallDamage" ? 32
				: f.FnName == "IsDamageType" ? (long)GmcMath.Num( a, 1, 0 ) : 0;
			return R( LuaOps.Bool( ( type & want ) != 0 ) );
		}
		if ( id < 810 ) return DtFn( f, id, a );
		if ( id < 850 ) return EntFn( f, id - 810, a );
		if ( id < 890 ) return ObjFn( f, id - 850, a );
		if ( GmcWeapons.State.Client && id != 891 ) return LuaOps.Empty;      // effects, decals and sounds: the server's run shows them
		return LibFn( f, id, a );
	}

	static object[] DtFn( GmcNative f, int id, object[] a )
	{
		var e = E( a );
		switch ( id )
		{
			case 800: return R( DtGet( e, "_dt" + f.FnName.Substring( 5 ) + Slot( LuaOps.At( a, 1 ) ) ) );
			case 801: DtSet( e, "_dt" + f.FnName.Substring( 5 ) + Slot( LuaOps.At( a, 1 ) ), LuaOps.At( a, 2 ) ); return LuaOps.Empty;
			case 802: return R( DtGet( e, f.FnName ) );          // a NetworkVar getter: its FnName is the slot key
			case 803: DtSet( e, f.FnName, LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case 804: case 805:
			{
				// self:NetworkVar( "Int", 0, "Foo" ) or ( "Int", "Foo" ); NetworkVarElement( "Vector", 0, "x", "Foo" )
				var kind = LuaOps.ToStringRaw( LuaOps.At( a, 1 ) );
				bool slotted = LuaOps.At( a, 2 ) is double;
				var name = LuaOps.ToStringRaw( LuaOps.At( a, ( slotted ? 3 : 2 ) + ( id == 805 ? 1 : 0 ) ) );
				if ( name is null ) return LuaOps.Empty;
				var key = id == 805 ? "_dtFloat:" + name : "_dt" + kind + ( slotted ? Slot( LuaOps.At( a, 2 ) ) : ":" + name );
				e.DtSlots[name] = key;
				e.Fields.RawSet( "Get" + name, new GmcNative( f.Env, 802, key ) );
				e.Fields.RawSet( "Set" + name, new GmcNative( f.Env, 803, key ) );
				return LuaOps.Empty;
			}
		}
		return LuaOps.Empty;
	}

	static void Push( LuaEntity e, Vector3 v, bool add )
	{
		var rb = Body( e );
		if ( rb is null ) return;
		if ( e.IsPlayerEnt && v.z > 0f ) e.Go.Components.Get<PlayerController>()?.PreventGrounding( 0.2f );
		rb.Velocity = add ? rb.Velocity + v : v;
		Moved( e, rb );
	}

	static object[] EntFn( GmcNative f, int n, object[] a )
	{
		var e = E( a );
		var world = GmcWorld.State.World;
		if ( e == world )
		{
			// The map itself: IsValid is false, but these still answer.
			if ( n == 0 ) return R( GmcMath.Vec( a, 1 ) );
			if ( n == 5 ) return R( 0.0 );
			if ( n == 6 ) return R( -1.0 );
			if ( n == 7 ) return R( 1.0 );             // SOLID_BSP
			if ( n == 30 ) return R( ObjectOf( e ) );
			if ( n == 32 ) return R( LuaOps.True );
			return n == 1 || n == 2 || n == 3 || n == 4 ? R( new LuaVec( 0, 0, 0 ) ) : n == 8 ? R( 0.0 ) : LuaOps.Empty;
		}
		if ( n == 30 ) return R( ObjectOf( e ) );
		if ( n == 32 ) return R( LuaOps.False );
		if ( !e.Alive && e.VmOwner is not null && e.VmOwner.Alive ) e = e.VmOwner;      // a view model that isn't showing (GmcWorld.Live)
		if ( !e.Alive ) throw new LuaError( "Tried to use a NULL entity!" );
		var inst = e.Scripted;
		switch ( n )
		{
			case 0: return R( V( GmcCalls.Closest( BoundsOf( e ), V3( GmcMath.Vec( a, 1 ) ) ) ) );
			case 1: return R( V( e.IsPlayerEnt ? new Vector3( 0, 0, 36 ) : GmcCalls.ToLocal( e.Go.WorldTransform, BoundsOf( e ).Center ) ) );
			case 2: return R( V( e.IsPlayerEnt ? new Vector3( -16, -16, 0 ) : e.Go.GetLocalBounds().Mins ) );
			case 3: return R( V( e.IsPlayerEnt ? new Vector3( 16, 16, 72 ) : e.Go.GetLocalBounds().Maxs ) );
			case 4: return R( V( e.IsPlayerEnt ? e.Go.WorldPosition + Vector3.Up * 40f : BoundsOf( e ).Center ) );
			case 5: return R( 0.0 );
			case 6: return R( IsLiving( e ) ? 0.0 : -1.0 );      // BLOOD_COLOR_RED / DONT_BLEED
			case 7: return R( 6.0 );                             // SOLID_VPHYSICS
			case 8: return R( e.IsPlayerEnt ? 2.0 : 6.0 );       // MOVETYPE_WALK / MOVETYPE_VPHYSICS
			case 9:
			{
				var rb = inst is not null ? Body( e ) : null;
				if ( rb is not null && LuaOps.At( a, 1 ) is double mt && mt == 0 ) rb.MotionEnabled = false;   // MOVETYPE_NONE
				return LuaOps.Empty;
			}
			case 10: Push( e, V3( GmcMath.Vec( a, 1 ) ), e.IsPlayerEnt ); return LuaOps.Empty;   // SetVelocity adds on players
			case 11: case 12: Push( e, V3( GmcMath.Vec( a, 1 ) ), false ); return LuaOps.Empty;
			case 13: case 14: case 15: case 16:
			{
				if ( inst is null ) return R( LuaOps.False );
				inst.Physics = true;
				inst.Static = n == 16;
				inst.HasBox = n == 13 || n == 14;
				if ( n == 13 ) { inst.BoxMins = V3( GmcMath.Vec( a, 1 ) ); inst.BoxMaxs = V3( GmcMath.Vec( a, 2 ) ); }
				if ( n == 14 )
				{
					var r = (float)GmcMath.Num( a, 1, 4 );
					inst.BoxMins = new Vector3( -r, -r, -r );
					inst.BoxMaxs = new Vector3( r, r, r );
				}
				Build( e, null );                 // the body exists from here on, whatever the model does
				GmcEnts.ApplyModel( e );
				return R( LuaOps.True );
			}
			case 17:
			{
				if ( inst is null ) return LuaOps.Empty;
				inst.Physics = false;
				e.Go.Components.Get<Rigidbody>()?.Destroy();
				e.Go.Components.Get<BoxCollider>()?.Destroy();
				e.Go.Components.Get<ModelCollider>()?.Destroy();
				return LuaOps.Empty;
			}
			case 18: { var rb = Body( e ); if ( rb is not null ) rb.Sleeping = false; return LuaOps.Empty; }
			case 19: if ( inst is not null ) { inst.Group = GmcMath.Num( a, 1 ); ApplyTags( inst ); } return LuaOps.Empty;
			case 20: return R( inst is not null ? inst.Group : 0.0 );
			case 21: if ( inst is not null ) inst.Trigger = LuaOps.Truthy( LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case 22: if ( inst is not null ) e.Go.WorldScale = new Vector3( (float)Math.Max( 0.01, GmcMath.Num( a, 1, 1 ) ) ); return LuaOps.Empty;
			case 23: return R( (double)e.Go.WorldScale.x );
			case 24:
			{
				if ( inst is null ) return LuaOps.Empty;
				var parent = LuaOps.At( a, 1 ) as LuaEntity;
				bool on = parent is not null && parent.Alive && parent != e;
				e.Fields.RawSet( "_parent", on ? parent : null );
				var rb = Body( e );
				if ( on && rb is not null ) rb.MotionEnabled = false;
				e.Go.SetParent( on ? parent.Go : null, true );
				return LuaOps.Empty;
			}
			case 25: return R( e.Fields.RawGetStr( "_parent" ) ?? GmcWorld.State.Null );
			case 26: return R( Attachment( e, LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ) ) );
			case 27: return R( AttachmentAt( e, (int)GmcMath.Num( a, 1, 0 ) ) );
			case 28: case 29:
			{
				var what = ( LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ) ?? "" ).ToLowerInvariant();
				double delay = LuaOps.At( a, 3 ) is double dl ? dl : 0;
				if ( n == 29 ) delay = 0;      // Input( name, activator, caller, param )
				if ( what != "kill" || inst is null || n == 29 ) { GmcEngine.Fire( e, what, delay ); return LuaOps.Empty; }
				double at = GmcApi.State.Now + Math.Max( 0.001, delay );
				if ( inst.KillAt == 0 || at < inst.KillAt ) inst.KillAt = at;
				return LuaOps.Empty;
			}
			case 31: return R( LuaOps.True );
			case 33: return R( e.Go.Components.Get<PlayerController>() is { } pc && !pc.IsOnGround ? GmcWorld.State.Null : world );
			case 34: return R( (double)( BoundsOf( e ).Size.Length * 0.5f ) );
			case 35: { var b = BoundsOf( e ); return new object[] { V( b.Mins ), V( b.Maxs ) }; }
		}
		return LuaOps.Empty;
	}

	static Model ModelOf( LuaEntity e ) => e.Go.Components.Get<ModelRenderer>()?.Model;

	/// <summary>LookupAttachment: Source numbers attachments from 1. Attachments the mount doesn't name count as 1 (GetAttachment then uses the entity itself).</summary>
	static double Attachment( LuaEntity e, string name )
	{
		var m = ModelOf( e );
		if ( m is null || name is null ) return 1.0;
		for ( int i = 0; i < m.AttachmentCount; i++ )
			if ( string.Equals( m.GetAttachmentName( i ), name, GmcK.NoCase ) ) return i + 1.0;
		return 1.0;
	}

	public static LuaTable AttachmentAt( LuaEntity e, int index )
	{
		if ( index < 1 ) return null;
		var tx = e.Go.WorldTransform;
		var m = ModelOf( e );
		if ( m is not null && index <= m.AttachmentCount )
		{
			// An animated model's attachments move with its bones.
			if ( e.Go.Components.Get<SkinnedModelRenderer>() is { } sk && sk.GetAttachment( m.GetAttachmentName( index - 1 ) ) is { } moving ) tx = moving;
			else if ( m.GetAttachment( index - 1 ) is { } local ) tx = tx.ToWorld( local );
		}
		var an = GmcCalls.Euler( tx.Rotation );
		var t = new LuaTable();
		t.RawSet( "Pos", V( tx.Position ) );
		t.RawSet( "Ang", new LuaAng( an.pitch, an.yaw, an.roll ) );
		t.RawSet( "Bone", 0.0 );
		return t;
	}

	/// <summary>Source bone names are matched without case; the mount keeps them as they are. -1 when the model has no such bone.</summary>
	static int BoneIndex( Model m, string name )
	{
		if ( m is null || name is null ) return -1;
		for ( int i = 0; i < m.BoneCount; i++ )
			if ( string.Equals( m.GetBoneName( i ), name, GmcK.NoCase ) ) return i;
		return -1;
	}

	static object ManipulateDefault( string what )
	{
		if ( what == "Scale" ) return new LuaVec( 1, 1, 1 );
		if ( what == "Angles" ) return new LuaAng( 0, 0, 0 );
		return new LuaVec( 0, 0, 0 );
	}

	/// <summary>Bone and pose functions (ids 960+n, in the order Install names them).</summary>
	/// <summary>GetCollisionBounds, GetRotatedAABB, GetModelRadius (from the entity's own OBBMins and OBBMaxs), IsLineOfSightClear, GetChildren, IsScripted.</summary>
	static object[] SizeFn( LuaEntity e, int n, object[] a )
	{
		if ( n == 35 ) return R( LuaOps.Bool( e.Alive && e.Scripted is not null ) );
		if ( n == 34 )
		{
			var kids = new LuaTable();
			if ( !e.Alive ) return R( kids );
			double count = 0;
			foreach ( var child in e.Go.Children ) if ( GmcWorld.EntOf( child ) is { } kid && kid != e ) kids.RawSet( ++count, kid );
			return R( kids );
		}
		if ( n == 33 )
		{
			var to = LuaOps.At( a, 1 );
			if ( !e.Alive ) return R( LuaOps.False );
			Vector3 end = to is LuaVec tv ? V3( tv ) : to is LuaEntity te && te.Alive ? te.Go.WorldPosition : e.Go.WorldPosition;
			var from = LuaOps.Call1( LuaOps.Index( e, "EyePos" ), e ) is LuaVec eye ? V3( eye ) : e.Go.WorldPosition;
			return R( LuaOps.Bool( !e.Go.Scene.Trace.Ray( from, end ).WithTag( "world" ).Run().Hit ) );
		}
		var lo = LuaOps.At( a, 1 ) as LuaVec ?? LuaOps.Call1( LuaOps.Index( e, "OBBMins" ), e ) as LuaVec ?? new LuaVec( 0, 0, 0 );
		var hi = LuaOps.At( a, 2 ) as LuaVec ?? LuaOps.Call1( LuaOps.Index( e, "OBBMaxs" ), e ) as LuaVec ?? new LuaVec( 0, 0, 0 );
		if ( n == 30 ) return new object[] { lo, hi };
		Vector3 min = V3( lo ), max = V3( hi );
		if ( n == 32 ) return R( (double)( max - min ).Length / 2 );
		var rot = e.Alive ? e.Go.WorldRotation : Rotation.Identity;
		var low = new Vector3( float.MaxValue ); var high = new Vector3( float.MinValue );
		for ( int i = 0; i < 8; i++ )
		{
			var p = rot * new Vector3( ( i & 1 ) == 0 ? min.x : max.x, ( i & 2 ) == 0 ? min.y : max.y, ( i & 4 ) == 0 ? min.z : max.z );
			low = Vector3.Min( low, p ); high = Vector3.Max( high, p );
		}
		return new object[] { V( low ), V( high ) };
	}

	public static object[] BoneFn( GmcNative f, int n, object[] a )
	{
		var e = E( a );
		if ( n >= 30 ) return SizeFn( e, n, a );
		if ( n >= 7 && n <= 12 )
		{
			// Kept and given back, but bones on screen don't move yet: listed as unsupported when set.
			bool get = n >= 10;
			var what = f.FnName.Substring( get ? 17 : 14 );
			var key = "_bone" + what + (int)GmcMath.Num( a, 1, 0 );
			if ( get )
			{
				var kept = e.Fields.RawGetStr( key );
				return R( kept is LuaVec kv ? kv.Copy() : kept is LuaAng ka ? ka.Copy() : ManipulateDefault( what ) );
			}
			var api = GmcApi.State.For( f.Env );
			if ( api.Warned.Add( "Entity:" + f.FnName ) ) api.Unsupported.Add( "Entity:" + f.FnName );
			var v = LuaOps.At( a, 2 );
			if ( !( v is LuaVec zv && zv.X == 0 && zv.Y == 0 && zv.Z == 0 || v is LuaAng za && za.P == 0 && za.Y == 0 && za.R == 0 ) )
			{
				e.BonesMoved = true;
				if ( a[0] is LuaEntity asked ) asked.BonesMoved = true;
			}
			e.Fields.RawSet( key, v is LuaVec vv ? vv.Copy() : v is LuaAng va ? va.Copy() : null );
			return LuaOps.Empty;
		}
		if ( n == 13 ) return R( new LuaTable() );
		if ( n == 19 ) return R( 1.0 );
		if ( n >= 14 ) return R( 0.0 );
		if ( !e.Alive && e.VmOwner is not null && e.VmOwner.Alive )
		{
			// No view model is showing: no bones, but a place.
			if ( n == 4 ) return new object[] { V( e.VmOwner.Go.WorldPosition ), new LuaAng( 0, 0, 0 ) };
			return R( n == 1 ? 0.0 : n == 2 ? "__INVALIDBONE__" : n == 3 ? -1.0 : n == 5 ? new LuaTable() : null );
		}
		if ( !e.Alive ) throw new LuaError( "Tried to use a NULL entity!" );
		var m = ModelOf( e ) ?? e.Go.Components.Get<ModelRenderer>( GmcK.Everything )?.Model;
		int bone = (int)GmcMath.Num( a, 1, 0 );
		bool ok = m is not null && bone >= 0 && bone < m.BoneCount;
		switch ( n )
		{
			case 0: { int i = BoneIndex( m, LuaOps.At( a, 1 ) as string ); return R( i < 0 ? null : (object)(double)i ); }
			case 1: return R( m is null ? 0.0 : (double)m.BoneCount );
			case 2: return R( ok ? m.GetBoneName( bone ) : "__INVALIDBONE__" );
			case 3: return R( ok ? (double)m.GetBoneParent( bone ) : -1.0 );
			case 4:
			{
				var tx = e.Go.WorldTransform;
				if ( ok )
				{
					var sk = e.Go.Components.Get<SkinnedModelRenderer>( GmcK.Everything );
					if ( sk is not null && sk.TryGetBoneTransform( m.GetBoneName( bone ), out Transform now ) ) tx = now;
					else tx = tx.ToWorld( m.GetBoneTransform( bone ) );
				}
				var an = GmcCalls.Euler( tx.Rotation );
				return new object[] { V( tx.Position ), new LuaAng( an.pitch, an.yaw, an.roll ) };
			}
			case 5:
			{
				var list = new LuaTable();
				for ( int i = 0; m is not null && i < m.AttachmentCount; i++ )
				{
					var at = new LuaTable();
					at.RawSet( "id", i + 1.0 );
					at.RawSet( "name", m.GetAttachmentName( i ) );
					list.RawSet( i + 1.0, at );
				}
				return R( list );
			}
		}
		return R( null );      // GetBoneMatrix: nil is GMod's answer for a bone without one
	}

	/// <summary>Lua set the velocity: that is what the entity moves at into the next step (a bolt can hit something within it).</summary>
	static void Moved( LuaEntity e, Rigidbody rb )
	{
		if ( e.Scripted is null ) return;
		e.Scripted.LastVel = rb.Velocity;
		e.Scripted.LastPos = rb.WorldPosition;
	}

	static object[] ObjFn( GmcNative f, int n, object[] a )
	{
		var e = ObjEnt( a );
		var rb = Body( e );
		if ( n == 0 ) return R( LuaOps.Bool( rb is not null ) );
		if ( n == 26 ) return R( e ?? GmcWorld.State.Null );
		if ( rb is null )
		{
			// GMod raises "Tried to use a NULL physics object!". Being quiet keeps addons alive when a model has no physics.
			if ( n == 10 || n == 15 || n == 21 || n == 27 || n == 28 || n == 29 ) return R( new LuaVec( 0, 0, 0 ) );
			if ( n == 17 ) return R( new LuaAng( 0, 0, 0 ) );
			if ( n == 6 ) return R( 1.0 );
			if ( n >= 22 && n <= 25 ) return R( LuaOps.False );
			return LuaOps.Empty;
		}
		bool mine = e.Scripted is not null;
		if ( mine && ( n == 3 || n == 11 || n == 12 ) ) e.Scripted.VelSet = true;
		switch ( n )
		{
			case 1: rb.Sleeping = false; return LuaOps.Empty;
			case 2: rb.Sleeping = true; return LuaOps.Empty;
			case 3: if ( !e.IsPlayerEnt ) rb.MotionEnabled = LuaOps.Truthy( LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case 4: if ( !e.IsPlayerEnt ) rb.Gravity = LuaOps.Truthy( LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case 5: if ( mine ) { rb.MassOverride = (float)Math.Max( 0.1, GmcMath.Num( a, 1, 1 ) ); e.Scripted.MassSet = true; } return LuaOps.Empty;
			case 6: return R( (double)rb.Mass );
			case 7: case 8: rb.Velocity = V3( GmcMath.Vec( a, 1 ) ); Moved( e, rb ); return LuaOps.Empty;
			case 9: rb.Velocity += V3( GmcMath.Vec( a, 1 ) ); Moved( e, rb ); return LuaOps.Empty;
			case 10: return R( V( rb.Velocity ) );
			case 11: rb.ApplyImpulse( V3( GmcMath.Vec( a, 1 ) ) ); return LuaOps.Empty;
			case 12: rb.ApplyImpulseAt( V3( GmcMath.Vec( a, 2 ) ), V3( GmcMath.Vec( a, 1 ) ) ); return LuaOps.Empty;
			case 13: rb.LinearDamping = (float)GmcMath.Num( a, 1, 0 ); rb.AngularDamping = (float)GmcMath.Num( a, 2, 0 ); return LuaOps.Empty;
			case 14: e.Go.WorldPosition = V3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case 15: return R( V( rb.WorldPosition ) );
			case 16: { var an = GmcMath.Ang( a, 1 ); e.Go.WorldRotation = Rotation.From( (float)an.P, (float)an.Y, (float)an.R ); return LuaOps.Empty; }
			case 17: { var an = GmcCalls.Euler( rb.WorldRotation ); return R( new LuaAng( an.pitch, an.yaw, an.roll ) ); }
			// Angle velocity is in degrees per second around the object's own axes.
			case 18: rb.AngularVelocity += rb.WorldRotation * V3( GmcMath.Vec( a, 1 ) ) * 0.0174533f; return LuaOps.Empty;
			case 19: case 20: rb.AngularVelocity = rb.WorldRotation * V3( GmcMath.Vec( a, 1 ) ) * 0.0174533f; return LuaOps.Empty;
			case 21: return R( V( rb.WorldRotation.Inverse * rb.AngularVelocity * 57.29578f ) );
			case 22: case 23: return R( LuaOps.Bool( rb.MotionEnabled ) );
			case 24: return R( LuaOps.Bool( rb.Gravity ) );
			case 25: return R( LuaOps.Bool( rb.Sleeping ) );
			case 27: return R( V( rb.MassCenter ) );
			case 28: return R( V( GmcCalls.ToWorld( e.Go.WorldTransform, V3( GmcMath.Vec( a, 1 ) ) ) ) );
			case 29: return R( V( GmcCalls.ToLocal( e.Go.WorldTransform, V3( GmcMath.Vec( a, 1 ) ) ) ) );
			case 30: rb.ApplyTorque( V3( GmcMath.Vec( a, 1 ) ) ); return LuaOps.Empty;
		}
		return LuaOps.Empty;
	}

	static object[] LibFn( GmcNative f, int id, object[] a )
	{
		if ( id == 891 ) return R( GmcWorld.State.World );
		if ( id == 892 )
		{
			// EmitSound( name, pos, entIndex, channel, volume, level, flags, pitch )
			GmcSound.Play( V3( GmcMath.Vec( a, 1 ) ), null, LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), GmcMath.Num( a, 7, 100 ), GmcMath.Num( a, 4, 1 ) );
			return LuaOps.Empty;
		}
		if ( id == 893 ) return LuaOps.Empty;
		// util.Effect( name, effectdata ): the engine's own show when they have a stock counterpart, then come the addon's own Lua effects.
		var name = ( LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) ?? "" ).ToLowerInvariant();
		var data = LuaOps.At( a, 1 ) as LuaTable;
		if ( data is null ) return LuaOps.Empty;
		var origin = data.RawGetStr( "\u0001Origin" ) as LuaVec;
		if ( origin is null ) return LuaOps.Empty;
		if ( name == "explosion" || name == "helicoptermegabomb" || name == "watersurfaceexplosion" || name == "cball_explode" )
		{
			GmcEngine.Boom( V3( origin ) );      // looks and sound only: the addon deals its own damage
		}
		else if ( name.Contains( "tracer" ) && data.RawGetStr( "\u0001Start" ) is LuaVec start )
		{
			GmcFx.Tracer( V3( start ), V3( origin ) );
			GmcWorld.State.Tracers++;
		}
		else GmcEngine.RunEffect( name, data );
		return LuaOps.Empty;
	}
}
