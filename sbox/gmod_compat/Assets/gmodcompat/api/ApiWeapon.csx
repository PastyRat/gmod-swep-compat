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
	public double SeqRate = 1, SeqCycle0;   // its speed (negative: backwards) and where in it SeqStart was
	public int SeqSerial, VmSerial;     // counts the sequences started; the one PlayViewModelEvents follows
	public bool Graph, GraphDirty;      // the view model plays on our own graph (any sequence, any speed) instead of the mount's; not told yet
	public GmcCs View;                  // what Lua set on the view model (GmcModels.ViewOf)
	public bool HideDrawn;              // PreDrawViewModel said not to draw it
	public bool ByName;                 // the last clip was played by sequence name (not by a mount method)
	public GameObject OwnerGo;          // the owner when last asked, and when that was
	public double OwnerAt = -1;
	public LuaEntity OwnerEnt;          // the entity of the owner GetOwner last answered with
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
	public long VmBody, VmBody2;        // groups 0-7 and 8-15; vm:SetBodygroup, packed as in LuaSwep.LookViewBody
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
	public long ViewBody, ViewBody2;
	public SkinnedModelRenderer Dressed;             // the renderer Lua's materials were put on, and which
	public string DressedAs;
	public SkinnedModelRenderer Hands;         // the player's arms on the view model
	public string GraphClip, GraphShown;             // sequence on our own graph (null: the mount animates), and the one the renderer has
	public float GraphStart, GraphCycle, GraphRate = 1f, GraphLength = 1f;
	public float DepthS = 1f, DepthK = 1f;           // how the engine and Sights stretch the view model's depth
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
	public readonly Dictionary<string, int> SeqIds = new();     // lower-case sequence name -> id
	public readonly List<string> SeqNames = new();              // vm:LookupSequence( name ) ids (1-based)
	public readonly List<string> AnimLog = new();               // tests: activities sent, while LogAnims is on
	public bool LogAnims;
	public readonly Dictionary<Guid, GmcSwepInst> Insts = new();
	// Bullets fired from inside a bullet's callback (see GmcWeapons.FireBullets).
	public int BulletDepth;
	public double BulletAt = -1;
	public readonly List<GmcBullet> LaterBullets = new();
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

/// <summary>A FireBullets call that waits until the bullet whose callback made it is done.</summary>
public sealed class GmcBullet
{
	public GmcNative Fn;
	public LuaEntity Shooter;
	public LuaTable Table;
	public GmcSwepInst Swep;
}

public static class GmcWeapons
{
	public static readonly GmcSwepState State = new GmcSwepState();
	public static readonly LuaTable Methods = new LuaTable { Watched = true };         // for weapon entities
	public static readonly LuaTable PlayerMethods = new LuaTable { Watched = true };   // for player entities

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
			string[] stubs = { "SetLastShootTime", "SetBodygroup", "SetAnimation", "StopSound",
				"SetNWVarProxy", "AddCallback", "DrawShadow", "SetNoDraw", "SetModel", "SetMaterial", "SetColor", "SetRenderMode", "SetSolid", "SetMoveType",
				"SetParent", "SetOwner", "SetLagCompensated", "DrawWorldModel", "DrawViewModel", "SetPos", "SetAngles", "Spawn", "Activate", "SetClip", "ResetSequence",
				"SetSequence", "ResetSequenceInfo", "SetCycle", "SetPlaybackRate", "SetNextPrimaryFireOnClient", "SetPlayerAnimation", "SetNetworkedBool" };
			foreach ( var n in stubs ) F( Methods, env, n, WStub );

			var utilLib = env.G.RawGetStr( "util" ) as LuaTable;
			if ( utilLib is null ) { utilLib = new LuaTable(); env.G.RawSet( "util", utilLib ); }
			F( utilLib, env, "BlastDamage", WBlast ); F( utilLib, env, "BlastDamageInfo", WBlast );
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
			foreach ( var n in new[] { "SetAnimation", "DoAttackEvent", "DoSecondaryAttack", "DoReloadEvent", "DoAnimationEvent", "AnimRestartGesture" } ) F( PlayerMethods, env, n, PGesture );
			string[] noops = { "MuzzleFlash", "DoCustomAnimEvent", "LagCompensation", "PrintMessage", "ChatPrint", "SetAmmoWeaponSlot",
				"DrawWorldModel", "AnimResetGestureSlot", "RestartGesture",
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
				"GetUnDuckSpeed", "GetStepSize", "GetMaxSpeed", "GetSlowWalkSpeed", "GetCrouchedWalkSpeed", "GetCanZoom", "GetNumBodyGroups", "GetSequence", "GetCycle", "GetPlaybackRate", "GetFlexNum" };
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
	public static double SeqId( string name )
	{
		if ( name is null || name == "" ) return 0.0;
		var key = name.ToLowerInvariant();
		if ( State.SeqIds.TryGetValue( key, out var id ) ) return id;
		State.SeqNames.Add( name );
		State.SeqIds[key] = State.SeqNames.Count;
		return State.SeqNames.Count;
	}

