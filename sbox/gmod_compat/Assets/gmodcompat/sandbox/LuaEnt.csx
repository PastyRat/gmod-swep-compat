//
// Scripted entities (ENT): a GameObject with a LuaEnt component whose LuaEntity.Fields are
// scripted_ents.Get( class ). ents.Create builds one, Spawn() runs Initialize, and the host
// runs Think every frame. Models come from the GMod mount; PhysicsInit adds a collider and a
// rigidbody. Host only, like LuaSwep.
//

public sealed class LuaEnt : Component, Component.ITriggerListener, Component.IPressable
{
	[Property, Sync] public string LuaClass { get; set; } = "";

	protected override void OnUpdate()
	{
		GmcEnts.Update( this );
	}

	protected override void OnDestroy()
	{
		GmcEnts.Remove( this );
	}

	// Scripts can't use ICollisionListener (its Collision type is unavailable), so contacts are found per physics step.
	protected override void OnFixedUpdate() { if ( GmcEnts.InstOf( this ) is { } i ) { GmcPhys.Step( i ); GmcEnts.PhysThink( i ); } }
	public void OnTriggerEnter( Collider other ) { if ( GmcEnts.InstOf( this ) is { } i ) GmcPhys.Triggered( i, other.GameObject ); }
	public void OnTriggerExit( Collider other ) { if ( GmcEnts.InstOf( this ) is { } i ) GmcPhys.EndTouch( i, other.GameObject ); }

	public bool CanPress( Component.IPressable.Event e ) => GmcEnts.InstOf( this )?.Ent.Fields.RawGetStr( "Use" ) is not null;
	public bool Press( Component.IPressable.Event e ) => GmcEnts.Use( this, e.Source );
}

public sealed class GmcEntInst
{
	public LuaEnt Comp;
	public LuaEntity Ent;
	public string ClassName = "";
	public bool Spawned, Physics, ModelApplied;
	public double NextThink, LastThink = -1;
	public int Errors;
	public LuaEnv Env;
	public bool Removing;               // Remove or a kill is under way: no more callbacks but OnRemove
	public bool Trigger, Static, HasBox;
	public Vector3 BoxMins, BoxMaxs;
	public double Group;                // COLLISION_GROUP_*
	public double SpawnTime, KillAt, LastHit;
	public LuaEntity Thrower;           // the player it spawned inside of, ignored for a moment
	public readonly List<LuaEntity> Touching = new();     // told StartTouch, not EndTouch yet
	public readonly List<LuaEntity> Contacts = new();     // in physical contact at the last step
	public Vector3 LastVel, LastPos;                      // at the end of the last step
	public bool MassSet;                                  // Lua called SetMass
	public bool VelSet;                                   // Lua changed the velocity since then
}

public sealed class GmcEntState
{
	public readonly Dictionary<Guid, GmcEntInst> Insts = new();
	public readonly Dictionary<string, string> ClassBySlot = new();
}

public static class GmcEnts
{
	public static readonly GmcEntState State = new GmcEntState();

	/// <summary>ents.Create( class ) for a registered scripted entity; null if the class isn't one.</summary>
	public static LuaEntity Create( LuaEnv env, string cls )
	{
		var lib = env.GetGlobal( "scripted_ents" ) as LuaTable;
		var get = lib?.RawGetStr( "Get" );
		var table = get is null ? null : LuaOps.Call1( get, cls ) as LuaTable;
		return table is null ? null : Make( env, cls, table );
	}

	/// <summary>An entity of a class whose table is given (empty for the engine's own props).</summary>
	public static LuaEntity Make( LuaEnv env, string cls, LuaTable table )
	{
		var go = new GameObject( true, cls );
		var comp = go.Components.Create<LuaEnt>();
		comp.LuaClass = cls;
		var ent = GmcWorld.Wrap( go );
		ent.ClassName = cls;
		var inst = new GmcEntInst();
		inst.Comp = comp;
		inst.Ent = ent;
		inst.ClassName = cls;
		inst.Env = env;
		ent.Fields.RawSet( "Entity", ent );
		int pos = -1;
		while ( ( pos = table.NextPosition( pos ) ) >= 0 ) ent.Fields.RawSet( table.KeyAt( pos ), table.ValueAt( pos ) );
		ent.Fields.RawSet( "Entity", ent );
		State.Insts[go.Id] = inst;
		ent.Scripted = inst;
		return ent;
	}

	public static GmcEntInst InstOf( LuaEnt comp ) => Networking.IsHost && State.Insts.TryGetValue( comp.GameObject.Id, out var i ) ? i : null;

	/// <summary>A player pressed Use on the entity: ENT:Use( activator, caller, USE_ON, 1 ).</summary>
	public static bool Use( LuaEnt comp, Component by )
	{
		var inst = InstOf( comp );
		var player = by?.GameObject.Components.GetInAncestorsOrSelf<Player>();
		if ( inst is null || !inst.Spawned || player is null || inst.Ent.Fields.RawGetStr( "Use" ) is null ) return false;
		var who = GmcWorld.Wrap( player.GameObject );
		Call( inst, "Use", who, who );
		return true;
	}

	public static void Call( GmcEntInst inst, string fn, object a1, object a2 = null )
	{
		var f = inst.Ent.Fields.RawGetStr( fn );
		if ( f is null ) return;
		try { LuaOps.Call3( f, inst.Ent, a1, a2 ); }
		catch ( LuaError e )
		{
			if ( inst.Errors++ < 10 )
			{
				var msg = inst.ClassName + ":" + fn + ": " + e.Traceback();
				GmcState.Box.Errors.Add( msg );
				Log.Warning( "[gmodcompat] " + msg );
			}
		}
	}

