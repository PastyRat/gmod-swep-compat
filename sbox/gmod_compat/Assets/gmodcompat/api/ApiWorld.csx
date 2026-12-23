//
// GMod's world API for translated Lua: entities (Entity/Player proxies over GameObjects), ents,
// player, util.TraceLine/TraceHull, and net (message passing between the server and client Lua
// states of this process). Installed by GmcApi.Install.
//
// One LuaEntity per GameObject (identity cache), so == and table keys work. Fields an addon sets on
// an entity (ent.Foo = 1) live in the entity's own Lua table, like GMod's ent:GetTable().
//

public sealed class LuaEntity : LuaUserdata
{
	public GameObject Go;
	public bool IsPlayerEnt;
	public string ClassName = "prop_physics";
	public readonly LuaTable Fields = new LuaTable();
	public int Index;
	public bool Removed;
	public GmcEntInst Scripted;   // set when this entity is a scripted entity (ENT)
	public GmcSwepInst Swep;      // set when this entity is a scripted weapon
	public LuaEntity Shared;      // set on a weapon's client-side instance (GmcClient): the server's, which holds the networked values
	public LuaTable Phys;         // its PhysObj table (GmcPhys.ObjectOf)
	public double HealthValue, MaxHealthValue;   // SetHealth / SetMaxHealth on things the engine gives no health (scripted entities)
	public Sandbox.Npcs.BaseNpc Npc;
	public LuaEntity VmOwner;     // set when this is ply:GetViewModel( VmIndex ): Go then follows the active weapon
	public int VmIndex;

	public LuaEntity( GameObject go ) { Go = go; Meta = GmcWorld.EntMeta; }

	public override string TypeName => Go is null ? "Entity" : ( IsPlayerEnt ? "Player" : "Entity" );

	public bool Alive
	{
		get
		{
			if ( VmOwner is not null ) Go = GmcWeapons.VmObject( this );
			return !Removed && Go is not null && Go.IsValid();
		}
	}
}

/// <summary>One net message being written or delivered.</summary>
public sealed class GmcNetMsg
{
	public string Name;
	public readonly List<object> Values = new();
	public int Pos;
	public string FromRealm;     // "server" or "client": the state that sent it
}

/// <summary>World state reached through GmcWorld.State.</summary>
public sealed class GmcWorldState
{
	public readonly Dictionary<GameObject, LuaEntity> Cache = new();
	public readonly List<LuaEntity> Created = new();
	public readonly Dictionary<LuaEnv, Dictionary<string, object>> NetReceivers = new();
	public readonly Dictionary<LuaEnv, GmcNetMsg> Writing = new();
	public readonly Dictionary<LuaEnv, GmcNetMsg> Reading = new();
	public readonly List<GmcNetMsg> NetQueue = new();
	public LuaEntity Null;
	public readonly Dictionary<string, LuaTable> ClientMetas = new();   // what the client state adds to the metatables
	public LuaEnv ClientMetasOf;
	public LuaEntity World;       // the map: not valid, index 0, class worldspawn, and not equal to NULL
	public int Explosions, Tracers;   // util.Effect calls shown, for tests
	public int NextIndex = 1;
	public bool Ready;
}

public static class GmcWorld
{
	public static readonly LuaTable EntMeta = new LuaTable();
	public static readonly LuaTable EntMethods = new LuaTable();
	public static readonly GmcWorldState State = new GmcWorldState();

	// ids (200+)
	public const int EntIndexFn = 200, EntNewIndex = 201, EntEq = 202, EntToString = 203, EntIsValid = 204, EntEntIndex = 205, EntGetClass = 206,
		EntGetPos = 207, EntSetPos = 208, EntGetAngles = 209, EntSetAngles = 210, EntGetForward = 211, EntGetRight = 212, EntGetUp = 213,
		EntGetModel = 214, EntSetModel = 215, EntRemove = 216, EntGetOwner = 217, EntSetOwner = 218, EntIsPlayer = 219, EntIsNPC = 220,
		EntIsWeapon = 221, EntHealth = 222, EntGetTable = 223, EntSpawn = 224, EntGetVelocity = 225, EntEyePos = 226, EntGetAimVector = 227,
		EntName = 228, EntStub = 229, EntFalse = 230, EntGetActiveWeapon = 231, EntSetNW = 232, EntGetNW = 233, EntGetNWString = 234,
		EntWorldSpaceCenter = 235, EntIsOnGround = 236, EntLocalToWorld = 237, EntWorldToLocal = 238, EntSetClass = 239, EntUserID = 240,
		EntNick = 241, EntSteamID = 242, EntAlive = 243, EntEyeAngles = 244, EntIsVehicle = 245, EntPhysicsInit = 246, EntGetPhysicsObject = 247, EntNoop = 248, EntNextThink = 249, EntTakeDamageInfo = 250, EntTakeDamage = 251,
		EntSetHealth = 252, EntGetMaxHealth = 253, EntSetMaxHealth = 254, EntArmor = 255, EntSetArmor = 256, EntGetMaxArmor = 257, EntSetMaxArmor = 258,
		EntGetVar = 259, EntSetVar = 260;
	public const int GetEntityFn = 300, EntsCreate = 301, EntsFindByClass = 302, EntsFindInSphere = 303, EntsGetAll = 304, PlayerGetAll = 305,
		LocalPlayerFn = 306, EntsFindByName = 307, PlayerGetByID = 308, PlayerGetCount = 309, EntsGetByIndex = 310, EntsIterator = 311, EntsIterNext = 312, EntsFindInCone = 313, EntsFindInBox = 314, PlayerIterator = 315;
	public const int NetStart = 400, NetReceive = 401, NetSend = 402, NetBroadcast = 403, NetSendToServer = 404, NetWriteString = 405,
		NetWriteBool = 406, NetWriteInt = 407, NetWriteFloat = 408, NetWriteEntity = 409, NetWriteVector = 410, NetWriteAngle = 411,
		NetWriteTable = 412, NetWriteColor = 413, NetReadString = 414, NetReadBool = 415, NetReadInt = 416, NetReadFloat = 417,
		NetReadEntity = 418, NetReadVector = 419, NetReadAngle = 420, NetReadTable = 421, NetReadColor = 422, NetBytesWritten = 423,
		NetSendOmit = 424, NetWriteData = 425, NetReadData = 426, NetIncoming = 427;
	public const int TraceLineFn = 500, TraceHullFn = 501, PointContents = 502, TraceEntityFn = 503;

	static void F( LuaTable t, LuaEnv env, string name, int id ) => t.RawSet( name, new GmcNative( env, id, name ) );