	public static string SeqName( int id ) => id >= 1 && id <= State.SeqNames.Count ? State.SeqNames[id - 1] : null;

	/// <summary>vm:SetBodygroup(): sixteen groups are kept (and sent to a guest).</summary>
	public static void SetVmGroup( GmcSwepInst s, int group, int value )
	{
		if ( group < 0 || group > 15 || value < 0 || value > 254 ) return;
		int shift = ( group & 7 ) * 8;
		if ( group < 8 ) s.VmBody = ( s.VmBody & ~( 255L << shift ) ) | ( (long)( value + 1 ) << shift );
		else s.VmBody2 = ( s.VmBody2 & ~( 255L << shift ) ) | ( (long)( value + 1 ) << shift );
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
	/// <summary>A view-model sequence's length from the packaged table or the model itself; null when neither has it.</summary>
	public static double? ClipLength( GmcSwepInst s, string seq )
	{
		var t = s.Ent is null ? null : GmcSound.VmActs( GmcSwep.VmKey( s ) );
		if ( t is not null && t.Durations.TryGetValue( seq.ToLowerInvariant(), out var d ) ) return d;
		return s.Ent is not null && GmcModels.ClipOf( GmcModels.Skel( GmcSwep.VmKey( s ) ), seq ) is { } c ? (double)c.Duration : null;
	}

	public static GmcSwepInst VmInst( object[] a ) => InstOfView( LuaOps.At( a, 0 ) as LuaEntity );

	public static GmcSwepInst InstOfView( LuaEntity vm )
	{
		// Only view model 0 exists here: GetViewModel( 1 ) isn't valid and plays nothing.
		if ( vm is null || vm.VmOwner is null || vm.VmIndex != 0 || !vm.VmOwner.Alive ) return null;
		if ( GmcFast.InventoryOf( vm.VmOwner )?.ActiveWeapon is not LuaSwep vs || !vs.IsValid() ) return null;
		if ( vm.InHand == vs && vm.InHandInst is not null && vm.InHandInst.Swep == vs ) return vm.InHandInst;
		vm.InHandInst = GmcSwep.Inst( vs );
		vm.InHand = vs;
		return vm.InHandInst;
	}

	/// <summary>The object a view-model entity stands for right now: its owner's active Lua weapon's, while that has an animated view model.</summary>
	public static GameObject VmObject( LuaEntity vm )
	{
		if ( vm.VmIndex != 0 || !vm.VmOwner.Alive ) return null;
		if ( GmcFast.InventoryOf( vm.VmOwner )?.ActiveWeapon is not LuaSwep w || !w.IsValid() ) return null;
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
		if ( p is not null && p.IsValid() )
		{
			s.OwnerGo = p.GameObject;
			s.OwnerAt = GmcApi.State.Now;
			return s.OwnerGo;
		}
		// GMod removes a weapon at the end of the tick: one that removes itself in Think still has its owner for the rest of it (a stripped one has left the inventory but isn't destroyed yet).
		return s.OwnerAt == GmcApi.State.Now && s.OwnerGo is not null && s.OwnerGo.IsValid() ? s.OwnerGo : null;
	}

	public static LuaEntity Owner( GmcSwepInst s )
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
		if ( id == 623 /*WStub*/ )
		{
			var api = GmcApi.State.For( f.Env );
			if ( api.Warned.Add( "Weapon:" + f.FnName ) ) api.Unsupported.Add( "Weapon:" + f.FnName );
			return LuaOps.Empty;
		}
		if ( State.Client && ( id == 634 /*WBlast*/ || id == 635 /*WSoundPlay*/ ) ) return LuaOps.Empty;
		if ( id == 634 /*WBlast*/ )
		{
			// util.BlastDamageInfo( dmginfo, pos, radius ): dmginfo is our PropObject
			if ( f.FnName == "BlastDamageInfo" )
			{
				if ( LuaOps.At( a, 0 ) is LuaTable di )
				{
					double power = di.RawGetStr( "\u0001Damage" ) is double dd ? dd : 0;
					Blast( V3( GmcMath.Vec( a, 1 ) ), GmcMath.Num( a, 2, 100 ), power, di.RawGetStr( "\u0001Attacker" ) as LuaEntity, di.RawGetStr( "\u0001Inflictor" ) as LuaEntity );
				}
				return LuaOps.Empty;
			}
			// util.BlastDamage( inflictor, attacker, pos, radius, damage )
			Blast( V3( GmcMath.Vec( a, 2 ) ), GmcMath.Num( a, 3, 100 ), GmcMath.Num( a, 4, 10 ), LuaOps.At( a, 1 ) as LuaEntity, LuaOps.At( a, 0 ) as LuaEntity );
			return LuaOps.Empty;
		}
		if ( id == 635 /*WSoundPlay*/ )
		{
			var spos = GmcMath.Vec( a, 1 );
			var holder = GmcWorld.State.Null;
			Sound.Play( "mount://gmod/sound/" + Str( a, 0 ) + ".vsnd", V3( spos ) );
			return LuaOps.Empty;
		}
		if ( id == 632 /*WSeq*/ )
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
		if ( id == 638 /*WSetSkin*/ )
		{
			if ( LuaOps.At( a, 0 ) is LuaEntity ke && ke.Swep is not null )
			{
				ke.Swep.Skin = (int)GmcMath.Num( a, 1 );      // GmcLooks puts it on the models, for everyone
			}
			return LuaOps.Empty;
		}
		if ( id == 639 /*WGetSkin*/ ) return R( LuaOps.At( a, 0 ) is LuaEntity ke2 && ke2.Swep is not null ? (double)ke2.Swep.Skin : 0.0 );
		if ( id == 636 /*WGetSequence*/ ) return R( LuaOps.At( a, 0 ) is LuaEntity ge && ge.Swep is not null ? SeqId( ge.Swep.SeqName ) : 0.0 );
		if ( id == 637 /*WGetSeqAct*/ ) return R( LuaOps.At( a, 0 ) is LuaEntity ae && ae.Swep is not null ? SeqActivity( ae.Swep, (int)GmcMath.Num( a, 1 ) ) : -1.0 );
		if ( id == 633 /*WSeq0*/ ) return R( 0.0 );
		var s = InstOf( a );
		// A weapon's client side: the server's run of the same code makes these changes.
		if ( ( (LuaEntity)a[0] ).Shared is not null )
		{
			if ( id == 603 /*WSetClip1*/ || id == 604 /*WSetClip2*/ || id == 607 /*WSetNextPrimaryFire*/ || id == 608 /*WSetNextSecondaryFire*/ || id == 625 /*WSetNextFire*/ || id == 613 /*WSetHoldType*/ || id == 615 /*WEmitSound*/ || id == 612 /*WSendWeaponAnim*/ )
				return LuaOps.Empty;
			if ( id == 611 /*WDefaultReload*/ ) return R( LuaOps.Bool( CanReload( s ) ) );
		}
		switch ( id )
		{
			case 600 /*WGetOwner*/: return R( Owner( s ) );
			case 601 /*WClip1*/: return R( s.Clip1 );
			case 602 /*WClip2*/: return R( s.Clip2 );
			case 603 /*WSetClip1*/: s.Clip1 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case 604 /*WSetClip2*/: s.Clip2 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case 605 /*WGetPrimaryAmmoType*/: return R( (double)AmmoId( LuaOps.ToStringRaw( Sub( s, "Primary" ).RawGetStr( "Ammo" ) ) ) );
			case 606 /*WGetSecondaryAmmoType*/: return R( (double)AmmoId( LuaOps.ToStringRaw( Sub( s, "Secondary" ).RawGetStr( "Ammo" ) ) ) );
			case 607 /*WSetNextPrimaryFire*/: s.Next1 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case 608 /*WSetNextSecondaryFire*/: s.Next2 = GmcMath.Num( a, 1 ); return LuaOps.Empty;
			case 625 /*WSetNextFire*/: s.Next1 = GmcMath.Num( a, 1 ); s.Next2 = s.Next1; return LuaOps.Empty;
			case 609 /*WGetNextPrimaryFire*/: return R( s.Next1 );
			case 610 /*WGetNextSecondaryFire*/: return R( s.Next2 );
			case 616 /*WMaxClip1*/: return R( Field( Sub( s, "Primary" ), "ClipSize", -1 ) );
			case 617 /*WMaxClip2*/: return R( Field( Sub( s, "Secondary" ), "ClipSize", -1 ) );
			case 618 /*WGetPrintName*/: return R( s.Ent.Fields.RawGetStr( "PrintName" ) ?? s.ClassName );
			case 622 /*WIsScripted*/: return R( LuaOps.True );
			case 628 /*WIsReloading*/: return R( LuaOps.Bool( s.Reloading ) );
			case 624 /*WGetActivity*/: return R( (double)s.Activity );
			case 613 /*WSetHoldType*/: s.HoldType = Str( a, 1 ); return LuaOps.Empty;
			case 614 /*WGetHoldType*/: return R( s.HoldType );
			case 626 /*WGetWeaponWorldModel*/: return R( s.Ent.Fields.RawGetStr( "WorldModel" ) ?? "" );
			case 627 /*WGetWeaponViewModel*/: return R( s.Ent.Fields.RawGetStr( "ViewModel" ) ?? "" );
			case 630 /*WGetSlot*/: return R( Field( s.Ent.Fields, "Slot", 0 ) );
			case 612 /*WSendWeaponAnim*/:
				s.Activity = (int)GmcMath.Num( a, 1 );
				GmcSwep.PlayActivity( s, s.Activity );
				return R( LuaOps.True );
			case 611 /*WDefaultReload*/:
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
			case 615 /*WEmitSound*/:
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
	public static LuaSwep HeldIn( PlayerInventory inv ) => inv?.ActiveWeapon is LuaSwep w && w.IsValid() ? w : null;

	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 V3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );

	public static string InputName( int key )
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
	static bool Changes( int id ) => id == 676 /*PGesture*/ || id == 681 /*PEmit*/ || id == 685 /*PVmPlay*/ || id == 674 /*PSetEyeAngles*/ || id == 652 /*PViewPunch*/ || id == 655 /*PRemoveAmmo*/ || id == 656 /*PGiveAmmo*/ || id == 657 /*PSetAmmo*/
		|| id == 664 /*PGive*/ || id == 665 /*PStripWeapons*/ || id == 683 /*PStripWeapon*/ || id == 686 /*PKill*/ || id == 653 /*PFireBullets*/ || id == 671 /*PSelectWeapon*/;

	/// <summary>What a body gesture (ACT_HL2MP_GESTURE_...) is here: 5 an attack, 7 a reload, 0 nothing we show.</summary>
	static int Gesture( int act )
	{
		if ( !State.ActNames.TryGetValue( act, out var name ) ) return 0;
		return name.Contains( "RELOAD" ) ? 7 : name.Contains( "ATTACK" ) ? 5 : 0;
	}

	static object[] PlayerFn( GmcNative f, int id, object[] a )
	{
		if ( id == 672 /*PNoop*/ ) return LuaOps.Empty;
		if ( State.Client && Changes( id ) ) return LuaOps.Empty;
		if ( id == 699 /*PMore*/ ) return MoreFn( f, a );
		if ( id == 698 /*PView*/ )
		{
			// ply:SetFOV( fov, time ), GetFOV(), DrawViewModel( show ): for as long as the weapon in hand is held.
			var pgo = LuaOps.At( a, 0 ) is LuaEntity pe && pe.Alive ? pe.Go : null;
			var vs = pgo is not null && pgo.Components.Get<Player>() is { } vp && HeldBy( vp ) is { } vw ? GmcSwep.Inst( vw ) : null;
			if ( f.FnName == "GetFOV" ) return R( vs is null ? 75.0 : GmcSight.FovNow( vs ) );
			if ( vs is null || State.Client ) return LuaOps.Empty;
			if ( f.FnName == "SetFOV" ) GmcSight.SetFov( vs, GmcMath.Num( a, 1, 0 ), GmcMath.Num( a, 2, 0 ) );
			else if ( GmcMath.Num( a, 2, 0 ) == 0 ) vs.HideView = !LuaOps.Truthy( LuaOps.At( a, 1 ) );
			return LuaOps.Empty;
		}
		if ( id == 676 /*PGesture*/ )
		{
			// ply:SetAnimation( PLAYER_ATTACK1 = 5 / PLAYER_RELOAD = 7 ), DoAttackEvent(), DoReloadEvent(): what others see the body do.
			int anim = f.FnName == "SetAnimation" ? (int)GmcMath.Num( a, 1 ) : f.FnName == "DoReloadEvent" ? 7 : 5;
			if ( f.FnName == "DoAnimationEvent" ) anim = Gesture( (int)GmcMath.Num( a, 1 ) );
			else if ( f.FnName == "AnimRestartGesture" ) anim = Gesture( (int)GmcMath.Num( a, 2 ) );
			var hgo = LuaOps.At( a, 0 ) is LuaEntity he && he.Alive ? he.Go : null;
			var held = hgo is null ? null : HeldIn( hgo.Components.Get<PlayerInventory>() );
			var hs = held is null ? null : GmcSwep.Inst( held );
			if ( hs is not null && ( anim == 5 || anim == 7 ) ) GmcSwep.Body( hs, anim == 7 ? "b_reload" : "b_attack" );
			return LuaOps.Empty;
		}
		if ( id == 677 /*PFalse*/ ) return R( LuaOps.False );
		if ( id == 679 /*PTrue*/ ) return R( LuaOps.True );
		if ( id == 678 /*PZero*/ ) return R( Pace( f.FnName ) );
		if ( id == 682 /*PDuration*/ )
		{
			// SequenceDuration( id ): that sequence's length; without one, the last sequence asked for.
			var di = VmInst( a );
			if ( di is null ) return R( 1.0 );
			int ds = (int)GmcMath.Num( a, 1, 0 );
			if ( ds >= 1 && ds <= State.SeqNames.Count ) return R( ClipLength( di, State.SeqNames[ds - 1] ) ?? di.SeqDuration );
			return R( di.SeqDuration );
		}
		if ( id == 689 /*PVmValid*/ ) { var vi = VmInst( a ); return R( LuaOps.Bool( vi is not null && ( GmcSwep.RemoteHeld( vi ) || vi.Vm is not null && vi.Vm.IsValid() ) ) ); }
		if ( id == 690 /*PVmSetSkin*/ ) { var ki = VmInst( a ); if ( ki is not null ) { ki.VmSkin = (int)GmcMath.Num( a, 1 ); } return LuaOps.Empty; }
		if ( id == 691 /*PVmGetSkin*/ ) { var ki2 = VmInst( a ); return R( ki2 is null ? 0.0 : (double)ki2.VmSkin ); }
		if ( id == 692 /*PVmGetModel*/ ) { var mi = VmInst( a ); return R( mi is null ? "" : LuaOps.ToStringRaw( mi.Ent.Fields.RawGetStr( "ViewModel" ) ) ); }
		if ( id == 693 /*PVmGetMaterial*/ ) return R( "" );
		if ( id == 687 /*PVmGetSeq*/ ) { var gi = VmInst( a ); return R( gi is null ? 0.0 : SeqId( gi.SeqName ) ); }
		if ( id == 688 /*PVmSeqAct*/ ) { var ai = VmInst( a ); return R( ai is null ? -1.0 : SeqActivity( ai, (int)GmcMath.Num( a, 1 ) ) ); }
		if ( id == 680 /*PUniqueID*/ ) return R( LuaOps.At( a, 0 ) is LuaEntity ue ? (double)ue.Index : 0.0 );
		if ( id == 681 /*PEmit*/ ) { if ( LuaOps.At( a, 0 ) is LuaEntity ee && ee.Alive ) GmcSound.Play( ee.Go.WorldPosition, ee.Go, Str( a, 1 ), GmcMath.Num( a, 3, 100 ), GmcMath.Num( a, 4, 1 ) ); return LuaOps.Empty; }
		if ( id == 684 /*PVmLookup*/ )
		{
			// Sequence ids are our own: the mounted model plays clips by name. -1 when the model has no such sequence.
			var sn = Str( a, 1 );
			var li = VmInst( a );
			var known = li?.Ent is null ? null : GmcSound.VmActs( GmcSwep.VmKey( li ) );
			double? length = li is null ? 1.0 : ClipLength( li, sn );
			if ( length is null && ( known is not null && known.Complete || GmcModels.Skel( GmcSwep.VmKey( li ) ) is { } sk && sk.Clips.Count > 0 ) ) return R( -1.0 );
			return new object[] { SeqId( sn ), length ?? 1.0 };
		}
		if ( id == 695 /*PVmPose*/ || id == 696 /*PVmAttachment*/ )
		{
			// Where the view model is; while none is showing, the player's eyes.
			var ve = LuaOps.At( a, 0 ) as LuaEntity;
			if ( ve is null ) throw new LuaError( "bad argument #1 (Entity expected)" );
			if ( id == 696 /*PVmAttachment*/ && GmcModels.State.Drawing && VmInst( a ) is { } di2 ) return R( GmcModels.AttachmentAt( GmcModels.ViewOf( di2 ), (int)GmcMath.Num( a, 1, 0 ) ) );
			if ( id == 696 /*PVmAttachment*/ && ve.Alive ) return R( GmcPhys.AttachmentAt( ve, (int)GmcMath.Num( a, 1, 0 ) ) );
			if ( !ve.Alive && ( ve.VmOwner is null || !ve.VmOwner.Alive ) ) throw new LuaError( "Tried to use a NULL entity!" );
			var pose = GmcModels.State.Drawing ? GmcModels.State.View : ve.Alive ? ve.Go.WorldTransform : ve.VmOwner.Go.Components.Get<Player>()?.EyeTransform ?? ve.VmOwner.Go.WorldTransform;
			var pa = GmcCalls.Euler( pose.Rotation );
			if ( id == 696 /*PVmAttachment*/ )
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
		if ( id == 697 /*PVmCycle*/ )
		{
			var ci = VmInst( a );
			return R( ci is null ? 0.0 : GmcSwep.Cycle( ci ) );
		}
		if ( id == 685 /*PVmPlay*/ )
		{
			int seq = (int)GmcMath.Num( a, 1 );
			if ( seq < 1 || seq > State.SeqNames.Count ) return LuaOps.Empty;
			var vinst = VmInst( a );
			if ( vinst?.Ent is null ) return LuaOps.Empty;
			var clip = State.SeqNames[seq - 1];
			GmcSwep.PlaySequence( vinst, clip );
			return LuaOps.Empty;
		}
		var self = LuaOps.At( a, 0 ) as LuaEntity;
		var p = self is not null && self.Alive ? self.Go.Components.Get<Player>() : null;
		switch ( id )
		{
			case 663 /*PStub*/:
			{
				var api = GmcApi.State.For( f.Env );
				if ( api.Warned.Add( "Player:" + f.FnName ) ) api.Unsupported.Add( "Player:" + f.FnName );
				return LuaOps.Empty;
			}
			case 650 /*PGetShootPos*/: return R( p is null ? V( self.Go.WorldPosition ) : V( p.EyeTransform.Position ) );
			case 651 /*PGetAimVector*/: return R( p is null ? V( self.Go.WorldRotation.Forward ) : V( p.EyeTransform.Forward ) );
			case 673 /*PEyeAngles*/:
			{
				var r = p is null ? self.Go.WorldRotation : p.EyeTransform.Rotation;
				var an = r.Angles();
				return R( new LuaAng( an.pitch, an.yaw, an.roll ) );
			}
			case 674 /*PSetEyeAngles*/:
			{
				// Recoil, mostly. A guest is sent the turn, not the angles: they have moved on since the host last heard.
				if ( p is null || p.Controller is null || !p.Controller.IsValid() ) return LuaOps.Empty;
				var to = GmcMath.Ang( a, 1 );
				if ( !p.IsProxy ) { p.Controller.EyeAngles = new Angles( (float)to.P, (float)to.Y, 0f ); return LuaOps.Empty; }
				var was = GmcCalls.Euler( p.EyeTransform.Rotation );
				if ( HeldBy( p ) is { } ew ) ew.NetTurn( new Angles( (float)to.P - was.pitch, MathX.DeltaDegrees( was.yaw, (float)to.Y ), 0f ) );
				return LuaOps.Empty;
			}
			case 652 /*PViewPunch*/:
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
			case 654 /*PGetAmmoCount*/: return R( Reserve( self?.Go, AmmoIdOf( LuaOps.At( a, 1 ) ) ) );
			case 655 /*PRemoveAmmo*/:
			{
				int aid = AmmoIdOf( LuaOps.At( a, 2 ) );
				SetReserve( self.Go, aid, Reserve( self.Go, aid ) - GmcMath.Num( a, 1 ) );
				return LuaOps.Empty;
			}
			case 656 /*PGiveAmmo*/:
			{
				int aid = AmmoIdOf( LuaOps.At( a, 2 ) );
				double n = GmcMath.Num( a, 1 );
				SetReserve( self.Go, aid, Reserve( self.Go, aid ) + n );
				return R( n );
			}
			case 657 /*PSetAmmo*/: SetReserve( self.Go, AmmoIdOf( LuaOps.At( a, 2 ) ), GmcMath.Num( a, 1 ) ); return LuaOps.Empty;
			case 658 /*PGetActiveWeapon*/:
			{
				var inv = p?.GetComponent<PlayerInventory>();
				var w = HeldIn( inv );
				if ( State.Client && w is not null && State.Insts.TryGetValue( w.GameObject.Id, out var ws ) && ws.Client is not null ) return R( ws.Client );
				return R( w is not null && w.IsValid() ? (object)GmcWorld.Wrap( w.GameObject ) : GmcWorld.State.Null );
			}
			case 659 /*PKeyDown*/: { var n = InputName( (int)GmcMath.Num( a, 1 ) ); return R( LuaOps.Bool( n is not null && ( GmcInput.Down( p, n ) || ( State.ForceAttack1 && n == "attack1" ) || ( State.ForceAttack2 && n == "attack2" ) ) ) ); }
			case 660 /*PKeyPressed*/: { var n = InputName( (int)GmcMath.Num( a, 1 ) ); return R( LuaOps.Bool( n is not null && GmcInput.Pressed( p, n ) ) ); }
			case 661 /*PKeyReleased*/: { var n = InputName( (int)GmcMath.Num( a, 1 ) ); return R( LuaOps.Bool( n is not null && GmcInput.Released( p, n ) ) ); }
			case 694 /*PSprinting*/: return R( LuaOps.Bool( GmcInput.Down( p, "Run" ) ) );
			case 666 /*PCrouching*/: return R( LuaOps.Bool( GmcInput.Down( p, "Duck" ) ) );
			case 662 /*PGetEyeTrace*/:
			{
				var args = new LuaTable();
				var o = p is null ? self.Go.WorldPosition : p.EyeTransform.Position;
				var d = p is null ? self.Go.WorldRotation.Forward : p.EyeTransform.Forward;
				args.RawSet( "start", V( o ) );
				args.RawSet( "endpos", V( o + d * 32768 ) );
				args.RawSet( "filter", self );
				return GmcWorld.Trace( f, args );
			}
			case 686 /*PKill*/:
				// Sandbox's own "kill" command: unlimited damage from the player itself.
				// A running test holds it off, so weapons that kill their owner can be tested too.
				if ( p is not null && Math.Abs( Time.Now - State.KillHeldAt ) >= 1 ) p.OnDamage( new DamageInfo( GmcK.MaxFloat, p.GameObject, null ) );
				return LuaOps.Empty;
			case 667 /*PGetViewModel*/: return R( self is null || !self.Alive ? GmcWorld.State.Null : ViewModelOf( f.Env, self, GmcMath.Num( a, 1, 0 ) > 0 ? 1 : 0 ) );
			case 668 /*PGetWeapons*/:
			{
				var t = new LuaTable();
				var inv = p?.GetComponent<PlayerInventory>();
				double n = 0;
				if ( inv is not null )
					foreach ( var w in inv.Weapons ) t.RawSet( ++n, GmcWorld.Wrap( w.GameObject ) );
				return R( t );
			}
			case 675 /*PGetWeaponCount*/: { var inv = p?.GetComponent<PlayerInventory>(); double n = 0; if ( inv is not null ) foreach ( var w in inv.Weapons ) n++; return R( n ); }
			case 669 /*PHasWeapon*/: case 670 /*PGetWeapon*/:
			{
				var inv = p?.GetComponent<PlayerInventory>();
				var cls = Str( a, 1 );
				if ( inv is not null )
					foreach ( var w in inv.Weapons )
						if ( w is LuaSwep ls && GmcWeapons.State.Insts.TryGetValue( ls.GameObject.Id, out var si ) && si.ClassName == cls )
							return R( id == 669 /*PHasWeapon*/ ? (object)LuaOps.True : GmcWorld.Wrap( w.GameObject ) );
				return R( id == 669 /*PHasWeapon*/ ? (object)LuaOps.False : GmcWorld.State.Null );
			}
			case 664 /*PGive*/:
			{
				GmcSwep.Give( p, Str( a, 1 ) );
				return R( GmcWorld.State.Null );
			}
			case 671 /*PSelectWeapon*/: return LuaOps.Empty;
			case 665 /*PStripWeapons*/:
			{
				var inv = p?.GetComponent<PlayerInventory>();
				if ( inv is not null )
					foreach ( var w in inv.Weapons.ToList() )
						if ( w is LuaSwep ) inv.Remove( w );
				return LuaOps.Empty;
			}
			case 683 /*PStripWeapon*/:
			{
				// ply:StripWeapon( class ): only that weapon.
				var cls = LuaOps.ToStringRaw( LuaOps.At( a, 1 ) );
				var inv = p?.GetComponent<PlayerInventory>();
				if ( inv is not null && cls is not null )
					foreach ( var w in inv.Weapons.ToList() )
						if ( w is LuaSwep ls && ls.LuaClass == cls ) { inv.Remove( w ); break; }
				return LuaOps.Empty;
			}
			case 653 /*PFireBullets*/:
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
		GmcModels.ViewMethods( t, env );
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
			if ( s is null || group < 0 || group > 15 ) return f.FnName == "GetBodygroup" ? R( 0.0 ) : LuaOps.Empty;
			int shift = ( group & 7 ) * 8;
			if ( f.FnName == "GetBodygroup" ) return R( (double)Math.Max( 0L, ( ( ( group < 8 ? s.VmBody : s.VmBody2 ) >> shift ) & 255L ) - 1L ) );
			SetVmGroup( s, group, (int)GmcMath.Num( a, 2, 0 ) );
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
	public static void ApplyBody( ModelRenderer r, long body, int first = 0 )
	{
		if ( r is null || r.Model is null ) return;
		for ( int g = 0; g < 8; g++ )
		{
			int value = (int)( ( body >> ( g * 8 ) ) & 255L ) - 1;
			if ( value < 0 || first + g >= r.Model.BodyGroupCount ) continue;
			var was = r.BodyGroups;
			r.SetBodyGroup( first + g, value );
			if ( r.GetBodyGroup( first + g ) != value ) r.BodyGroups = was;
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
		if ( t is null ) return;
		// Bullets that go through things fire the next one from their callback. Each costs a dozen script calls and Breen
		// stops at 128, with an error nothing can catch: the third level waits until the first bullet is done.
		if ( State.BulletAt != GmcApi.State.Now ) { State.BulletAt = GmcApi.State.Now; State.BulletDepth = 0; State.LaterBullets.Clear(); }
		if ( State.BulletDepth >= 3 )
		{
			if ( State.LaterBullets.Count < 256 ) State.LaterBullets.Add( new GmcBullet { Fn = f, Shooter = shooter, Table = Shallow( t ), Swep = swep } );
			return;
		}
		State.BulletDepth++;
		try { FireNow( f, shooter, t, swep ); }
		finally { State.BulletDepth--; }
		if ( State.BulletDepth > 0 ) return;
		int done = 0;
		while ( done < State.LaterBullets.Count )
		{
			var b = State.LaterBullets[done];
			done++;
			FireLater( b );
		}
		State.LaterBullets.Clear();
	}

	/// <summary>Runs a bullet that waited; what it fires in turn joins the same list.</summary>
	static void FireLater( GmcBullet b )
	{
		State.BulletDepth = 3;
		try { FireNow( b.Fn, b.Shooter, b.Table, b.Swep ); }
		finally { State.BulletDepth = 0; }
	}

	/// <summary>The caller may change its table before the bullet runs.</summary>
	static LuaTable Shallow( LuaTable t )
	{
		var copy = new LuaTable();
		int pos = -1;
		while ( ( pos = t.NextPosition( pos ) ) >= 0 ) copy.RawSet( t.KeyAt( pos ), t.ValueAt( pos ) );
		return copy;
	}

	static void FireNow( GmcNative f, LuaEntity shooter, LuaTable t, GmcSwepInst swep )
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
			var tr = GmcCalls.Ray( V3( src ), V3( src ) + d * (float)dist ).IgnoreGameObjectHierarchy( shooter.Go );
			tr = tr.WithCollisionRules( "bullet" );
			tr = tr.WithoutTags( "playercontroller", "trigger", "playerclip" );
			tr = tr.UseHitboxes();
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

	/// <summary>The player's speeds and sizes in GMod's own Sandbox. Addons divide by some of them.</summary>
	static double Pace( string name )
	{
		switch ( name )
		{
			case "GetWalkSpeed": case "GetMaxSpeed": case "GetJumpPower": return 200;
			case "GetRunSpeed": return 400;
			case "GetSlowWalkSpeed": return 100;
			case "GetCrouchedWalkSpeed": case "GetDuckSpeed": case "GetUnDuckSpeed": return 0.3;
			case "GetStepSize": return 18;
			default: return 0;
		}
	}

	public static LuaTable TraceTable( SceneTraceResult r, Vector3 start )
	{
		var res = new LuaTable();
		res.RawSet( "StartPos", V( start ) );
		res.RawSet( "Hit", LuaOps.Bool( r.Hit ) );
		res.RawSet( "Fraction", (double)r.Fraction );
		res.RawSet( "HitPos", V( r.Hit ? r.HitPosition : r.EndPosition ) );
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



