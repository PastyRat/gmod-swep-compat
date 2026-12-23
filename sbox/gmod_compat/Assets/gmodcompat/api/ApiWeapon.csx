//
// The weapon side of GMod's API: Weapon methods (the self of a SWEP), the Player methods weapons use
// (ammo, aim, FireBullets, ViewPunch...), NetworkVar, and a few helpers shared with LuaSwep.
//
// A SWEP instance is a LuaEntity for the weapon's GameObject whose Fields table is a copy of
// weapons.Get( class ), so SWEP functions and fields resolve first, then these native methods.
// State that must survive script reloads lives in GmcSwepState, not in LuaSwep's own fields.
//

/// <summary>One Lua weapon in play.</summary>
public sealed class GmcSwepInst
{
	public LuaSwep Swep;
	public LuaEntity Ent;
	public LuaEnv Env;
	public string ClassName = "";
	public bool Inited, Deployed, GaveStartAmmo;
	public double Next1, Next2;         // CurTime values the weapon may next fire at
	public double ReloadEnd;
	public bool Reloading;
	public double Clip1, Clip2;
	public string HoldType = "pistol";
	public int Activity;
	public GameObject FirstPerson;      // the object with the view model's renderer, on the host's own screen only
	public Source1.ViewModel Vm;        // the animated GMod view model (null: none, a stand-in, or a guest's)
	public string VmClip = "", VmModelKey;   // view-model clip being followed for its sound events, and the model's path
	public double VmClipStart;
	public string SeqName = "";         // view-model sequence last asked for (SendWeaponAnim / by name), its length and activity
	public double SeqDuration = 1;
	public int SeqActivity;
	public double SeqStart;             // CurTime it started
	public bool ByName;                 // the last clip was played by sequence name (not by a mount method)
	public string BodyLast;             // the holder's last body gesture and when, so one shot doesn't start it twice
	public double BodyAt;
	// Sights and scopes (GmcSight): the client-side instance, the screen it was made for, and what ply:SetFOV / DrawViewModel asked for.
	public LuaEntity Client;
	public bool ClientMade;
	public double ClientW, ClientH;
	public readonly Dictionary<string, int> ClientErrors = new();
	public double FovFrom = 75, FovTo = 75, FovStart, FovTime;
	public bool HideView;
	public bool ShellReload, MountReload;   // inside RELOAD_START ... RELOAD_FINISH; a whole reload the mount plays and holds
	public long VmBody;                 // vm:SetBodygroup, packed as in LuaSwep.LookViewBody
	public int Skin, VmSkin;            // ent:SetSkin / vm:SetSkin (Source skins = the mount's "Skin N" material groups)
	public int VmClipNext;
	public bool Errored;                // a Lua error in this weapon was reported already
	public int Errors;
	public bool Latched1, Latched2;     // semi-automatic: already fired for the current press
	public int ControlCalls, PrimaryCalls, UpdateCalls, DownSeen, PressedSeen;   // diagnostics
}

/// <summary>One weapon's models on this machine (GmcLooks), and which of the synced settings they already have.</summary>
public sealed class GmcLook
{
	public GameObject WorldGo, StockGo, ViewGo;      // the engine's current world and view model; the stock stand-in
	public string DropPath, WorldPath, ViewPath;
	public int DropSkin = -1, WorldSkin = -1, ViewSkin = -1;
	public long ViewBody;
	public GameObject VmObject;
	public Source1.ViewModel Vm;
	public bool ViewFallback;
	public bool ShellReload;                         // inside RELOAD_START ... RELOAD_FINISH
	public string WaitClip, WaitAct;                 // asked for before the view model was there
	public float WaitFrom;
	public int Tracers;
	public List<GmcHudOp> Hud;                       // what the weapon's DrawHUD drew, for a screen of this size
	public double HudW, HudH;
	public string HudText;                           // a guest: the LookHud that Hud was read from
	public Vector3 SightPos;                         // eased towards the synced values on a guest
	public Rotation SightRot = Rotation.Identity;
	public float Aim = 75f;
	public PlayerController Turning;                 // whose LookSensitivity is multiplied by TurnBy right now
	public float TurnBy = 1f;
}

/// <summary>A player's view punch as Source works it out: the kick swings back like a damped spring.</summary>
public sealed class GmcPunch
{
	public double P, Y, R, VelP, VelY, VelR, At;
}

public sealed class GmcSwepState
{
	public readonly Dictionary<GameObject, GmcPunch> Punches = new();
	public readonly Dictionary<Guid, GmcLook> Looks = new();
	public bool MountAsked;
	public bool Client;           // a weapon's client side is running (GmcClient): reads work, changes to the world don't
	public string TestDown = "", TestPressed = "", TestReleased = "";      // tests only: ",action," lists that count as held / just pressed / just released
	public bool ForceAttack1, ForceAttack2;     // tests only: treat attack1 / attack2 as held (the real input path otherwise)
	public double KillHeldAt = -1000;     // tests only: ply:Kill is ignored within a second of this Time.Now
	public string GivePrefix;     // tests only: GmcSwepCheck.GiveAll gives only classes starting with this
	public string PendingClass;   // the Lua class GmcSwep.Give is picking up (LuaSwep.OnAdding reads it)
	public readonly Dictionary<int, string> ActNames = new();   // ACT_* number -> name, for SendWeaponAnim
	public readonly List<string> SeqNames = new();              // vm:LookupSequence( name ) ids (1-based)
	public readonly List<string> AnimLog = new();               // tests: activities sent, while LogAnims is on
	public bool LogAnims;
	public readonly Dictionary<Guid, GmcSwepInst> Insts = new();
	public readonly Dictionary<string, string> ClassBySlot = new();          // slot resource path -> GMod class
	public readonly Dictionary<string, int> AmmoIds = new();                  // lower-case ammo name -> id
	public readonly List<string> AmmoNames = new();
	public readonly Dictionary<GameObject, Dictionary<int, double>> Ammo = new();   // player -> ammo id -> reserve count
	public readonly Dictionary<GameObject, LuaVec> Punch = new();
	public readonly List<string> AllClasses = new();                         // every registered weapon class, sorted
	public readonly Dictionary<string, string> Titles = new();               // class -> the name shown to the player
	public readonly Dictionary<string, int> PrefabIndex = new();             // class -> lua_swep_NNN.prefab
	public bool Ready;
	public readonly Dictionary<string, Model> Models = new();
	public readonly Dictionary<string, int> ModelTries = new();
	public readonly Dictionary<string, float> ModelNext = new();
	public readonly Dictionary<GameObject, LuaEntity> ViewModels = new(), ViewModels2 = new();   // player -> ply:GetViewModel( 0 ) / ( 1 )
	public int SlotsFilled;
	public bool SlotsDone;
}

public static class GmcWeapons
{
	public static readonly GmcSwepState State = new GmcSwepState();
	public static readonly LuaTable Methods = new LuaTable();         // for weapon entities
	public static readonly LuaTable PlayerMethods = new LuaTable();   // for player entities

	public const int WGetOwner = 600, WClip1 = 601, WClip2 = 602, WSetClip1 = 603, WSetClip2 = 604, WGetPrimaryAmmoType = 605, WGetSecondaryAmmoType = 606,
		WSetNextPrimaryFire = 607, WSetNextSecondaryFire = 608, WGetNextPrimaryFire = 609, WGetNextSecondaryFire = 610, WDefaultReload = 611,
		WSendWeaponAnim = 612, WSetHoldType = 613, WGetHoldType = 614, WEmitSound = 615, WMaxClip1 = 616, WMaxClip2 = 617, WGetPrintName = 618,
		WNetworkVar = 619, WNetGet = 620, WNetSet = 621, WIsScripted = 622, WStub = 623, WGetActivity = 624, WSetNextFire = 625, WGetWeaponWorldModel = 626,
		WGetWeaponViewModel = 627, WIsReloading = 628, WReloadStub = 629, WGetSlot = 630, WSetSlot = 631, WSeq = 632, WSeq0 = 633, WBlast = 634, WSoundPlay = 635, WGetSequence = 636, WGetSeqAct = 637, WSetSkin = 638, WGetSkin = 639;
	public const int PGetShootPos = 650, PGetAimVector = 651, PViewPunch = 652, PFireBullets = 653, PGetAmmoCount = 654, PRemoveAmmo = 655, PGiveAmmo = 656,
		PSetAmmo = 657, PGetActiveWeapon = 658, PKeyDown = 659, PKeyPressed = 660, PKeyReleased = 661, PGetEyeTrace = 662, PStub = 663, PGive = 664,
		PStripWeapons = 665, PCrouching = 666, PGetViewModel = 667, PGetWeapons = 668, PHasWeapon = 669, PGetWeapon = 670, PSelectWeapon = 671, PNoop = 672,
		PEyeAngles = 673, PSetEyeAngles = 674, PGetWeaponCount = 675, PGesture = 676, PFalse = 677, PZero = 678, PTrue = 679, PUniqueID = 680, PEmit = 681, PDuration = 682, PStripWeapon = 683, PVmLookup = 684, PVmPlay = 685, PKill = 686, PVmGetSeq = 687, PVmSeqAct = 688, PVmValid = 689, PVmSetSkin = 690, PVmGetSkin = 691, PVmGetModel = 692, PVmGetMaterial = 693, PSprinting = 694, PVmPose = 695, PVmAttachment = 696, PVmCycle = 697, PView = 698, PMore = 699;