	static LuaTable Lib( LuaEnv env, string name )
	{
		if ( env.G.RawGetStr( name ) is LuaTable t ) return t;
		t = new LuaTable();
		env.G.RawSet( name, t );
		return t;
	}

	/// <summary>Entity methods that only matter to a real GMod: accepted, ignored, and listed in the addon report.</summary>
	static readonly string[] EntStubs = { "SetMoveType", "SetSolid", "SetCollisionGroup", "SetNoDraw", "DrawShadow", "SetKeyValue",
		"SetSkin", "SetColor", "SetMaterial", "SetRenderMode", "PhysWake", "Activate", "SetTrigger", "SetUseType", "SetSolidFlags", "AddEFlags", "RemoveEFlags",
		"SetModelScale", "ResetSequence", "SetSequence", "SetPlaybackRate", "SetCycle", "StopSound", "SetLagCompensated", "SetupDataTables", "AddCallback", "SetBodygroup", "SetFlexWeight",
		"SetAnimation", "SetNextPrimaryFire", "SetNextSecondaryFire", "DeleteOnRemove", "SetGravity", "SetFriction", "SetAbsVelocity", "SetVelocity",
		"SetParent", "SetLocalPos", "SetLocalAngles", "FollowBone", "DropToFloor", "SetShouldServerRagdoll", "SetHullType", "SetHullSizeNormal", "Fire", "Input" };

	/// <summary>Damages an entity the engine's way: OnDamage on the first IDamageable at or above the hit object.</summary>
	public static void ApplyDamage( LuaEntity target, double amount, LuaEntity attacker, LuaEntity inflictor, double type )
	{
		if ( target is null || !target.Alive || amount <= 0 ) return;
		if ( target.Swep is not null ) return;      // a carried weapon: the search below would reach its owner
		if ( GmcPhys.DamageScripted( target, amount, attacker, inflictor, type ) ) return;
		var dmg = target.Go.Components.GetInAncestorsOrSelf<Component.IDamageable>()
			?? target.Go.Root.Components.Get<Component.IDamageable>( FindMode.EverythingInSelfAndDescendants );
		if ( dmg is null ) return;
		var info = new DamageInfo( (float)amount, attacker is not null && attacker.Alive ? attacker.Go : null, inflictor is not null && inflictor.Alive ? inflictor.Go : null );
		info.Position = target.Go.WorldPosition;
		if ( ( (long)type & 64 ) != 0 ) info.Tags.Add( "explosion" );   // DMG_BLAST
		if ( ( (long)type & 8 ) != 0 ) info.Tags.Add( "burn" );         // DMG_BURN
		dmg.OnDamage( in info );
	}