	/// <summary>ent:Spawn() : GMod runs SetupDataTables then Initialize, once.</summary>
	public static void Spawn( LuaEntity ent )
	{
		var inst = ent.Scripted;
		if ( inst is null || inst.Spawned ) return;
		inst.Spawned = true;
		Call( inst, "SetupDataTables", null );
		GmcPhys.Spawned( inst );
		GmcEngine.Spawned( inst );
		Call( inst, "Initialize", null );
		ApplyModel( ent );
	}

	/// <summary>Renders (and, after PhysicsInit, collides) with the entity's model from the GMod mount.</summary>
	public static void ApplyModel( LuaEntity ent )
	{
		if ( ent is null || !ent.Alive ) return;
		var path = LuaOps.ToStringRaw( ent.Fields.RawGetStr( "_model" ) ?? ent.Fields.RawGetStr( "Model" ) );
		if ( path is null || path == "" ) return;
		var model = GmcSwep.GetModel( path );
		if ( model is null ) return;
		var go = ent.Go;
		var r = go.Components.Get<ModelRenderer>();
		if ( r is null ) r = go.Components.Create<ModelRenderer>();
		r.Model = model;
		GmcPhys.Build( ent, model );
	}

	public static void Update( LuaEnt comp )
	{
		if ( !Networking.IsHost || !State.Insts.TryGetValue( comp.GameObject.Id, out var inst ) ) return;
		if ( !inst.Spawned ) return;
		// The model may still be loading from the mount when Spawn ran.
		if ( !inst.ModelApplied )
		{
			ApplyModel( inst.Ent );
			if ( inst.Ent.Go.Components.Get<ModelRenderer>() is not null ) inst.ModelApplied = true;
		}
		GmcPhys.Tick( inst );
		if ( !inst.Physics ) Think( inst );
	}

	/// <summary>
	/// Something physical thinks in the physics step: a guided rocket pushes itself once per Think, so at a low
	/// frame rate one Think per frame would leave it too weak to turn.
	/// </summary>
	public static void PhysThink( GmcEntInst inst )
	{
		if ( !Networking.IsHost || !inst.Spawned || !inst.Physics || inst.Removing ) return;
		var s = GmcApi.State;
		double now = s.Now, delta = s.Delta;
		s.Now = Time.Now;
		s.Delta = Time.Delta;
		Think( inst );
		s.Now = now;
		s.Delta = delta;
	}

	static void Think( GmcEntInst inst )
	{
		if ( !inst.Ent.Alive || GmcApi.State.Now < inst.NextThink ) return;
		// GMod thinks once per server tick (66 a second), however fast the game draws.
		if ( GmcApi.State.Now >= inst.LastThink && GmcApi.State.Now - inst.LastThink < 0.0145 ) return;
		inst.LastThink = GmcApi.State.Now;
		Call( inst, "Think", null );
	}

	public static void Remove( LuaEnt comp )
	{
		if ( !State.Insts.TryGetValue( comp.GameObject.Id, out var inst ) ) return;
		State.Insts.Remove( comp.GameObject.Id );
		inst.Removing = true;
		Call( inst, "OnRemove", null );
	}

	// ---- the spawn menu --------------------------------------------------------------------

	public static string SlotPath( int i ) => "gmodcompat/slots/ent_" + i.ToString( "D3" ) + ".sent";

	/// <summary>The host's half: a row (class, title, category) per spawnable entity, sorted by class name.</summary>
	public static void MenuRows( LuaEnv env, System.Text.StringBuilder into )
	{
		var list = ( env.GetGlobal( "list" ) as LuaTable )?.RawGetStr( "Get" );
		var all = list is null ? null : LuaOps.Call1( list, "SpawnableEntities" ) as LuaTable;
		if ( all is null ) return;
		var names = new List<string>();
		int pos = -1;
		while ( ( pos = all.NextPosition( pos ) ) >= 0 )
		{
			var entry = all.ValueAt( pos ) as LuaTable;
			if ( entry is null ) continue;   // scripted_ents.Register only lists spawnable ones
			names.Add( LuaOps.ToStringRaw( all.KeyAt( pos ) ) );
		}
		names.Sort( string.CompareOrdinal );
		for ( int i = 0; i < names.Count && i < 100; i++ )
		{
			var entry = all.RawGetStr( names[i] ) as LuaTable;
			var title = LuaOps.ToStringRaw( entry.RawGetStr( "PrintName" ) );
			var cat = LuaOps.ToStringRaw( entry.RawGetStr( "Category" ) );
			GmcMenu.Row( into, "E", names[i], title is null || title == "" ? names[i] : title, cat is null || cat == "" ? "GMod" : cat.Replace( "/", " " ) );
		}
	}

	public static void FillSlots( List<string[]> rows )
	{
		State.ClassBySlot.Clear();
		for ( int i = 0; i < 100; i++ )
		{
			var path = SlotPath( i );
			var slot = GameResource.Load<ScriptedEntity>( path );
			if ( slot is null ) continue;
			if ( i >= rows.Count ) { slot.Developer = true; continue; }   // may be left from a bigger earlier run
			slot.Title = rows[i][2];
			slot.Category = "Entities/" + rows[i][3];
			slot.Developer = false;
			State.ClassBySlot[path] = rows[i][1];
		}
	}

	/// <summary>Spawn-menu spawn of a scripted entity at the requested transform (host).</summary>
	public static bool SpawnAt( LuaEnv env, string cls, Transform at )
	{
		var ent = Create( env, cls );
		if ( ent is null ) return false;
		ent.Go.WorldPosition = at.Position + Vector3.Up * 8f;
		ent.Go.WorldRotation = Rotation.FromYaw( GmcCalls.Euler( at.Rotation ).yaw );
		Spawn( ent );
		return true;
	}
}