	static void F( LuaTable t, LuaEnv env, string name, int id ) => t.RawSet( name, new GmcNative( env, id, name ) );
	static object[] R( object v ) => new object[] { v };

	public static void Install( LuaEnv env )
	{
		// Always rebuilt: static state objects can outlive a script reload, and a stale table would miss new methods.
		{
			State.ViewModels.Clear(); State.ViewModels2.Clear();
			F( Methods, env, "GetOwner", WGetOwner ); F( Methods, env, "GetOwnerEntity", WGetOwner );
			F( Methods, env, "Clip1", WClip1 ); F( Methods, env, "Clip2", WClip2 ); F( Methods, env, "SetClip1", WSetClip1 ); F( Methods, env, "SetClip2", WSetClip2 );
			F( Methods, env, "GetPrimaryAmmoType", WGetPrimaryAmmoType ); F( Methods, env, "GetSecondaryAmmoType", WGetSecondaryAmmoType );
			F( Methods, env, "SetNextPrimaryFire", WSetNextPrimaryFire ); F( Methods, env, "SetNextSecondaryFire", WSetNextSecondaryFire );
			F( Methods, env, "GetNextPrimaryFire", WGetNextPrimaryFire ); F( Methods, env, "GetNextSecondaryFire", WGetNextSecondaryFire );
			F( Methods, env, "SetNextFire", WSetNextFire );
			F( Methods, env, "DefaultReload", WDefaultReload ); F( Methods, env, "SendWeaponAnim", WSendWeaponAnim );
			F( Methods, env, "SetHoldType", WSetHoldType ); F( Methods, env, "SetWeaponHoldType", WSetHoldType ); F( Methods, env, "GetHoldType", WGetHoldType );
			F( Methods, env, "EmitSound", WEmitSound ); F( Methods, env, "GetMaxClip1", WMaxClip1 ); F( Methods, env, "GetMaxClip2", WMaxClip2 );
			F( Methods, env, "GetPrintName", WGetPrintName );
			F( Methods, env, "IsScripted", WIsScripted ); F( Methods, env, "IsWeapon", WIsScripted ); F( Methods, env, "GetActivity", WGetActivity );
			F( Methods, env, "GetWeaponWorldModel", WGetWeaponWorldModel ); F( Methods, env, "GetWeaponViewModel", WGetWeaponViewModel );
			F( Methods, env, "SequenceDuration", WSeq ); F( Methods, env, "SelectWeightedSequence", WSeq0 ); F( Methods, env, "LookupSequence", WSeq0 );
			F( Methods, env, "SetSkin", WSetSkin ); F( Methods, env, "GetSkin", WGetSkin );
			F( Methods, env, "GetSequence", WGetSequence ); F( Methods, env, "GetSequenceActivity", WGetSeqAct );
			F( Methods, env, "GetSlot", WGetSlot ); F( Methods, env, "GetSlotPos", WGetSlot );
			string[] stubs = { "CallOnClient", "SetLastShootTime", "SetBodygroup", "SetAnimation", "StopSound",
				"SetNWVarProxy", "AddCallback", "DrawShadow", "SetNoDraw", "SetModel", "SetMaterial", "SetColor", "SetRenderMode", "SetSolid", "SetMoveType",
				"SetParent", "SetOwner", "SetLagCompensated", "DrawWorldModel", "DrawViewModel", "SetPos", "SetAngles", "Spawn", "Activate", "SetClip", "ResetSequence",
				"SetSequence", "ResetSequenceInfo", "SetCycle", "SetPlaybackRate", "SetNextPrimaryFireOnClient", "SetPlayerAnimation", "SetNetworkedBool" };
			foreach ( var n in stubs ) F( Methods, env, n, WStub );

			var utilLib = env.G.RawGetStr( "util" ) as LuaTable;
			if ( utilLib is null ) { utilLib = new LuaTable(); env.G.RawSet( "util", utilLib ); }
			F( utilLib, env, "BlastDamage", WBlast );
			var soundLib = env.G.RawGetStr( "sound" ) as LuaTable;
			if ( soundLib is null ) { soundLib = new LuaTable(); env.G.RawSet( "sound", soundLib ); }
			F( soundLib, env, "Play", WSoundPlay );
			F( PlayerMethods, env, "GetShootPos", PGetShootPos ); F( PlayerMethods, env, "GetAimVector", PGetAimVector );
			F( PlayerMethods, env, "ViewPunch", PViewPunch ); F( PlayerMethods, env, "FireBullets", PFireBullets );
			F( PlayerMethods, env, "GetAmmoCount", PGetAmmoCount ); F( PlayerMethods, env, "RemoveAmmo", PRemoveAmmo ); F( PlayerMethods, env, "GiveAmmo", PGiveAmmo );
			F( PlayerMethods, env, "SetAmmo", PSetAmmo ); F( PlayerMethods, env, "GetActiveWeapon", PGetActiveWeapon );
			F( PlayerMethods, env, "KeyDown", PKeyDown ); F( PlayerMethods, env, "KeyPressed", PKeyPressed ); F( PlayerMethods, env, "KeyReleased", PKeyReleased );
			F( PlayerMethods, env, "GetEyeTrace", PGetEyeTrace ); F( PlayerMethods, env, "GetEyeTraceNoCursor", PGetEyeTrace );
			F( PlayerMethods, env, "Give", PGive ); F( PlayerMethods, env, "StripWeapons", PStripWeapons ); F( PlayerMethods, env, "StripWeapon", PStripWeapon );
			F( PlayerMethods, env, "Crouching", PCrouching ); F( PlayerMethods, env, "IsSprinting", PSprinting ); F( PlayerMethods, env, "GetViewModel", PGetViewModel ); F( PlayerMethods, env, "GetWeapons", PGetWeapons );
			F( PlayerMethods, env, "HasWeapon", PHasWeapon ); F( PlayerMethods, env, "GetWeapon", PGetWeapon ); F( PlayerMethods, env, "SelectWeapon", PSelectWeapon );
			F( PlayerMethods, env, "EyeAngles", PEyeAngles ); F( PlayerMethods, env, "GetWeaponCount", PGetWeaponCount ); F( PlayerMethods, env, "SetEyeAngles", PSetEyeAngles );
			foreach ( var n in new[] { "SetAnimation", "DoAttackEvent", "DoSecondaryAttack", "DoReloadEvent" } ) F( PlayerMethods, env, n, PGesture );
			string[] noops = { "MuzzleFlash", "DoCustomAnimEvent", "LagCompensation", "DoAnimationEvent", "PrintMessage", "ChatPrint", "SetAmmoWeaponSlot",
				"DrawWorldModel", "AnimRestartGesture", "AnimResetGestureSlot", "RestartGesture",
				"ShouldDropWeapon", "SetCanZoom", "SetDSP", "ScreenFade", "SendLua", "ResetHull", "SetHull", "SetHullDuck", "SetStepSize", "SetCrouchedWalkSpeed",
				"SetRunSpeed", "SetWalkSpeed", "SetJumpPower", "SetSlowWalkSpeed", "SetLadderClimbSpeed", "SetMaxSpeed", "AddFrags", "AddDeaths", "SetNoTarget", "DropWeapon",
				"UnLock", "Lock", "Freeze", "SetUnDuckSpeed", "SetDuckSpeed", "ExitVehicle", "EnterVehicle", "SetObserverMode", "SetActiveWeapon" };
			foreach ( var n in noops ) F( PlayerMethods, env, n, PNoop );
			foreach ( var n in new[] { "SetFOV", "GetFOV", "DrawViewModel" } ) F( PlayerMethods, env, n, PView );
			foreach ( var n in new[] { "GetViewPunchAngles", "SetViewPunchAngles", "GetViewPunchVelocity", "SetViewPunchVelocity", "ViewPunchReset" } ) F( PlayerMethods, env, n, PMore );
			string[] falses = { "InVehicle", "IsBot", "IsTyping", "IsOnFire", "ShouldDrawLocalPlayer", "IsFrozen", "IsConnected", "IsFullyAuthenticated", "IsDrivingEntity",
				"IsSpeaking", "IsMuted", "IsListenServerHost", "IsPlayingTaunt", "IsUsingMarker", "IsWorld", "IsRagdoll", "IsEffect", "IsScripted", "IsNextBot", "IsWidget" };
			foreach ( var n in falses ) F( PlayerMethods, env, n, PFalse );
			string[] trues = { "IsAdmin", "IsSuperAdmin", "IsPlayer" };
			foreach ( var n in trues ) F( PlayerMethods, env, n, PTrue );
			string[] zeros = { "Ping", "Frags", "Deaths", "GetObserverMode", "GetBodygroup", "FlashlightIsOn", "GetDuckSpeed",
				"GetUnDuckSpeed", "GetStepSize", "GetMaxSpeed", "GetCanZoom", "GetNumBodyGroups", "GetSequence", "GetCycle", "GetPlaybackRate", "GetFlexNum" };
			foreach ( var n in zeros ) F( PlayerMethods, env, n, PZero );
			F( PlayerMethods, env, "SequenceDuration", PDuration );
			F( PlayerMethods, env, "SelectWeightedSequence", PZero ); F( PlayerMethods, env, "LookupSequence", PZero );
			F( PlayerMethods, env, "Kill", PKill ); F( PlayerMethods, env, "KillSilent", PKill );
			F( PlayerMethods, env, "UniqueID", PUniqueID ); F( PlayerMethods, env, "SteamID64", PUniqueID ); F( PlayerMethods, env, "AccountID", PUniqueID );
			F( PlayerMethods, env, "EmitSound", PEmit ); F( PlayerMethods, env, "GetWalkSpeed", PZero ); F( PlayerMethods, env, "GetRunSpeed", PZero );
			F( PlayerMethods, env, "GetJumpPower", PZero );
			F( PlayerMethods, env, "ConCommand", 193 );
		}
	}

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		if ( id >= 700 ) return GmcSound.Dispatch( f, id, a );
		if ( id < 650 ) return WeaponFn( f, id, a );
		return PlayerFn( f, id, a );
	}

	// ---- helpers ---------------------------------------------------------------------------

	static GmcSwepInst InstOf( object[] a )
	{
		if ( LuaOps.At( a, 0 ) is LuaEntity e && e.Swep is not null ) return e.Swep;
		throw new LuaError( "bad argument #1 (Weapon expected)" );
	}

	static double Now() => GmcApi.State.Now;

	/// <summary>Our own sequence id for a clip name (the same ids vm:LookupSequence hands out).</summary>
	static double SeqId( string name )
	{
		if ( name is null || name == "" ) return 0.0;
		int si = -1;
		for ( int i = 0; i < State.SeqNames.Count; i++ ) if ( string.Equals( State.SeqNames[i], name, StringComparison.OrdinalIgnoreCase ) ) { si = i; break; }
		if ( si < 0 ) { State.SeqNames.Add( name ); si = State.SeqNames.Count - 1; }
		return si + 1;
	}

	/// <summary>ent:GetSequenceActivity( seq ): the ACT_* number of one of the view model's sequences, -1 when unknown.</summary>
	static double SeqActivity( GmcSwepInst s, int seq )
	{
		if ( seq < 1 || seq > State.SeqNames.Count ) return -1.0;
		var name = State.SeqNames[seq - 1].ToLowerInvariant();
		if ( name == s.SeqName && s.SeqActivity != 0 ) return s.SeqActivity;
		var acts = GmcSound.VmActs( GmcSwep.VmKey( s ) );
		if ( acts is null || !acts.ActOf.TryGetValue( name, out var an ) ) return -1.0;
		return s.Env.G.RawGetStr( an ) is double d ? d : -1.0;
	}

	/// <summary>The active Lua weapon of the player a view-model proxy (ply:GetViewModel()) belongs to.</summary>
	/// <summary>A view-model sequence's length from the packaged table, or null when that doesn't have it.</summary>
	static double? ClipLength( GmcSwepInst s, string seq )
	{
		var t = s.Ent is null ? null : GmcSound.VmActs( GmcSwep.VmKey( s ) );
		if ( t is null || !t.Durations.TryGetValue( seq.ToLowerInvariant(), out var d ) ) return null;
		return d;
	}

	static GmcSwepInst VmInst( object[] a )
	{
		var vm = LuaOps.At( a, 0 ) as LuaEntity;
		// Only view model 0 exists here: GetViewModel( 1 ) isn't valid and plays nothing.
		if ( vm is null || vm.VmOwner is null || vm.VmIndex != 0 || !vm.VmOwner.Alive ) return null;
		return vm.VmOwner.Go.Components.Get<PlayerInventory>()?.ActiveWeapon is LuaSwep vs && vs.IsValid() ? GmcSwep.Inst( vs ) : null;
	}

	/// <summary>The object a view-model entity stands for right now: its owner's active Lua weapon's, while that has an animated view model.</summary>
	public static GameObject VmObject( LuaEntity vm )
	{
		if ( vm.VmIndex != 0 || !vm.VmOwner.Alive ) return null;
		if ( vm.VmOwner.Go.Components.Get<PlayerInventory>()?.ActiveWeapon is not LuaSwep w || !w.IsValid() ) return null;
		if ( !State.Insts.TryGetValue( w.GameObject.Id, out var s ) || s.Vm is null || !s.Vm.IsValid() ) return null;
		return s.FirstPerson;
	}

	static string Str( object[] a, int i ) => LuaOps.ToStringRaw( LuaOps.At( a, i ) );

	static LuaTable Sub( GmcSwepInst s, string key )
	{
		return s.Ent.Fields.RawGetStr( key ) as LuaTable ?? new LuaTable();
	}

	static double Field( LuaTable t, string k, double def )
	{
		var v = t.RawGetStr( k );
		return LuaOps.ToNumberObj( v ) is double d ? d : def;
	}

	public static int AmmoId( string name )
	{
		if ( name is null || name == "" || name == "none" ) return -1;
		var key = name.ToLowerInvariant();
		if ( State.AmmoIds.TryGetValue( key, out var id ) ) return id;
		id = State.AmmoNames.Count + 1;
		State.AmmoIds[key] = id;
		State.AmmoNames.Add( name );
		return id;
	}

	static int AmmoIdOf( object v )
	{
		if ( v is double d ) return (int)d;
		return AmmoId( LuaOps.ToStringRaw( v ) );
	}

	static Dictionary<int, double> AmmoOf( GameObject player )
	{
		if ( !State.Ammo.TryGetValue( player, out var d ) ) { d = new Dictionary<int, double>(); State.Ammo[player] = d; }
		return d;
	}

	public static double Reserve( GameObject player, int ammoId )
	{
		if ( player is null || ammoId < 0 ) return 0;
		return AmmoOf( player ).TryGetValue( ammoId, out var v ) ? v : 0;
	}

	public static void SetReserve( GameObject player, int ammoId, double n )
	{
		if ( player is null || ammoId < 0 ) return;
		AmmoOf( player )[ammoId] = Math.Max( 0, n );
	}

	/// <summary>The Player GameObject holding this weapon, or null.</summary>
	public static GameObject OwnerGo( GmcSwepInst s )
	{
		var p = s.Swep is not null && s.Swep.IsValid() ? s.Swep.Owner : null;
		return p is not null && p.IsValid() ? p.GameObject : null;
	}

	static LuaEntity Owner( GmcSwepInst s )
	{
		var go = OwnerGo( s );
		return go is null ? GmcWorld.State.Null : GmcWorld.Wrap( go );
	}

	/// <summary>Gives a weapon its starting magazine and reserve, once, when it first has an owner.</summary>
	public static void GiveStartAmmo( GmcSwepInst s )
	{
		if ( s.GaveStartAmmo ) return;
		var go = OwnerGo( s );
		if ( go is null ) return;
		s.GaveStartAmmo = true;
		var p = Sub( s, "Primary" );
		var q = Sub( s, "Secondary" );
		double clip = Field( p, "ClipSize", -1 ), def = Field( p, "DefaultClip", 0 );
		if ( clip > 0 )
		{
			s.Clip1 = Math.Min( clip, def );
			if ( def > clip ) SetReserve( go, AmmoId( LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) ) ), Reserve( go, AmmoId( LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) ) ) ) + def - clip );
		}
		else
		{
			s.Clip1 = -1;
			if ( def > 0 ) SetReserve( go, AmmoId( LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) ) ), Reserve( go, AmmoId( LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) ) ) ) + def );
		}
		double clip2 = Field( q, "ClipSize", -1 ), def2 = Field( q, "DefaultClip", 0 );
		if ( clip2 > 0 ) s.Clip2 = Math.Min( clip2, def2 );
		else
		{
			s.Clip2 = -1;
			if ( def2 > 0 ) SetReserve( go, AmmoId( LuaOps.ToStringRaw( q.RawGetStr( "Ammo" ) ) ), Reserve( go, AmmoId( LuaOps.ToStringRaw( q.RawGetStr( "Ammo" ) ) ) ) + def2 );
		}
	}

	/// <summary>Mirrors the Lua clip and reserve into the engine weapon, so the Sandbox ammo HUD shows them.</summary>
	public static void SyncEngineAmmo( LuaSwep w, GmcSwepInst s )
	{
		var p = Sub( s, "Primary" );
		double size = Field( p, "ClipSize", -1 );
		string ammo = LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) );
		bool usesAmmo = size > 0 || ( ammo != "" && ammo != "none" && ammo != "nil" );
		bool clips = size > 0;
		w.LuaUsesAmmo = usesAmmo;
		w.LuaClipSize = clips ? (int)size : 0;
		ApplyEngineAmmo( w );
		int c = clips ? (int)Math.Max( 0, s.Clip1 ) : -1;
		if ( w.Clip1 != c ) w.Clip1 = c;
		var go = OwnerGo( s );
		w.LuaReserve = usesAmmo && go is not null ? (int)Reserve( go, AmmoId( ammo ) ) : 0;
	}

	/// <summary>The engine settings behind the ammo HUD, from the synced values (every machine).</summary>
	public static void ApplyEngineAmmo( LuaSwep w )
	{
		if ( w.UsesAmmo != w.LuaUsesAmmo ) w.UsesAmmo = w.LuaUsesAmmo;
		bool clips = w.LuaClipSize > 0;
		if ( w.UsesClips != clips ) w.UsesClips = clips;
		if ( clips && w.ClipMaxSize != w.LuaClipSize ) w.ClipMaxSize = w.LuaClipSize;
		if ( w.AutoReload ) w.AutoReload = false;
		// The mount stretches reload clips to these; at 0 they run at their own speed, which is what Lua times itself by.
		if ( w.ReloadTime != 0f ) w.ReloadTime = 0f;
		if ( w.ReloadStartTime != 0f ) w.ReloadStartTime = 0f;
	}

	/// <summary>Finishes a reload that has run its course. Called every frame by LuaSwep.</summary>
	public static void TickReload( GmcSwepInst s )
	{
		if ( !s.Reloading || Now() < s.ReloadEnd ) return;
		s.Reloading = false;
		if ( s.MountReload ) { s.MountReload = false; GmcSwep.PlayView( s, null, "ACT_VM_RELOAD_FINISH" ); }     // or it holds the last frame
		var go = OwnerGo( s );
		var p = Sub( s, "Primary" );
		double size = Field( p, "ClipSize", -1 );
		if ( go is null || size <= 0 ) return;
		int id = AmmoId( LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) ) );
		double take = Math.Min( size - s.Clip1, Reserve( go, id ) );
		if ( take <= 0 ) return;
		s.Clip1 += take;
		SetReserve( go, id, Reserve( go, id ) - take );
	}

	/// <summary>Runs a SWEP function by name with self first. Errors are logged once per weapon per message.</summary>
	public static object CallSwep( GmcSwepInst s, string fn, object a1 )
	{
		var f = s.Ent.Fields.RawGetStr( fn );
		if ( f is null ) return null;
		try
		{
			return LuaOps.Call2( f, s.Ent, a1 );
		}
		catch ( LuaError e )
		{
			if ( s.Errors++ < 10 )
			{
				var msg = s.ClassName + ":" + fn + ": " + e.Traceback();
				GmcState.Box.Errors.Add( msg );
				Log.Warning( "[gmodcompat] " + msg );
			}
			return null;
		}
	}

	/// <summary>Would DefaultReload start a reload now?</summary>
	static bool CanReload( GmcSwepInst s )
	{
		var go = OwnerGo( s );
		var p = Sub( s, "Primary" );
		double size = Field( p, "ClipSize", -1 );
		if ( go is null || size <= 0 || s.Reloading || s.Clip1 >= size ) return false;
		return Reserve( go, AmmoId( LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) ) ) ) > 0;
	}

	public static void Blast( Vector3 at, double radius, double damage, LuaEntity attacker, LuaEntity inflictor )
	{
		if ( Game.ActiveScene is null ) return;
		var seen = new HashSet<LuaEntity>();
		foreach ( var go in Game.ActiveScene.FindInPhysics( new Sphere( at, (float)radius ) ).ToList() )
		{
			var target = GmcWorld.EntOf( go );
			if ( !target.Alive || !seen.Add( target ) ) continue;
			double dist = ( target.Go.WorldPosition - at ).Length;
			GmcWorld.ApplyDamage( target, damage * Math.Max( 0.1, 1.0 - Math.Min( 1.0, dist / radius ) ), attacker, inflictor, 64 );
		}
	}

	// ---- weapon methods --------------------------------------------------------------------

	static object[] WeaponFn( GmcNative f, int id, object[] a )
	{
		if ( id == WStub )
		{
			var api = GmcApi.State.For( f.Env );
			if ( api.Warned.Add( "Weapon:" + f.FnName ) ) api.Unsupported.Add( "Weapon:" + f.FnName );
			return LuaOps.Empty;
		}
		if ( State.Client && ( id == WBlast || id == WSoundPlay ) ) return LuaOps.Empty;
		if ( id == WBlast )
		{
			// util.BlastDamage( inflictor, attacker, pos, radius, damage )
			Blast( V3( GmcMath.Vec( a, 2 ) ), GmcMath.Num( a, 3, 100 ), GmcMath.Num( a, 4, 10 ), LuaOps.At( a, 1 ) as LuaEntity, LuaOps.At( a, 0 ) as LuaEntity );
			return LuaOps.Empty;
		}
		if ( id == WSoundPlay )
		{
			var spos = GmcMath.Vec( a, 1 );
			var holder = GmcWorld.State.Null;
			Sound.Play( "mount://gmod/sound/" + Str( a, 0 ) + ".vsnd", V3( spos ) );
			return LuaOps.Empty;
		}
		if ( id == WSeq )
		{
			if ( LuaOps.At( a, 0 ) is not LuaEntity se || se.Swep is null ) return R( 1.0 );
			// SequenceDuration( seq ): that sequence's own length when the view model has it.
			if ( LuaOps.At( a, 1 ) is double sq && sq >= 1 && sq <= State.SeqNames.Count )
			{
				var va = GmcSound.VmActs( GmcSwep.VmKey( se.Swep ) );
				if ( va is not null && va.Durations.TryGetValue( State.SeqNames[(int)sq - 1].ToLowerInvariant(), out var sd ) ) return R( sd );
			}
			return R( se.Swep.SeqDuration );
		}
		if ( id == WSetSkin )
		{
			if ( LuaOps.At( a, 0 ) is LuaEntity ke && ke.Swep is not null )
			{
				ke.Swep.Skin = (int)GmcMath.Num( a, 1 );      // GmcLooks puts it on the models, for everyone
			}
			return LuaOps.Empty;
		}
		if ( id == WGetSkin ) return R( LuaOps.At( a, 0 ) is LuaEntity ke2 && ke2.Swep is not null ? (double)ke2.Swep.Skin : 0.0 );
		if ( id == WGetSequence ) return R( LuaOps.At( a, 0 ) is LuaEntity ge && ge.Swep is not null ? SeqId( ge.Swep.SeqName ) : 0.0 );
		if ( id == WGetSeqAct ) return R( LuaOps.At( a, 0 ) is LuaEntity ae && ae.Swep is not null ? SeqActivity( ae.Swep, (int)GmcMath.Num( a, 1 ) ) : -1.0 );
		if ( id == WSeq0 ) return R( 0.0 );
		var s = InstOf( a );
		// A weapon's client side: the server's run of the same code makes these changes.
		if ( ( (LuaEntity)a[0] ).Shared is not null )
		{
			if ( id == WSetClip1 || id == WSetClip2 || id == WSetNextPrimaryFire || id == WSetNextSecondaryFire || id == WSetNextFire || id == WSetHoldType || id == WEmitSound || id == WSendWeaponAnim )
				return LuaOps.Empty;
			if ( id == WDefaultReload ) return R( LuaOps.Bool( CanReload( s ) ) );
		}
		switch ( id )
		{
			case WGetOwner: return R( Owner( s ) );
			case WClip1: return R( s.Clip1 );
			case WClip2: return R( s.Clip2 );
			case WSetClip1: s.Clip1 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case WSetClip2: s.Clip2 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case WGetPrimaryAmmoType: return R( (double)AmmoId( LuaOps.ToStringRaw( Sub( s, "Primary" ).RawGetStr( "Ammo" ) ) ) );
			case WGetSecondaryAmmoType: return R( (double)AmmoId( LuaOps.ToStringRaw( Sub( s, "Secondary" ).RawGetStr( "Ammo" ) ) ) );
			case WSetNextPrimaryFire: s.Next1 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case WSetNextSecondaryFire: s.Next2 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case WSetNextFire: s.Next1 = GmcMath.Num( a, 1 ); s.Next2 = s.Next1; return LuaOps.Empty;
			case WGetNextPrimaryFire: return R( s.Next1 );
			case WGetNextSecondaryFire: return R( s.Next2 );
			case WMaxClip1: return R( Field( Sub( s, "Primary" ), "ClipSize", -1 ) );
			case WMaxClip2: return R( Field( Sub( s, "Secondary" ), "ClipSize", -1 ) );
			case WGetPrintName: return R( s.Ent.Fields.RawGetStr( "PrintName" ) ?? s.ClassName );
			case WIsScripted: return R( LuaOps.True );
			case WIsReloading: return R( LuaOps.Bool( s.Reloading ) );
			case WGetActivity: return R( (double)s.Activity );
			case WSetHoldType: s.HoldType = Str( a, 1 ); return LuaOps.Empty;
			case WGetHoldType: return R( s.HoldType );
			case WGetWeaponWorldModel: return R( s.Ent.Fields.RawGetStr( "WorldModel" ) ?? "" );
			case WGetWeaponViewModel: return R( s.Ent.Fields.RawGetStr( "ViewModel" ) ?? "" );
			case WGetSlot: return R( Field( s.Ent.Fields, "Slot", 0 ) );
			case WSendWeaponAnim:
				s.Activity = (int)GmcMath.Num( a, 1 );
				GmcSwep.PlayActivity( s, s.Activity );
				return R( LuaOps.True );
			case WDefaultReload:
			{
				if ( !CanReload( s ) ) return R( LuaOps.False );
				s.Reloading = true;
				// GMod's DefaultReload plays the activity itself and lasts as long as that sequence.
				double dur = GmcSwep.PlayActivity( s, (int)GmcMath.Num( a, 1 ) );
				if ( dur <= 0 ) dur = Field( s.Ent.Fields, "ReloadTime", 1.6 );
				s.ReloadEnd = Now() + dur;
				if ( s.Next1 < s.ReloadEnd ) s.Next1 = s.ReloadEnd;
				if ( s.Next2 < s.ReloadEnd ) s.Next2 = s.ReloadEnd;
				return R( LuaOps.True );
			}
			case WEmitSound:
			{
				if ( s.Swep is not null && s.Swep.IsValid() ) GmcSound.Play( s.Swep.WorldPosition, s.Swep.GameObject, Str( a, 1 ), GmcMath.Num( a, 3, 100 ), GmcMath.Num( a, 4, 1 ) );
				return LuaOps.Empty;
			}
		}
		throw new LuaError( "unknown weapon function " + id );
	}

	// ---- player methods --------------------------------------------------------------------

	static Player PlayerOf( object[] a )
	{
		var e = LuaOps.At( a, 0 ) as LuaEntity;
		if ( e is null || !e.Alive ) throw new LuaError( "Tried to use a NULL entity!" );
		return e.Go.Components.Get<Player>();
	}

	/// <summary>The Lua weapon in a player's hands: it carries messages to that player's machine.</summary>
	/// <summary>The engine's ActiveWeapon stays set to a weapon that removed itself (a thrown grenade): that is no weapon.</summary>
	static LuaSwep HeldBy( Player p ) => HeldIn( p.GetComponent<PlayerInventory>() );
	static LuaSwep HeldIn( PlayerInventory inv ) => inv?.ActiveWeapon is LuaSwep w && w.IsValid() ? w : null;

	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 V3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );

	static string InputName( int key )
	{
		if ( key == 1 ) return "attack1";
		if ( key == 2048 ) return "attack2";
		if ( key == 8192 ) return "Reload";
		if ( key == 2 ) return "Jump";
		if ( key == 8 ) return "Forward";
		if ( key == 16 ) return "Backward";
		if ( key == 512 ) return "Left";
		if ( key == 1024 ) return "Right";
		if ( key == 32 ) return "Use";
		if ( key == 4 ) return "Duck";
		if ( key == 262144 ) return "Walk";
		if ( key == 131072 ) return "Run";
		return null;
	}

	/// <summary>Player functions that change something other than what Lua reads: only the server's run of a weapon does those.</summary>
	static bool Changes( int id ) => id == PGesture || id == PEmit || id == PVmPlay || id == PSetEyeAngles || id == PViewPunch || id == PRemoveAmmo || id == PGiveAmmo || id == PSetAmmo
		|| id == PGive || id == PStripWeapons || id == PStripWeapon || id == PKill || id == PFireBullets || id == PSelectWeapon;

	static object[] PlayerFn( GmcNative f, int id, object[] a )
	{
		if ( id == PNoop ) return LuaOps.Empty;
		if ( State.Client && Changes( id ) ) return LuaOps.Empty;
		if ( id == PMore ) return MoreFn( f, a );
		if ( id == PView )
		{
			// ply:SetFOV( fov, time ), GetFOV(), DrawViewModel( show ): for as long as the weapon in hand is held.
			var vs = LuaOps.At( a, 0 ) is LuaEntity pe && pe.Alive && pe.Go.Components.Get<Player>() is { } vp && HeldBy( vp ) is { } vw ? GmcSwep.Inst( vw ) : null;
			if ( f.FnName == "GetFOV" ) return R( vs is null ? 75.0 : GmcSight.FovNow( vs ) );
			if ( vs is null || State.Client ) return LuaOps.Empty;
			if ( f.FnName == "SetFOV" ) GmcSight.SetFov( vs, GmcMath.Num( a, 1, 0 ), GmcMath.Num( a, 2, 0 ) );
			else if ( GmcMath.Num( a, 2, 0 ) == 0 ) vs.HideView = !LuaOps.Truthy( LuaOps.At( a, 1 ) );
			return LuaOps.Empty;
		}
		if ( id == PGesture )
		{
			// ply:SetAnimation( PLAYER_ATTACK1 = 5 / PLAYER_RELOAD = 7 ), DoAttackEvent(), DoReloadEvent(): what others see the body do.
			int anim = f.FnName == "SetAnimation" ? (int)GmcMath.Num( a, 1 ) : f.FnName == "DoReloadEvent" ? 7 : 5;
			var held = LuaOps.At( a, 0 ) is LuaEntity he && he.Alive ? HeldIn( he.Go.Components.Get<PlayerInventory>() ) : null;
			var hs = held is null ? null : GmcSwep.Inst( held );
			if ( hs is not null && ( anim == 5 || anim == 7 ) ) GmcSwep.Body( hs, anim == 7 ? "b_reload" : "b_attack" );
			return LuaOps.Empty;
		}
		if ( id == PFalse ) return R( LuaOps.False );
		if ( id == PTrue ) return R( LuaOps.True );
		if ( id == PZero ) return R( f.FnName == "GetWalkSpeed" ? 200.0 : f.FnName == "GetRunSpeed" ? 400.0 : f.FnName == "GetJumpPower" ? 200.0 : 0.0 );
		if ( id == PDuration )
		{
			// SequenceDuration( id ): that sequence's length; without one, the last sequence asked for.
			var di = VmInst( a );
			if ( di is null ) return R( 1.0 );
			int ds = (int)GmcMath.Num( a, 1, 0 );
			if ( ds >= 1 && ds <= State.SeqNames.Count ) return R( ClipLength( di, State.SeqNames[ds - 1] ) ?? di.SeqDuration );
			return R( di.SeqDuration );
		}
		if ( id == PVmValid ) { var vi = VmInst( a ); return R( LuaOps.Bool( vi is not null && ( GmcSwep.RemoteHeld( vi ) || vi.Vm is not null && vi.Vm.IsValid() ) ) ); }
		if ( id == PVmSetSkin ) { var ki = VmInst( a ); if ( ki is not null ) { ki.VmSkin = (int)GmcMath.Num( a, 1 ); } return LuaOps.Empty; }
		if ( id == PVmGetSkin ) { var ki2 = VmInst( a ); return R( ki2 is null ? 0.0 : (double)ki2.VmSkin ); }
		if ( id == PVmGetModel ) { var mi = VmInst( a ); return R( mi is null ? "" : LuaOps.ToStringRaw( mi.Ent.Fields.RawGetStr( "ViewModel" ) ) ); }
		if ( id == PVmGetMaterial ) return R( "" );
		if ( id == PVmGetSeq ) { var gi = VmInst( a ); return R( gi is null ? 0.0 : SeqId( gi.SeqName ) ); }
		if ( id == PVmSeqAct ) { var ai = VmInst( a ); return R( ai is null ? -1.0 : SeqActivity( ai, (int)GmcMath.Num( a, 1 ) ) ); }
		if ( id == PUniqueID ) return R( LuaOps.At( a, 0 ) is LuaEntity ue ? (double)ue.Index : 0.0 );
		if ( id == PEmit ) { if ( LuaOps.At( a, 0 ) is LuaEntity ee && ee.Alive ) GmcSound.Play( ee.Go.WorldPosition, ee.Go, Str( a, 1 ), GmcMath.Num( a, 3, 100 ), GmcMath.Num( a, 4, 1 ) ); return LuaOps.Empty; }
		if ( id == PVmLookup )
		{
			// Sequence ids are our own: the mounted model plays clips by name. -1 when the model has no such sequence.
			var sn = Str( a, 1 );
			var li = VmInst( a );
			var known = li?.Ent is null ? null : GmcSound.VmActs( GmcSwep.VmKey( li ) );
			if ( known is not null && known.Complete && !known.Durations.ContainsKey( sn.ToLowerInvariant() ) ) return R( -1.0 );
			return new object[] { SeqId( sn ), li is null ? 1.0 : ClipLength( li, sn ) ?? 1.0 };
		}
		if ( id == PVmPose || id == PVmAttachment )
		{
			// Where the view model is; while none is showing, the player's eyes.
			var ve = LuaOps.At( a, 0 ) as LuaEntity;
			if ( ve is null ) throw new LuaError( "bad argument #1 (Entity expected)" );
			if ( id == PVmAttachment && ve.Alive ) return R( GmcPhys.AttachmentAt( ve, (int)GmcMath.Num( a, 1, 0 ) ) );
			if ( !ve.Alive && ( ve.VmOwner is null || !ve.VmOwner.Alive ) ) throw new LuaError( "Tried to use a NULL entity!" );
			var pose = ve.Alive ? ve.Go.WorldTransform : ve.VmOwner.Go.Components.Get<Player>()?.EyeTransform ?? ve.VmOwner.Go.WorldTransform;
			var pa = pose.Rotation.Angles();
			if ( id == PVmAttachment )
			{
				var at = new LuaTable();
				at.RawSet( "Pos", V( pose.Position ) ); at.RawSet( "Ang", new LuaAng( pa.pitch, pa.yaw, pa.roll ) ); at.RawSet( "Bone", 0.0 );
				return R( at );
			}
			if ( f.FnName == "GetPos" || f.FnName == "EyePos" ) return R( V( pose.Position ) );
			if ( f.FnName == "GetForward" ) return R( V( pose.Rotation.Forward ) );
			if ( f.FnName == "GetRight" ) return R( V( pose.Rotation.Right ) );
			if ( f.FnName == "GetUp" ) return R( V( pose.Rotation.Up ) );
			return R( new LuaAng( pa.pitch, pa.yaw, pa.roll ) );
		}
		if ( id == PVmCycle )
		{
			var ci = VmInst( a );
			return R( ci is null || ci.SeqDuration <= 0 ? 0.0 : Math.Min( 1.0, Math.Max( 0.0, ( Now() - ci.SeqStart ) / ci.SeqDuration ) ) );
		}
		if ( id == PVmPlay )
		{
			int seq = (int)GmcMath.Num( a, 1 );
			if ( seq < 1 || seq > State.SeqNames.Count ) return LuaOps.Empty;
			var vinst = VmInst( a );
			if ( vinst?.Ent is null ) return LuaOps.Empty;
			var clip = State.SeqNames[seq - 1];
			vinst.SeqName = clip.ToLowerInvariant();
			var sacts = GmcSound.VmActs( GmcSwep.VmKey( vinst ) );
			vinst.SeqDuration = sacts is not null && sacts.Durations.TryGetValue( vinst.SeqName, out var sd ) ? sd : 1;
			vinst.SeqStart = Now();
			vinst.ByName = true;
			GmcSwep.PlayView( vinst, clip, null );
			return LuaOps.Empty;
		}
		var self = LuaOps.At( a, 0 ) as LuaEntity;
		var p = self is not null && self.Alive ? self.Go.Components.Get<Player>() : null;
		switch ( id )
		{
			case PStub:
			{
				var api = GmcApi.State.For( f.Env );
				if ( api.Warned.Add( "Player:" + f.FnName ) ) api.Unsupported.Add( "Player:" + f.FnName );
				return LuaOps.Empty;
			}
			case PGetShootPos: return R( p is null ? V( self.Go.WorldPosition ) : V( p.EyeTransform.Position ) );
			case PGetAimVector: return R( p is null ? V( self.Go.WorldRotation.Forward ) : V( p.EyeTransform.Forward ) );
			case PEyeAngles:
			{
				var r = p is null ? self.Go.WorldRotation : p.EyeTransform.Rotation;
				var an = r.Angles();
				return R( new LuaAng( an.pitch, an.yaw, an.roll ) );
			}
			case PSetEyeAngles:
			{
				// Recoil, mostly. A guest is sent the turn, not the angles: they have moved on since the host last heard.
				if ( p is null || p.Controller is null || !p.Controller.IsValid() ) return LuaOps.Empty;
				var to = GmcMath.Ang( a, 1 );
				if ( !p.IsProxy ) { p.Controller.EyeAngles = new Angles( (float)to.P, (float)to.Y, 0f ); return LuaOps.Empty; }
				var was = p.EyeTransform.Rotation.Angles();
				if ( HeldBy( p ) is { } ew ) ew.NetTurn( new Angles( (float)to.P - was.pitch, MathX.DeltaDegrees( was.yaw, (float)to.Y ), 0f ) );
				return LuaOps.Empty;
			}
			case PViewPunch:
			{
				if ( p is null ) return LuaOps.Empty;
				var by = GmcMath.Ang( a, 1 );
				var pu = PunchOf( p.GameObject );
				pu.VelP += by.P * 20; pu.VelY += by.Y * 20; pu.VelR += by.R * 20;
				var kick = new Angles( (float)by.P, (float)by.Y, (float)by.R );
				if ( !p.IsProxy ) GmcSwep.Punch( kick );
				else if ( HeldBy( p ) is { } pw ) pw.NetPunch( kick );
				return LuaOps.Empty;
			}
			case PGetAmmoCount: return R( Reserve( self?.Go, AmmoIdOf( LuaOps.At( a, 1 ) ) ) );
			case PRemoveAmmo:
			{
				int aid = AmmoIdOf( LuaOps.At( a, 2 ) );
				SetReserve( self.Go, aid, Reserve( self.Go, aid ) - GmcMath.Num( a, 1 ) );
				return LuaOps.Empty;
			}
			case PGiveAmmo:
			{
				int aid = AmmoIdOf( LuaOps.At( a, 2 ) );
				double n = GmcMath.Num( a, 1 );
				SetReserve( self.Go, aid, Reserve( self.Go, aid ) + n );
				return R( n );
			}
			case PSetAmmo: SetReserve( self.Go, AmmoIdOf( LuaOps.At( a, 2 ) ), GmcMath.Num( a, 1 ) ); return LuaOps.Empty;
			case PGetActiveWeapon:
			{
				var inv = p?.GetComponent<PlayerInventory>();
				var w = HeldIn( inv );
				if ( State.Client && w is not null && State.Insts.TryGetValue( w.GameObject.Id, out var ws ) && ws.Client is not null ) return R( ws.Client );
				return R( w is not null && w.IsValid() ? (object)GmcWorld.Wrap( w.GameObject ) : GmcWorld.State.Null );
			}
			case PKeyDown: { var n = InputName( (int)GmcMath.Num( a, 1 ) ); return R( LuaOps.Bool( n is not null && ( GmcInput.Down( p, n ) || ( State.ForceAttack1 && n == "attack1" ) || ( State.ForceAttack2 && n == "attack2" ) ) ) ); }
			case PKeyPressed: { var n = InputName( (int)GmcMath.Num( a, 1 ) ); return R( LuaOps.Bool( n is not null && GmcInput.Pressed( p, n ) ) ); }
			case PKeyReleased: { var n = InputName( (int)GmcMath.Num( a, 1 ) ); return R( LuaOps.Bool( n is not null && GmcInput.Released( p, n ) ) ); }
			case PSprinting: return R( LuaOps.Bool( GmcInput.Down( p, "Run" ) ) );
			case PCrouching: return R( LuaOps.Bool( GmcInput.Down( p, "Duck" ) ) );
			case PGetEyeTrace:
			{
				var args = new LuaTable();
				var o = p is null ? self.Go.WorldPosition : p.EyeTransform.Position;
				var d = p is null ? self.Go.WorldRotation.Forward : p.EyeTransform.Forward;
				args.RawSet( "start", V( o ) );
				args.RawSet( "endpos", V( o + d * 32768 ) );
				args.RawSet( "filter", self );
				return GmcWorld.Trace( f, args );
			}
			case PKill:
				// Sandbox's own "kill" command: unlimited damage from the player itself.
				// A running test holds it off, so weapons that kill their owner can be tested too.
				if ( p is not null && Math.Abs( Time.Now - State.KillHeldAt ) >= 1 ) p.OnDamage( new DamageInfo( float.MaxValue, p.GameObject, null ) );
				return LuaOps.Empty;
			case PGetViewModel: return R( self is null || !self.Alive ? GmcWorld.State.Null : ViewModelOf( f.Env, self, GmcMath.Num( a, 1, 0 ) > 0 ? 1 : 0 ) );
			case PGetWeapons:
			{
				var t = new LuaTable();
				var inv = p?.GetComponent<PlayerInventory>();
				double n = 0;
				if ( inv is not null )
					foreach ( var w in inv.Weapons ) t.RawSet( ++n, GmcWorld.Wrap( w.GameObject ) );
				return R( t );
			}
			case PGetWeaponCount: { var inv = p?.GetComponent<PlayerInventory>(); double n = 0; if ( inv is not null ) foreach ( var w in inv.Weapons ) n++; return R( n ); }
			case PHasWeapon: case PGetWeapon:
			{
				var inv = p?.GetComponent<PlayerInventory>();
				var cls = Str( a, 1 );
				if ( inv is not null )
					foreach ( var w in inv.Weapons )
						if ( w is LuaSwep ls && GmcWeapons.State.Insts.TryGetValue( ls.GameObject.Id, out var si ) && si.ClassName == cls )
							return R( id == PHasWeapon ? (object)LuaOps.True : GmcWorld.Wrap( w.GameObject ) );
				return R( id == PHasWeapon ? (object)LuaOps.False : GmcWorld.State.Null );
			}
			case PGive:
			{
				GmcSwep.Give( p, Str( a, 1 ) );
				return R( GmcWorld.State.Null );
			}
			case PSelectWeapon: return LuaOps.Empty;
			case PStripWeapons:
			{
				var inv = p?.GetComponent<PlayerInventory>();
				if ( inv is not null )
					foreach ( var w in inv.Weapons.ToList() )
						if ( w is LuaSwep ) inv.Remove( w );
				return LuaOps.Empty;
			}
			case PStripWeapon:
			{
				// ply:StripWeapon( class ): only that weapon.
				var cls = LuaOps.ToStringRaw( LuaOps.At( a, 1 ) );
				var inv = p?.GetComponent<PlayerInventory>();
				if ( inv is not null && cls is not null )
					foreach ( var w in inv.Weapons.ToList() )
						if ( w is LuaSwep ls && ls.LuaClass == cls ) { inv.Remove( w ); break; }
				return LuaOps.Empty;
			}
			case PFireBullets:
			{
				FireBullets( f, self, LuaOps.At( a, 1 ) as LuaTable, null );
				return LuaOps.Empty;
			}
		}
		throw new LuaError( "unknown player function " + id );
	}

	/// <summary>
	/// ply:GetViewModel(): one entity per player, standing for whichever weapon's view model is showing (LuaEntity.Alive keeps
	/// its object up to date). What differs from other entities sits in its Fields, which are looked up first.
	/// </summary>
	public static LuaEntity ViewModelOf( LuaEnv env, LuaEntity owner, int index )
	{
		var made = index == 0 ? State.ViewModels : State.ViewModels2;
		if ( made.TryGetValue( owner.Go, out var have ) && have.VmOwner == owner ) return have;
		var vm = new LuaEntity( null );
		vm.VmOwner = owner;
		vm.VmIndex = index;
		vm.ClassName = "viewmodel";
		vm.Index = GmcWorld.State.NextIndex++;
		var t = vm.Fields;
		t.RawSet( "_owner", owner );
		// Its place, model and life are the weapon's: accepted, but nothing to change (some would reach the player).
		foreach ( var n in new[] { "SetPos", "SetAngles", "SetLocalPos", "SetLocalAngles", "SetModel", "SetWeaponModel", "SetOwner", "SetParent", "SetClass", "SetMoveType", "Remove", "Spawn",
			"NextThink", "SetVelocity", "SetLocalVelocity", "SetAbsVelocity", "SetHealth", "SetMaxHealth", "TakeDamage", "TakeDamageInfo", "Fire", "Input", "SetPlaybackRate", "SetCycle",
			"SetColor", "SetMaterial", "SetNoDraw", "PhysicsInit", "PhysicsDestroy" } ) F( t, env, n, PNoop );
		foreach ( var n in new[] { "GetPos", "GetAngles", "GetForward", "GetRight", "GetUp", "EyePos", "EyeAngles" } ) F( t, env, n, PVmPose );
		F( t, env, "GetAttachment", PVmAttachment ); F( t, env, "GetCycle", PVmCycle );
		F( t, env, "GetSequence", PVmGetSeq ); F( t, env, "GetSequenceActivity", PVmSeqAct ); F( t, env, "SequenceDuration", PDuration );
		F( t, env, "SelectWeightedSequence", PZero ); F( t, env, "LookupSequence", PVmLookup );
		F( t, env, "SetSequence", PVmPlay ); F( t, env, "ResetSequence", PVmPlay ); F( t, env, "SendViewModelMatchingSequence", PVmPlay );
		F( t, env, "IsValid", PVmValid ); F( t, env, "SetSkin", PVmSetSkin ); F( t, env, "GetSkin", PVmGetSkin );
		F( t, env, "SetBodygroup", PMore ); F( t, env, "GetBodygroup", PMore );
		F( t, env, "GetModel", PVmGetModel ); F( t, env, "GetMaterial", PVmGetMaterial );
		made[owner.Go] = vm;
		return vm;
	}

	static GmcPunch PunchOf( GameObject player )
	{
		if ( !State.Punches.TryGetValue( player, out var p ) ) { p = new GmcPunch { At = Now() }; State.Punches[player] = p; }
		double t = Now() - p.At;
		p.At = Now();
		if ( p.P == 0 && p.Y == 0 && p.R == 0 && p.VelP == 0 && p.VelY == 0 && p.VelR == 0 ) return p;
		if ( t < 0 || t > 3 ) { p.P = p.Y = p.R = p.VelP = p.VelY = p.VelR = 0; return p; }
		for ( ; t > 0; t -= 0.015 ) Decay( p, Math.Min( t, 0.015 ) );
		if ( Math.Abs( p.P ) + Math.Abs( p.Y ) + Math.Abs( p.R ) + Math.Abs( p.VelP ) + Math.Abs( p.VelY ) + Math.Abs( p.VelR ) < 0.01 ) p.P = p.Y = p.R = p.VelP = p.VelY = p.VelR = 0;
		return p;
	}

	/// <summary>One step of CGameMovement::DecayPunchAngle: damping 9, spring 65.</summary>
	static void Decay( GmcPunch p, double dt )
	{
		p.P += p.VelP * dt; p.Y += p.VelY * dt; p.R += p.VelR * dt;
		double damp = Math.Max( 0, 1 - 9 * dt ), pull = Math.Clamp( 65 * dt, 0, 2 );
		p.VelP = p.VelP * damp - p.P * pull; p.VelY = p.VelY * damp - p.Y * pull; p.VelR = p.VelR * damp - p.R * pull;
		p.P = Math.Clamp( p.P, -89, 89 ); p.Y = Math.Clamp( p.Y, -179, 179 ); p.R = Math.Clamp( p.R, -89, 89 );
	}

	/// <summary>The view punch as numbers, and the view model's body groups.</summary>
	static object[] MoreFn( GmcNative f, object[] a )
	{
		if ( f.FnName == "SetBodygroup" || f.FnName == "GetBodygroup" )
		{
			var s = VmInst( a );
			int group = (int)GmcMath.Num( a, 1, 0 );
			if ( s is null || group < 0 || group > 7 ) return f.FnName == "GetBodygroup" ? R( 0.0 ) : LuaOps.Empty;
			int shift = group * 8;
			if ( f.FnName == "GetBodygroup" ) return R( (double)Math.Max( 0L, ( ( s.VmBody >> shift ) & 255L ) - 1L ) );
			int value = (int)GmcMath.Num( a, 2, 0 );
			if ( value >= 0 && value < 255 ) s.VmBody = ( s.VmBody & ~( 255L << shift ) ) | ( (long)( value + 1 ) << shift );
			return LuaOps.Empty;
		}
		if ( LuaOps.At( a, 0 ) is not LuaEntity e || !e.Alive ) return R( new LuaAng( 0, 0, 0 ) );
		var p = PunchOf( e.Go );
		if ( f.FnName == "GetViewPunchAngles" ) return R( new LuaAng( p.P, p.Y, p.R ) );
		if ( f.FnName == "GetViewPunchVelocity" ) return R( new LuaAng( p.VelP, p.VelY, p.VelR ) );
		if ( State.Client ) return LuaOps.Empty;
		if ( f.FnName == "ViewPunchReset" ) { p.P = p.Y = p.R = p.VelP = p.VelY = p.VelR = 0; return LuaOps.Empty; }
		var to = GmcMath.Ang( a, 1 );
		if ( f.FnName == "SetViewPunchAngles" ) { p.P = to.P; p.Y = to.Y; p.R = to.R; }
		else { p.VelP = to.P; p.VelY = to.Y; p.VelR = to.R; }
		return LuaOps.Empty;
	}

	/// <summary>Source keeps a group as it was when asked for a choice the model doesn't have.</summary>
	public static void ApplyBody( ModelRenderer r, long body )
	{
		if ( r is null || r.Model is null ) return;
		for ( int g = 0; g < 8; g++ )
		{
			int value = (int)( ( body >> ( g * 8 ) ) & 255L ) - 1;
			if ( value < 0 || g >= r.Model.BodyGroupCount ) continue;
			var was = r.BodyGroups;
			r.SetBodyGroup( g, value );
			if ( r.GetBodyGroup( g ) != value ) r.BodyGroups = was;
		}
	}

	/// <summary>Source skins are the mount's material groups "Skin 0", "Skin 1", ...</summary>
	public static void ApplySkin( ModelRenderer r, int skin )
	{
		if ( r is null || r.Model is null ) return;
		var name = "Skin " + skin;
		for ( int i = 0; i < r.Model.MaterialGroupCount; i++ )
			if ( r.Model.GetMaterialGroupName( i ) == name ) { if ( r.MaterialGroup != name ) r.MaterialGroup = name; return; }
	}

	/// <summary>Calls a SWEP method with several arguments; errors are reported like CallSwep's.</summary>
	public static void CallSwepArgs( GmcSwepInst s, string fn, object[] args )
	{
		var f = s.Ent.Fields.RawGetStr( fn );
		if ( f is null ) return;
		try { LuaOps.Call( f, args ); }
		catch ( LuaError e )
		{
			if ( s.Errors++ < 10 )
			{
				var msg = s.ClassName + ":" + fn + ": " + e.Traceback();
				GmcState.Box.Errors.Add( msg );
				Log.Warning( "[gmodcompat] " + msg );
			}
		}
	}

	// ---- FireBullets -----------------------------------------------------------------------

	/// <summary>ent:FireBullets( { Num, Src, Dir, Spread, Damage, Force, Distance, Callback, ... } ).</summary>
	public static void FireBullets( GmcNative f, LuaEntity shooter, LuaTable t, GmcSwepInst swep )
	{
		if ( t is null || shooter is null || !shooter.Alive ) return;
		var scene = Game.ActiveScene;
		if ( scene is null ) return;
		int num = (int)Math.Max( 1, Field( t, "Num", 1 ) );
		var src = t.RawGetStr( "Src" ) as LuaVec ?? V( shooter.Go.WorldPosition );
		var dir = t.RawGetStr( "Dir" ) as LuaVec ?? V( shooter.Go.WorldRotation.Forward );
		var spread = t.RawGetStr( "Spread" ) as LuaVec ?? new LuaVec( 0, 0, 0 );
		double damage = Field( t, "Damage", 1 ), force = Field( t, "Force", 1 ), dist = Field( t, "Distance", 56756 );
		var callback = t.RawGetStr( "Callback" );
		var ignore = t.RawGetStr( "IgnoreEntity" ) as LuaEntity;
		var baseDir = V3( dir ).Normal;
		var rot = Rotation.LookAt( baseDir );
		var inst = swep;
		if ( inst is null && t.RawGetStr( "Inflictor" ) is LuaEntity inf && inf.Swep is not null ) inst = inf.Swep;
		// ply:FireBullets (what most SWEP bases call): the bullets come from the player's active Lua weapon.
		if ( inst is null && shooter.Go is not null && shooter.Go.Components.Get<PlayerInventory>() is { } pinv && pinv.ActiveWeapon is LuaSwep held && held.IsValid() )
			State.Insts.TryGetValue( held.GameObject.Id, out inst );
		var weapon = inst is not null && inst.Swep is not null && inst.Swep.IsValid() ? inst.Swep : null;
		var shots = new List<BaseCombatWeapon.ShotEffect>();
		int tracerEvery = (int)Field( t, "Tracer", 1 );
		if ( weapon is not null && weapon.LookTracer != tracerEvery ) weapon.LookTracer = tracerEvery;

		for ( int i = 0; i < num; i++ )
		{
			float rx = (float)( Game.Random.Float( -1f, 1f ) * spread.X );
			float ry = (float)( Game.Random.Float( -1f, 1f ) * spread.Y );
			var d = ( baseDir + rot.Right * rx + rot.Up * ry ).Normal;
			var tr = scene.Trace.Ray( V3( src ), V3( src ) + d * (float)dist ).IgnoreGameObjectHierarchy( shooter.Go )
				.WithCollisionRules( "bullet" ).WithoutTags( "playercontroller", "trigger", "playerclip" ).UseHitboxes();
			if ( ignore is not null && ignore.Alive ) tr = tr.IgnoreGameObjectHierarchy( ignore.Go );
			var r = tr.Run();
			bool doDamage = true, doEffects = true;
			double dealt = damage;      // this pellet's own: what a callback changes must not reach the next one
			if ( r.Hit && callback is not null )
			{
				var di = GmcApi.PropObject( f.Env );
				di.RawSet( "\u0001Damage", damage );
				di.RawSet( "\u0001Attacker", shooter );
				di.RawSet( "\u0001Inflictor", inst is not null ? (object)inst.Ent : shooter );
				di.RawSet( "\u0001DamageType", 2.0 );   // DMG_BULLET
				di.RawSet( "\u0001DamagePosition", V( r.HitPosition ) );
				di.RawSet( "\u0001DamageForce", V( d * (float)force ) );
				var trt = TraceTable( r, V3( src ) );
				trt.RawSet( "Normal", V( d ) );
				try
				{
					// The callback may return { damage = bool, effects = bool }.
					if ( LuaOps.Call3( callback, shooter, trt, di ) is LuaTable ret )
					{
						if ( ret.RawGetStr( "damage" ) is bool bd ) doDamage = bd;
						if ( ret.RawGetStr( "effects" ) is bool be ) doEffects = be;
					}
					if ( di.RawGetStr( "\u0001Damage" ) is double nd ) dealt = nd;
				}
				catch ( LuaError e ) { GmcState.Box.Errors.Add( "FireBullets callback: " + e.Traceback() ); Log.Warning( "[gmodcompat] FireBullets callback: " + e.Traceback() ); }
			}
			// A scripted entity takes the damage in its own OnTakeDamage.
			if ( r.Hit && doDamage && GmcWorld.EntOf( r.GameObject ) is { } hitEnt && hitEnt.Scripted is not null ) GmcPhys.DamageScripted( hitEnt, dealt, shooter, inst?.Ent, 2 );
			else if ( r.Hit && doDamage && weapon is not null ) weapon.LuaShoot( r, (float)dealt, (float)force * 40f );
			// Fired by an entity (a turret), or a player without a Lua weapon in hand.
			else if ( r.Hit && doDamage ) GmcWorld.ApplyDamage( GmcWorld.EntOf( r.GameObject ), dealt, t.RawGetStr( "Attacker" ) as LuaEntity ?? shooter, shooter, 2 );
			// One flash, sound and pose per volley: only the first pellet carries them.
			if ( doEffects )
				shots.Add( new BaseCombatWeapon.ShotEffect( r.Hit ? r.HitPosition : r.EndPosition, r.Hit, r.Normal, r.Hit ? r.GameObject : null, r.Surface, null, shots.Count > 0 ) );
		}
		// Every machine shows the shot from the muzzle of the model it has (LuaSwep.OnShootEffects).
		if ( weapon is not null && shots.Count > 0 ) weapon.LuaEffects( shots.ToArray() );
		else if ( weapon is not null ) weapon.LuaFlash();
	}

	public static LuaTable TraceTable( SceneTraceResult r, Vector3 start )
	{
		var res = new LuaTable();
		res.RawSet( "StartPos", V( start ) );
		res.RawSet( "Hit", LuaOps.Bool( r.Hit ) );
		res.RawSet( "Fraction", (double)r.Fraction );
		res.RawSet( "HitPos", V( r.HitPosition ) );
		res.RawSet( "HitNormal", V( r.Normal ) );
		res.RawSet( "Normal", V( ( r.EndPosition - start ).Normal ) );
		res.RawSet( "EndPos", V( r.EndPosition ) );
		var hitEnt = r.Hit ? GmcWorld.EntOf( r.GameObject ) : GmcWorld.State.Null;
		bool world = hitEnt == GmcWorld.State.World;
		res.RawSet( "Entity", hitEnt );
		res.RawSet( "HitWorld", LuaOps.Bool( world ) );
		res.RawSet( "HitNonWorld", LuaOps.Bool( r.Hit && !world ) );
		res.RawSet( "StartSolid", LuaOps.Bool( r.StartedSolid ) );
		res.RawSet( "HitSky", LuaOps.False );
		res.RawSet( "HitNoDraw", LuaOps.False );
		var surf = GmcUtil.SurfaceName( r, hitEnt );
		res.RawSet( "MatType", GmcUtil.MatType( surf ) );
		res.RawSet( "HitGroup", 0.0 );
		res.RawSet( "PhysicsBone", 0.0 );
		res.RawSet( "SurfaceProps", GmcUtil.SurfaceId( surf ) );
		res.RawSet( "HitTexture", "**studio**" );
		res.RawSet( "FractionLeftSolid", 0.0 );
		return res;
	}
}