	public static void Install( LuaEnv env )
	{
		// Always rebuilt: static state objects can outlive a script reload, and stale tables would miss new methods.
		{
			State.Ready = true;
			if ( State.Null is null ) State.Null = new LuaEntity( null );
			if ( State.World is null ) { State.World = new LuaEntity( null ); State.World.ClassName = "worldspawn"; }
			string[] names = { "IsValid", "EntIndex", "GetClass", "GetPos", "SetPos", "GetAngles", "SetAngles", "GetForward", "GetRight", "GetUp", "GetModel", "SetModel",
				"Remove", "GetOwner", "SetOwner", "IsPlayer", "IsNPC", "IsWeapon", "Health", "GetTable", "Spawn", "GetVelocity", "EyePos", "GetAimVector", "GetName",
				"IsVehicle", "GetActiveWeapon", "SetHealth", "WorldSpaceCenter", "IsOnGround", "LocalToWorld", "WorldToLocal", "SetClass", "UserID", "Nick", "Name",
				"SteamID", "Alive", "EyeAngles", "GetPhysicsObject", "GetParent", "OnGround", "IsFlagSet", "IsFrozen", "Team", "Armor", "GetShootPos", "GetCollisionGroup",
				"GetNWBool", "GetNWInt", "GetNWFloat", "GetNWString", "GetNWEntity", "SetNWBool", "SetNWInt", "SetNWFloat", "SetNWString", "SetNWEntity", "GetCreationTime",
				"GetMaxHealth", "GetMoveType", "GetSkin", "GetColor", "GetMaterial", "GetOwnerEntity" };
			int[] ids = { EntIsValid, EntEntIndex, EntGetClass, EntGetPos, EntSetPos, EntGetAngles, EntSetAngles, EntGetForward, EntGetRight, EntGetUp, EntGetModel, EntSetModel,
				EntRemove, EntGetOwner, EntSetOwner, EntIsPlayer, EntIsNPC, EntIsWeapon, EntHealth, EntGetTable, EntSpawn, EntGetVelocity, EntEyePos, EntGetAimVector, EntName,
				EntIsVehicle, EntGetActiveWeapon, EntSetHealth, EntWorldSpaceCenter, EntIsOnGround, EntLocalToWorld, EntWorldToLocal, EntSetClass, EntUserID, EntNick, EntNick,
				EntSteamID, EntAlive, EntEyeAngles, EntStub, EntStub, EntIsOnGround, EntFalse, EntFalse, EntFalse, EntArmor, EntEyePos, EntFalse,
				EntGetNW, EntGetNW, EntGetNW, EntGetNWString, EntGetNW, EntSetNW, EntSetNW, EntSetNW, EntSetNW, EntSetNW, EntHealth,
				EntGetMaxHealth, EntFalse, EntFalse, EntStub, EntStub, EntGetOwner };
			for ( int i = 0; i < names.Length; i++ ) F( EntMethods, env, names[i], ids[i] );
			foreach ( var n in EntStubs ) F( EntMethods, env, n, EntStub );
			foreach ( var kind in new[] { "Bool", "Int", "Float", "String", "Entity", "Vector", "Angle" } )
			{
				F( EntMethods, env, "GetNetworked" + kind, kind == "String" ? EntGetNWString : EntGetNW );
				F( EntMethods, env, "SetNetworked" + kind, EntSetNW );
				F( EntMethods, env, "GetNW2" + kind, kind == "String" ? EntGetNWString : EntGetNW );
				F( EntMethods, env, "SetNW2" + kind, EntSetNW );
				F( EntMethods, env, "GetNW" + kind, kind == "String" ? EntGetNWString : EntGetNW );
				F( EntMethods, env, "SetNW" + kind, EntSetNW );
			}
			F( EntMethods, env, "TakeDamageInfo", EntTakeDamageInfo ); F( EntMethods, env, "DispatchTraceAttack", EntTakeDamageInfo );
			F( EntMethods, env, "TakeDamage", EntTakeDamage );
			F( EntMethods, env, "GetVar", EntGetVar ); F( EntMethods, env, "SetVar", EntSetVar );
			F( EntMethods, env, "StopParticles", EntStub );
			F( EntMethods, env, "GetVehicle", EntGetActiveWeapon );      // nobody sits in a GMod vehicle: NULL
			F( EntMethods, env, "FireBullets", 653 );      // the player method works for any entity (turrets)
			F( EntMethods, env, "SetMaxHealth", EntSetMaxHealth ); F( EntMethods, env, "SetArmor", EntSetArmor );
			F( EntMethods, env, "GetMaxArmor", EntGetMaxArmor ); F( EntMethods, env, "SetMaxArmor", EntSetMaxArmor );
			EntMethods.RawSet( "EmitSound", GmcSound.EmitFn( env ) );
			F( EntMethods, env, "Activate", EntNoop ); F( EntMethods, env, "NextThink", EntNextThink ); F( EntMethods, env, "SetPhysicsAttacker", EntNoop );
			F( EntMeta, env, "__index", EntIndexFn ); F( EntMeta, env, "__newindex", EntNewIndex );
			F( EntMeta, env, "__eq", EntEq ); F( EntMeta, env, "__tostring", EntToString );
			EntMeta.RawSet( "MetaName", "Entity" );
		}

		GmcWeapons.Install( env );
		GmcPhys.Install( env, EntMethods );
		GmcEngine.Install( env, EntMethods );
		env.G.RawSet( "NULL", State.Null );
		F( env.G, env, "Entity", GetEntityFn ); F( env.G, env, "LocalPlayer", LocalPlayerFn );
		var ents = Lib( env, "ents" );
		F( ents, env, "Create", EntsCreate ); F( ents, env, "FindByClass", EntsFindByClass ); F( ents, env, "FindInSphere", EntsFindInSphere );
		F( ents, env, "FindInCone", EntsFindInCone ); F( ents, env, "FindInBox", EntsFindInBox );
		F( ents, env, "GetAll", EntsGetAll ); F( ents, env, "Iterator", EntsIterator ); F( ents, env, "FindByName", EntsFindByName ); F( ents, env, "GetByIndex", EntsGetByIndex );
		var player = Lib( env, "player" );
		F( player, env, "GetAll", PlayerGetAll ); F( player, env, "GetHumans", PlayerGetAll ); F( player, env, "Iterator", PlayerIterator ); F( player, env, "GetByID", PlayerGetByID ); F( player, env, "GetCount", PlayerGetCount );

		var net = Lib( env, "net" );
		string[] nn = { "Start", "Receive", "Send", "Broadcast", "SendToServer", "WriteString", "WriteBool", "WriteInt", "WriteUInt", "WriteFloat", "WriteDouble",
			"WriteEntity", "WriteVector", "WriteNormal", "WriteAngle", "WriteTable", "WriteColor", "WriteData", "ReadString", "ReadBool", "ReadInt", "ReadUInt",
			"ReadFloat", "ReadDouble", "ReadEntity", "ReadVector", "ReadNormal", "ReadAngle", "ReadTable", "ReadColor", "ReadData", "BytesWritten", "SendOmit", "SendPVS",
			"SendPAS", "Incoming", "WriteBit", "ReadBit" };
		int[] ni = { NetStart, NetReceive, NetSend, NetBroadcast, NetSendToServer, NetWriteString, NetWriteBool, NetWriteInt, NetWriteInt, NetWriteFloat, NetWriteFloat,
			NetWriteEntity, NetWriteVector, NetWriteVector, NetWriteAngle, NetWriteTable, NetWriteColor, NetWriteData, NetReadString, NetReadBool, NetReadInt, NetReadInt,
			NetReadFloat, NetReadFloat, NetReadEntity, NetReadVector, NetReadVector, NetReadAngle, NetReadTable, NetReadColor, NetReadData, NetBytesWritten, NetSendOmit, NetSend,
			NetSend, NetIncoming, NetWriteBool, NetReadBool };
		for ( int i = 0; i < nn.Length; i++ ) F( net, env, nn[i], ni[i] );

		var util = Lib( env, "util" );
		F( util, env, "TraceLine", TraceLineFn ); F( util, env, "TraceHull", TraceHullFn ); F( util, env, "PointContents", PointContents );
		F( util, env, "TraceEntity", TraceEntityFn ); F( util, env, "TraceEntityHull", TraceEntityFn );
		GmcUtil.Install( env );
	}

	// ---- entities --------------------------------------------------------------------------

	public static LuaEntity Wrap( GameObject go )
	{
		if ( go is null || !go.IsValid() ) return State.Null;
		if ( State.Cache.TryGetValue( go, out var e ) && e.Alive ) return e;
		e = new LuaEntity( go );
		e.Index = State.NextIndex++;
		var p = go.Components.Get<Player>();
		if ( p is not null ) { e.IsPlayerEnt = true; e.ClassName = "player"; }
		else if ( go.Components.Get<Sandbox.Npcs.BaseNpc>() is { } npc ) { e.Npc = npc; e.ClassName = "npc_citizen"; }
		State.Cache[go] = e;
		return e;
	}

	static LuaEntity Ent( object[] a, int i )
	{
		if ( LuaOps.At( a, i ) is LuaEntity e ) return e;
		throw new LuaError( "bad argument #" + ( i + 1 ) + " (Entity expected, got " + LuaOps.TypeName( LuaOps.At( a, i ) ) + ")" );
	}

	/// <summary>GetClass: a Sandbox NPC that is an enemy answers as a Combine soldier (its faction can change), the others as citizens.</summary>
	static string ClassOf( LuaEntity e )
	{
		if ( e.Npc is not null && e.ClassName == "npc_citizen" && e.Npc.IsValid() && e.Npc.Faction == "enemy" ) return "npc_combine_s";
		return e.ClassName;
	}

	/// <summary>The entity whose own stored values are meant: like Live, but a view model that isn't showing is itself, not its owner.</summary>
	static LuaEntity Own( object[] a ) => Ent( a, 0 ).VmOwner is not null ? Ent( a, 0 ) : Live( a );

	/// <summary>The entity that holds the networked values: the server's, for a weapon's client-side instance.</summary>
	static LuaEntity Net( object[] a ) => Ent( a, 0 ).Shared ?? Ent( a, 0 );

	static LuaEntity Live( object[] a )
	{
		var e = Ent( a, 0 );
		// GMod's view model always exists: while none is showing, its owner answers for it.
		if ( !e.Alive && e.VmOwner is not null && e.VmOwner.Alive ) return e.VmOwner;
		if ( !e.Alive ) throw new LuaError( "Tried to use a NULL entity!" );
		return e;
	}

	static object[] R( object v ) => new object[] { v };

	static LuaVec ToVec( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 ToV3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );

	static LuaAng ToAng( Rotation r )
	{
		var an = r.Angles();
		return new LuaAng( an.pitch, an.yaw, an.roll );
	}

	static Rotation ToRot( LuaAng a ) => Rotation.From( (float)a.P, (float)a.Y, (float)a.R );

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		if ( id >= 1100 ) return GmcEngine.Dispatch( f, id, a );
		if ( id >= 1000 ) return GmcDraw.Dispatch( f, id, a );
		if ( id < 300 ) return EntFn( f, id, a );
		if ( id < 400 ) return WorldFn( f, id, a );
		if ( id < 500 ) return NetFn( f, id, a );
		if ( id < 600 ) return TraceFn( f, id, a );
		if ( id >= 900 ) return GmcUtil.Dispatch( f, id, a );
		if ( id >= 800 ) return GmcPhys.Dispatch( f, id, a );
		return GmcWeapons.Dispatch( f, id, a );
	}

	/// <summary>
	/// FindMetaTable( "Entity" / "Player" / "Weapon" ). Shared files run in both Lua states and define the same methods twice,
	/// each closing over its own SERVER and CLIENT. The entities are the server's, so the client state writes to an overlay:
	/// the server's version wins, and methods only the client defines are still found.
	/// </summary>
	public static LuaTable MetaFor( LuaEnv env, string name )
	{
		var real = name == "Player" ? GmcWeapons.PlayerMethods : name == "Weapon" ? GmcWeapons.Methods : EntMethods;
		var box = GmcState.Box;
		if ( box.ServerEnv is null || env.Root != box.ClientEnv ) return real;
		var key = name == "Player" || name == "Weapon" ? name : "Entity";
		if ( State.ClientMetas.TryGetValue( key, out var o ) && State.ClientMetasOf == env.Root ) return o;
		if ( State.ClientMetasOf != env.Root ) { State.ClientMetas.Clear(); State.ClientMetasOf = env.Root; }
		o = new LuaTable();
		var meta = new LuaTable();
		meta.RawSet( "__index", real );
		o.Meta = meta;
		State.ClientMetas[key] = o;
		return o;
	}

	static object ClientMethod( LuaEntity e, string name )
	{
		if ( State.ClientMetas.Count == 0 ) return null;
		if ( e.IsPlayerEnt && State.ClientMetas.TryGetValue( "Player", out var p ) && p.RawGetStr( name ) is { } pm ) return pm;
		if ( e.Swep is not null && State.ClientMetas.TryGetValue( "Weapon", out var w ) && w.RawGetStr( name ) is { } wm ) return wm;
		return State.ClientMetas.TryGetValue( "Entity", out var t ) ? t.RawGetStr( name ) : null;
	}

	public static bool IsNpc( LuaEntity e ) => e.Alive && e.Go.Root.Components.Get<Sandbox.Npcs.BaseNpc>( FindMode.EverythingInSelfAndDescendants ) is not null;

	/// <summary>
	/// The Lua entity an engine object belongs to. Traces, touches and ents.Find* all use this, so they agree:
	/// the scripted entity, player, NPC or rigidbody at or above it; the map's own geometry is the world entity.
	/// </summary>
	public static LuaEntity EntOf( GameObject go )
	{
		if ( go is null || !go.IsValid() ) return State.World;
		if ( go.Tags.Has( "world" ) ) return State.World;
		var ent = go.Components.GetInAncestorsOrSelf<LuaEnt>();
		if ( ent is not null ) return Wrap( ent.GameObject );
		var player = go.Components.GetInAncestorsOrSelf<Player>();
		if ( player is not null ) return Wrap( player.GameObject );
		var npc = go.Components.GetInAncestorsOrSelf<Sandbox.Npcs.BaseNpc>();
		if ( npc is not null ) return Wrap( npc.GameObject );
		var rb = go.Components.GetInAncestorsOrSelf<Rigidbody>();
		return Wrap( rb is not null ? rb.GameObject : go.Root );
	}

	/// <summary>The engine component that holds an entity's health (an NPC, a breakable prop), or null.</summary>
	static Component.IDamageable HealthOf( LuaEntity e )
	{
		if ( e.Scripted is not null || e.Swep is not null || e.IsPlayerEnt ) return null;
		foreach ( var d in e.Go.Components.GetAll<Component.IDamageable>( FindMode.EverythingInSelfAndDescendants ) )
			if ( d.MaxHealth > 0f ) return d;
		return null;
	}

	static object[] HealthFn( int id, object[] a )
	{
		var e = Ent( a, 0 );
		bool set = id == EntSetHealth || id == EntSetMaxHealth || id == EntSetArmor || id == EntSetMaxArmor;
		if ( !e.Alive ) return set ? LuaOps.Empty : R( 0.0 );
		double v = set ? Math.Truncate( GmcMath.Num( a, 1 ) ) : 0;
		var pl = e.IsPlayerEnt ? e.Go.Components.Get<Player>() : null;
		if ( pl is not null )
		{
			if ( id == EntHealth ) return R( Math.Ceiling( (double)pl.Health ) );      // whole numbers, as in GMod
			if ( id == EntGetMaxHealth ) return R( (double)pl.MaxHealth );
			if ( id == EntArmor ) return R( (double)pl.Armour );
			if ( id == EntGetMaxArmor ) return R( (double)pl.MaxArmour );
			if ( id == EntSetHealth ) pl.Health = (float)v;
			else if ( id == EntSetMaxHealth ) pl.MaxHealth = (float)v;
			else if ( id == EntSetArmor ) pl.Armour = (float)v;
			else pl.MaxArmour = (float)v;
			return LuaOps.Empty;
		}
		if ( id >= EntArmor ) return set ? LuaOps.Empty : R( 0.0 );
		var dmg = HealthOf( e );
		if ( dmg is not null )
		{
			if ( id == EntHealth ) return R( Math.Ceiling( (double)dmg.Health ) );
			// An engine NPC below 1 health dies on the spot; GMod's waits for the next hit.
			if ( id == EntSetHealth ) { dmg.Health = (float)( e.Npc is not null ? Math.Max( 1, v ) : v ); return LuaOps.Empty; }
			// The engine's maximum is only settable on NPCs.
			if ( id == EntSetMaxHealth ) { e.MaxHealthValue = v; if ( e.Npc is not null && e.Npc.IsValid() ) e.Npc.MaxHealth = (float)Math.Max( 1, v ); return LuaOps.Empty; }
			return R( e.MaxHealthValue > 0 ? e.MaxHealthValue : (double)dmg.MaxHealth );
		}
		if ( id == EntHealth ) return R( e.HealthValue );
		if ( id == EntGetMaxHealth ) return R( e.MaxHealthValue );
		if ( id == EntSetHealth ) e.HealthValue = v; else e.MaxHealthValue = v;
		return LuaOps.Empty;
	}

	static object[] EntFn( GmcNative f, int id, object[] a )
	{
		if ( GmcWeapons.State.Client && ( id == EntSetPos || id == EntSetAngles || id == EntRemove || id == EntSpawn || id == EntTakeDamage || id == EntTakeDamageInfo
			|| id == EntSetHealth || id == EntSetMaxHealth || id == EntSetArmor || id == EntSetMaxArmor ) ) return LuaOps.Empty;
		if ( id == EntHealth || ( id >= EntSetHealth && id <= EntSetMaxArmor ) ) return HealthFn( id, a );
		switch ( id )
		{
			case EntIndexFn:
			{
				var e = (LuaEntity)a[0];
				var k = LuaOps.At( a, 1 );
				if ( k is string ks )
				{
					var field = e.Fields.RawGetStr( ks );
					if ( field is not null ) return R( field );
					if ( e.Shared is not null && ClientMethod( e, ks ) is { } own ) return R( own );
					if ( e.Swep is not null )
					{
						var wm = GmcWeapons.Methods.RawGetStr( ks );
						if ( wm is not null ) return R( wm );
					}
					if ( e.IsPlayerEnt )
					{
						var pm = GmcWeapons.PlayerMethods.RawGetStr( ks );
						if ( pm is not null ) return R( pm );
					}
					return R( EntMethods.RawGetStr( ks ) ?? ClientMethod( e, ks ) );
				}
				return R( e.Fields.RawGet( k ) );
			}
			case EntNewIndex: ( (LuaEntity)a[0] ).Fields.RawSet( LuaOps.At( a, 1 ), LuaOps.At( a, 2 ) ); return LuaOps.Empty;
			case EntEq: return R( LuaOps.Bool( a[0] == a[1] || ( a[0] is LuaEntity x && a[1] is LuaEntity y && x != State.World && y != State.World && x.VmOwner is null && y.VmOwner is null && x.Go == y.Go ) ) );
			case EntToString:
			{
				var e = (LuaEntity)a[0];
				if ( e == State.World ) return R( "Entity [0][worldspawn]" );
				return R( e.Alive ? "Entity [" + e.Index + "][" + ClassOf( e ) + "]" : "[NULL Entity]" );
			}
			case EntIsValid: return R( LuaOps.Bool( Ent( a, 0 ).Alive ) );
			case EntAlive: { var e = Ent( a, 0 ); return R( LuaOps.Bool( e.Alive ) ); }
			case EntEntIndex: { var e = Ent( a, 0 ); return R( e == State.World ? 0.0 : e.Alive ? (double)e.Index : -1.0 ); }
			case EntGetClass: return R( Ent( a, 0 ) == State.World ? "worldspawn" : Ent( a, 0 ).VmOwner is not null ? "viewmodel" : ClassOf( Live( a ) ) );
			case EntSetClass: Live( a ).ClassName = LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case EntGetPos: return R( Ent( a, 0 ) == State.World ? new LuaVec( 0, 0, 0 ) : ToVec( Live( a ).Go.WorldPosition ) );
			case EntSetPos: Live( a ).Go.WorldPosition = ToV3( GmcMath.Vec( a, 1 ) ); return LuaOps.Empty;
			case EntGetAngles: return R( ToAng( Live( a ).Go.WorldRotation ) );
			case EntSetAngles: Live( a ).Go.WorldRotation = ToRot( GmcMath.Ang( a, 1 ) ); return LuaOps.Empty;
			case EntGetForward: { var v = Live( a ).Go.WorldRotation.Forward; return R( ToVec( v ) ); }
			case EntGetRight: { var v = Live( a ).Go.WorldRotation.Right; return R( ToVec( v ) ); }
			case EntGetUp: { var v = Live( a ).Go.WorldRotation.Up; return R( ToVec( v ) ); }
			case EntWorldSpaceCenter: return R( ToVec( Live( a ).Go.GetBounds().Center ) );
			case EntGetModel: return R( Live( a ).Fields.RawGetStr( "_model" ) ?? "" );
			case EntSetModel: { var me = Live( a ); me.Fields.RawSet( "_model", LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ) ); if ( me.Scripted is not null && me.Scripted.Spawned ) GmcEnts.ApplyModel( me ); return LuaOps.Empty; }
			case EntRemove:
			{
				var e = Ent( a, 0 );
				if ( e.Scripted is not null ) e.Scripted.Removing = true;
				if ( e.Alive && !e.IsPlayerEnt ) e.Go.Destroy();      // deferred by the engine: the entity stays usable for the rest of this frame, as in GMod
				return LuaOps.Empty;
			}
			case EntGetOwner: return R( Ent( a, 0 ).Fields.RawGetStr( "_owner" ) ?? State.Null );
			case EntSetOwner: Live( a ).Fields.RawSet( "_owner", LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case EntIsPlayer: return R( LuaOps.Bool( Ent( a, 0 ).IsPlayerEnt && Ent( a, 0 ).Alive ) );
			case EntIsNPC:
			{
				var e = Ent( a, 0 );
				return R( LuaOps.Bool( IsNpc( e ) ) );
			}
			case EntTakeDamageInfo:
			{
				// ent:TakeDamageInfo( dmginfo ): dmginfo is our PropObject (fields under "\u0001Name").
				var di = LuaOps.At( a, 1 ) as LuaTable;
				if ( di is null ) return LuaOps.Empty;
				double amount = di.RawGetStr( "\u0001Damage" ) is double dd ? dd : 0;
				ApplyDamage( Ent( a, 0 ), amount, di.RawGetStr( "\u0001Attacker" ) as LuaEntity, di.RawGetStr( "\u0001Inflictor" ) as LuaEntity,
					di.RawGetStr( "\u0001DamageType" ) is double dt ? dt : 0 );
				return LuaOps.Empty;
			}
			case EntTakeDamage:
				ApplyDamage( Ent( a, 0 ), LuaOps.At( a, 1 ) is double td ? td : 0, LuaOps.At( a, 2 ) as LuaEntity, LuaOps.At( a, 3 ) as LuaEntity, 0 );
				return LuaOps.Empty;
			case EntIsWeapon: case EntIsVehicle: case EntFalse: return R( LuaOps.False );
			case EntGetTable: return R( Own( a ).Fields );
			case EntGetVar: return R( Own( a ).Fields.RawGet( LuaOps.At( a, 1 ) ) ?? LuaOps.At( a, 2 ) );
			case EntSetVar: Own( a ).Fields.RawSet( LuaOps.At( a, 1 ), LuaOps.At( a, 2 ) ); return LuaOps.Empty;
			case EntSpawn: GmcEnts.Spawn( Ent( a, 0 ) ); return LuaOps.Empty;
			case EntNoop: return LuaOps.Empty;
			case EntNextThink: { var ne = Live( a ); if ( ne.Scripted is not null ) ne.Scripted.NextThink = GmcMath.Num( a, 1 ); return LuaOps.Empty; }
			case EntGetVelocity:
			{
				var rb = Live( a ).Go.Components.Get<Rigidbody>();
				return R( rb is not null ? ToVec( rb.Velocity ) : new LuaVec( 0, 0, 0 ) );
			}
			case EntEyePos: { var e = Live( a ); return R( ToVec( e.Go.WorldPosition + Vector3.Up * 64 ) ); }
			case EntEyeAngles: case EntGetAimVector: return R( id == EntEyeAngles ? ToAng( Live( a ).Go.WorldRotation ) : ToVec( Live( a ).Go.WorldRotation.Forward ) );
			case EntName: return R( Ent( a, 0 ).Go?.Name ?? "" );
			case EntNick: return R( Ent( a, 0 ).Go?.Name ?? "" );
			case EntUserID: return R( (double)Ent( a, 0 ).Index );
			case EntSteamID: return R( "STEAM_0:0:0" );
			case EntGetActiveWeapon: return R( State.Null );
			case EntIsOnGround: return R( LuaOps.Bool( Ent( a, 0 ).Go?.Components.Get<PlayerController>() is not { } gpc || gpc.IsOnGround ) );
			case EntSetNW: if ( Ent( a, 0 ).Shared is not null ) return LuaOps.Empty; Own( a ).Fields.RawSet( "_nw_" + LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ), LuaOps.At( a, 2 ) ); return LuaOps.Empty;
			case EntGetNW: return R( Net( a ).Fields.RawGetStr( "_nw_" + LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ) ) ?? LuaOps.At( a, 2 ) ?? NetDefault( f.FnName ) );
			case EntGetNWString: return R( Net( a ).Fields.RawGetStr( "_nw_" + LuaOps.ToStringRaw( LuaOps.At( a, 1 ) ) ) ?? LuaOps.At( a, 2 ) ?? "" );
			case EntLocalToWorld:
			{
				var e = Live( a ); var l = GmcMath.Vec( a, 1 );
				return R( ToVec( e.Go.WorldTransform.PointToWorld( ToV3( l ) ) ) );
			}
			case EntWorldToLocal:
			{
				var e = Live( a ); var l = GmcMath.Vec( a, 1 );
				return R( ToVec( e.Go.WorldTransform.PointToLocal( ToV3( l ) ) ) );
			}
			case EntStub:
			{
				var api = GmcApi.State.For( f.Env );
				if ( api.Warned.Add( "Entity:" + f.FnName ) ) api.Unsupported.Add( "Entity:" + f.FnName );
				return LuaOps.Empty;
			}
		}
		throw new LuaError( "unknown entity function " + id );
	}

	/// <summary>What GetNWInt( "x" ) and the like give before anything was set.</summary>
	static object NetDefault( string fn )
	{
		if ( fn.EndsWith( "Int" ) || fn.EndsWith( "Float" ) ) return 0.0;
		if ( fn.EndsWith( "Bool" ) ) return LuaOps.False;
		if ( fn.EndsWith( "Entity" ) ) return State.Null;
		if ( fn.EndsWith( "Vector" ) ) return new LuaVec( 0, 0, 0 );
		return fn.EndsWith( "Angle" ) ? new LuaAng( 0, 0, 0 ) : null;
	}

	// ---- ents / player ---------------------------------------------------------------------

	static IEnumerable<Player> AllPlayers() => Game.ActiveScene.GetAllComponents<Player>();

	/// <summary>
	/// Every entity Lua can know about, once each: made by ents.Create or the spawn menu, Lua weapons, players,
	/// Sandbox's NPCs and props. ents.GetAll and all the ents.Find* functions start from this.
	/// </summary>
	static List<LuaEntity> AllEnts()
	{
		var all = new List<LuaEntity>();
		var seen = new HashSet<LuaEntity>();
		int kept = 0;
		for ( int i = 0; i < State.Created.Count; i++ )
		{
			var e = State.Created[i];
			if ( !e.Alive ) continue;
			State.Created[kept++] = e;                 // removed ones leave the list
			if ( seen.Add( e ) ) all.Add( e );
		}
		State.Created.RemoveRange( kept, State.Created.Count - kept );
		foreach ( var i in GmcEnts.State.Insts.Values ) if ( i.Ent is not null && i.Ent.Alive && seen.Add( i.Ent ) ) all.Add( i.Ent );
		foreach ( var i in GmcWeapons.State.Insts.Values ) if ( i.Ent is not null && i.Ent.Alive && seen.Add( i.Ent ) ) all.Add( i.Ent );
		var scene = Game.ActiveScene;
		if ( scene is null ) return all;
		foreach ( var p in AllPlayers() ) { var e = Wrap( p.GameObject ); if ( seen.Add( e ) ) all.Add( e ); }
		foreach ( var n in scene.GetAllComponents<Sandbox.Npcs.BaseNpc>() ) { var e = Wrap( n.GameObject ); if ( seen.Add( e ) ) all.Add( e ); }
		foreach ( var p in scene.GetAllComponents<Prop>() ) { var e = EntOf( p.GameObject ); if ( e.Alive && seen.Add( e ) ) all.Add( e ); }
		return all;
	}

	static LuaTable ListOf( List<LuaEntity> ents )
	{
		var t = new LuaTable();
		double n = 0;
		foreach ( var e in ents ) t.RawSet( ++n, e );
		return t;
	}

	/// <summary>ents.FindByClass patterns: '*' stands for anything, anywhere; case doesn't matter.</summary>
	public static bool Wild( string pattern, string text )
	{
		pattern = pattern.ToLowerInvariant();
		text = ( text ?? "" ).ToLowerInvariant();
		int p = 0, t = 0, star = -1, mark = 0;
		while ( t < text.Length )
		{
			if ( p < pattern.Length && pattern[p] == '*' ) { star = p++; mark = t; }
			else if ( p < pattern.Length && pattern[p] == text[t] ) { p++; t++; }
			else if ( star >= 0 ) { p = star + 1; t = ++mark; }
			else return false;
		}
		while ( p < pattern.Length && pattern[p] == '*' ) p++;
		return p == pattern.Length;
	}

	static object[] WorldFn( GmcNative f, int id, object[] a )
	{
		var scene = Game.ActiveScene;
		if ( id == EntsCreate && GmcWeapons.State.Client ) return R( State.Null );      // the server's run makes it
		switch ( id )
		{
			case GetEntityFn:
			{
				int i = (int)GmcMath.Num( a, 0 );
				foreach ( var e in State.Cache.Values ) if ( e.Index == i && e.Alive ) return R( e );
				return R( State.Null );
			}
			case LocalPlayerFn:
			{
				if ( scene is null ) return R( State.Null );
				foreach ( var p in AllPlayers() ) if ( !p.IsProxy ) return R( Wrap( p.GameObject ) );
				return R( State.Null );
			}
			case PlayerGetAll:
			{
				var t = new LuaTable();
				double n = 0;
				if ( scene is not null )
					foreach ( var p in AllPlayers() ) t.RawSet( ++n, Wrap( p.GameObject ) );
				return R( t );
			}
			case PlayerGetCount: return R( scene is null ? 0.0 : (double)AllPlayers().Count() );
			case PlayerGetByID:
			{
				int want = (int)GmcMath.Num( a, 0 ), i = 0;
				if ( scene is not null )
					foreach ( var p in AllPlayers() ) if ( ++i == want ) return R( Wrap( p.GameObject ) );
				return R( State.Null );
			}
			case EntsCreate:
			{
				var asked = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				var scripted = GmcEnts.Create( f.Env, asked ) ?? GmcEngine.Create( f.Env, asked );
				if ( scripted is not null ) { State.Created.Add( scripted ); return R( scripted ); }
				var go = new GameObject( true, LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ) );
				var e = Wrap( go );
				e.ClassName = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				State.Created.Add( e );
				return R( e );
			}
			case PlayerIterator: return new object[] { new GmcNative( f.Env, EntsIterNext, "iterator" ), WorldFn( f, PlayerGetAll, LuaOps.Empty )[0], 0.0 };
			case EntsIterator:
			{
				// for _, ent in ents.Iterator() do ... end
				var all = (LuaTable)WorldFn( f, EntsGetAll, LuaOps.Empty )[0];
				return new object[] { new GmcNative( f.Env, EntsIterNext, "iterator" ), all, 0.0 };
			}
			case EntsIterNext:
			{
				var next = (double)a[1] + 1;
				var v = ( (LuaTable)a[0] ).RawGetNum( next );
				return v is null ? LuaOps.Empty : new object[] { next, v };
			}
			case EntsGetAll: return R( ListOf( AllEnts() ) );
			case EntsGetByIndex: return WorldFn( f, GetEntityFn, a );
			case EntsFindByClass:
			case EntsFindByName:
			{
				var want = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) );
				var found = new List<LuaEntity>();
				foreach ( var e in AllEnts() )
					if ( Wild( want, id == EntsFindByClass ? ClassOf( e ) : e.Go.Name ) ) found.Add( e );
				return R( ListOf( found ) );
			}
			case EntsFindInSphere:
			{
				var c = ToV3( GmcMath.Vec( a, 0 ) );
				return R( Near( c, (float)GmcMath.Num( a, 1 ), Vector3.Zero, -2f ) );
			}
			case EntsFindInCone:
			{
				// ents.FindInCone( origin, direction, range, cosine )
				var c = ToV3( GmcMath.Vec( a, 0 ) );
				return R( Near( c, (float)GmcMath.Num( a, 2 ), ToV3( GmcMath.Vec( a, 1 ) ).Normal, (float)GmcMath.Num( a, 3 ) ) );
			}
			case EntsFindInBox:
			{
				var box = BBox.FromPoints( new[] { ToV3( GmcMath.Vec( a, 0 ) ), ToV3( GmcMath.Vec( a, 1 ) ) } );
				var found = new List<LuaEntity>();
				var seen = new HashSet<LuaEntity>();
				if ( scene is null ) return R( new LuaTable() );
				foreach ( var go in scene.FindInPhysics( box ) )
				{
					var e = EntOf( go );
					if ( e.Alive && seen.Add( e ) ) found.Add( e );
				}
				foreach ( var e in AllEnts() ) if ( box.Contains( e.Go.WorldPosition ) && seen.Add( e ) ) found.Add( e );
				return R( ListOf( found ) );
			}
		}
		throw new LuaError( "unknown world function " + id );
	}

	/// <summary>Everything with a collider in range (players, NPCs, props, scripted entities) plus the entities without one.</summary>
	static LuaTable Near( Vector3 at, float radius, Vector3 dir, float cosine )
	{
		var t = new LuaTable();
		var scene = Game.ActiveScene;
		if ( scene is null ) return t;
		var found = new HashSet<LuaEntity>();
		foreach ( var go in scene.FindInPhysics( new Sphere( at, radius ) ) )
		{
			var e = EntOf( go );
			if ( e.Alive ) found.Add( e );
		}
		foreach ( var e in AllEnts() ) if ( ( e.Go.WorldPosition - at ).Length <= radius ) found.Add( e );
		double n = 0;
		foreach ( var e in found )
		{
			if ( cosine > -1f && Vector3.Dot( ( e.Go.GetBounds().Center - at ).Normal, dir ) < cosine ) continue;
			t.RawSet( ++n, e );
		}
		return t;
	}

	// ---- traces ----------------------------------------------------------------------------

	/// <summary>util.TraceLine( args ) for native callers.</summary>
	public static object[] Trace( GmcNative f, LuaTable args ) => TraceFn( f, TraceLineFn, new object[] { args } );

	static object[] TraceFn( GmcNative f, int id, object[] a )
	{
		if ( id == PointContents ) return R( 0.0 );
		if ( id == TraceEntityFn )
		{
			// util.TraceEntity( trace, ent ): a hull trace the size of the entity, as it stands now.
			var given = LuaOps.At( a, 0 ) as LuaTable;
			var size = LuaOps.At( a, 1 ) as LuaEntity;
			if ( given is null || size is null || !size.Alive ) throw new LuaError( "bad argument to 'TraceEntity' (table and Entity expected)" );
			var hull = new LuaTable();
			for ( int pos = given.NextPosition( -1 ); pos >= 0; pos = given.NextPosition( pos ) ) hull.RawSet( given.KeyAt( pos ), given.ValueAt( pos ) );
			var bb = size.Go.GetBounds();
			var at = size.Go.WorldPosition;
			hull.RawSet( "mins", size.IsPlayerEnt ? new LuaVec( -16, -16, 0 ) : ToVec( bb.Mins - at ) );
			hull.RawSet( "maxs", size.IsPlayerEnt ? new LuaVec( 16, 16, 72 ) : ToVec( bb.Maxs - at ) );
			return TraceFn( f, TraceHullFn, new object[] { hull } );
		}
		var args = LuaOps.At( a, 0 ) as LuaTable;
		if ( args is null ) throw new LuaError( "bad argument #1 to 'TraceLine' (table expected)" );
		var start = args.RawGetStr( "start" ) as LuaVec ?? new LuaVec( 0, 0, 0 );
		var end = args.RawGetStr( "endpos" ) as LuaVec ?? start;
		var scene = Game.ActiveScene;
		if ( scene is null ) return R( new LuaTable() );
		var from = ToV3( start );
		var to = ToV3( end );
		var tr = scene.Trace.Ray( from, to );
		if ( id == TraceHullFn )
		{
			var mins = args.RawGetStr( "mins" ) as LuaVec ?? new LuaVec( -1, -1, -1 );
			var maxs = args.RawGetStr( "maxs" ) as LuaVec ?? new LuaVec( 1, 1, 1 );
			tr = scene.Trace.Box( new BBox( ToV3( mins ), ToV3( maxs ) ), from, to );
		}
		// Masks without CONTENTS_MONSTER (MASK_SOLID_BRUSHONLY, MASK_OPAQUE, MASK_VISIBLE...) see only the map.
		if ( args.RawGetStr( "mask" ) is double mask )
		{
			long m = (long)mask;
			if ( ( m & 1 ) != 0 && ( m & 33554432 ) == 0 ) tr = tr.WithTag( "world" );
			else if ( ( m & 1073741824 ) != 0 ) tr = tr.UseHitboxes();
		}
		var filter = args.RawGetStr( "filter" );
		if ( filter is LuaEntity fe && fe.Alive ) tr = tr.IgnoreGameObjectHierarchy( fe.Go );
		else if ( filter is LuaTable ft )
			for ( int i = 1; ft.RawGet( (double)i ) is LuaEntity fi; i++ )
				if ( fi.Alive ) tr = tr.IgnoreGameObjectHierarchy( fi.Go );
		var r = tr.Run();
		if ( filter is LuaFunction ff )
		{
			// filter = function( ent ) return shouldHit end
			for ( int tries = 0; tries < 16 && r.Hit; tries++ )
			{
				var hit = EntOf( r.GameObject );
				if ( !hit.Alive || LuaOps.Truthy( LuaOps.Call1( ff, hit ) ) ) break;
				tr = tr.IgnoreGameObjectHierarchy( hit.Go );
				r = tr.Run();
			}
		}
		return R( GmcWeapons.TraceTable( r, from ) );
	}

	// ---- net -------------------------------------------------------------------------------
	// The server and client Lua states of this process talk through a queue pumped every frame.

	static LuaEnv Other( LuaEnv env )
	{
		var box = GmcState.Box;
		return env.Root == box.ServerEnv ? box.ClientEnv : box.ServerEnv;
	}

	static string RealmOf( LuaEnv env ) => env.Root == GmcState.Box.ServerEnv ? "server" : "client";

	static GmcNetMsg Cur( LuaEnv env, bool writing )
	{
		var d = writing ? State.Writing : State.Reading;
		if ( !d.TryGetValue( env.Root, out var m ) || m is null ) throw new LuaError( writing ? "net.Write called without net.Start" : "net.Read called outside a net.Receive callback" );
		return m;
	}

	static object NextValue( GmcNetMsg m )
	{
		if ( m.Pos >= m.Values.Count ) return null;
		return m.Values[m.Pos++];
	}

	static object[] NetFn( GmcNative f, int id, object[] a )
	{
		var env = f.Env.Root;
		switch ( id )
		{
			case NetStart:
				State.Writing[env] = new GmcNetMsg { Name = LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ), FromRealm = RealmOf( env ) };
				return R( LuaOps.True );
			case NetReceive:
			{
				if ( !State.NetReceivers.TryGetValue( env, out var d ) ) { d = new Dictionary<string, object>(); State.NetReceivers[env] = d; }
				d[LuaOps.ToStringRaw( LuaOps.At( a, 0 ) ).ToLowerInvariant()] = LuaOps.At( a, 1 );
				return LuaOps.Empty;
			}
			case NetSend: case NetBroadcast: case NetSendToServer: case NetSendOmit:
			{
				var m = Cur( env, true );
				State.Writing.Remove( env );
				if ( id == NetSendToServer && RealmOf( env ) != "client" ) return LuaOps.Empty;
				if ( id != NetSendToServer && RealmOf( env ) != "server" ) return LuaOps.Empty;
				State.NetQueue.Add( m );
				return LuaOps.Empty;
			}
			case NetWriteString: case NetWriteBool: case NetWriteInt: case NetWriteFloat: case NetWriteEntity: case NetWriteVector: case NetWriteAngle:
			case NetWriteTable: case NetWriteColor:
			{
				var v = LuaOps.At( a, 0 );
				if ( id == NetWriteVector ) v = ( (LuaVec)v ).Copy();
				else if ( id == NetWriteAngle ) v = ( (LuaAng)v ).Copy();
				Cur( env, true ).Values.Add( v );
				return LuaOps.Empty;
			}
			case NetWriteData: Cur( env, true ).Values.Add( LuaOps.At( a, 0 ) ); return LuaOps.Empty;
			case NetReadString: case NetReadBool: case NetReadInt: case NetReadFloat: case NetReadEntity: case NetReadVector: case NetReadAngle:
			case NetReadTable: case NetReadColor: case NetReadData:
				return R( NextValue( Cur( env, false ) ) );
			case NetBytesWritten: return R( (double)Cur( env, true ).Values.Count );
			case NetIncoming: return R( 0.0 );
		}
		throw new LuaError( "unknown net function " + id );
	}

	/// <summary>Delivers queued net messages to the other state's receivers. Called every frame.</summary>
	public static void PumpNet()
	{
		int guard = 0;
		while ( State.NetQueue.Count > 0 && guard++ < 1000 )
		{
			var m = State.NetQueue[0];
			State.NetQueue.RemoveAt( 0 );
			var box = GmcState.Box;
			var target = m.FromRealm == "server" ? box.ClientEnv : box.ServerEnv;
			if ( target is null ) continue;
			if ( !State.NetReceivers.TryGetValue( target.Root, out var d ) || !d.TryGetValue( m.Name.ToLowerInvariant(), out var fn ) ) continue;
			m.Pos = 0;
			State.Reading[target.Root] = m;
			try
			{
				object ply = null;
				if ( m.FromRealm == "client" )
					foreach ( var p in AllPlayers() ) { ply = Wrap( p.GameObject ); break; }
				LuaOps.Call2( fn, (double)m.Values.Count, ply );
			}
			catch ( LuaError e )
			{
				box.Errors.Add( "net." + m.Name + ": " + e.Traceback() );
				Log.Warning( "[gmodcompat] net receiver '" + m.Name + "': " + e.Traceback() );
			}
			State.Reading.Remove( target.Root );
		}
	}
}


