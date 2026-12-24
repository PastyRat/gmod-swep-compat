//
// LuaSwep: Sandbox's BaseSandboxWeapon driven by a GMod SWEP table. The weapon's GameObject is a
// LuaEntity whose Fields are weapons.Get( class ); the engine's input handling is replaced by a
// GMod-style loop (PrimaryAttack when the button is down and CurTime() >= NextPrimaryFire, Think,
// Deploy/Holster on equip changes). Everything that must survive a script reload lives in
// GmcWeapons.State, because private fields of script Components reset when scripts reload.
//
// The Lua weapon runs in the host's server state, for guests' weapons too (their buttons reach the host through
// their connection). What everyone sees is built on each machine from the synced Look* properties (GmcLooks).
//

public sealed class LuaSwep : BaseSandboxWeapon
{
	/// <summary>The GMod class this weapon plays; set right after it is spawned.</summary>
	[Property, Sync( SyncFlags.FromHost )] public string LuaClass { get; set; } = "";

	// How it looks, written by the host (GmcLooks.Publish) and applied by everyone (GmcLooks.Update).
	[Sync( SyncFlags.FromHost )] public string LookWorld { get; set; } = "";
	[Sync( SyncFlags.FromHost )] public string LookView { get; set; } = "";
	[Sync( SyncFlags.FromHost )] public string LookHold { get; set; } = "pistol";
	[Sync( SyncFlags.FromHost )] public string LookTitle { get; set; } = "";
	[Sync( SyncFlags.FromHost )] public bool LookFlip { get; set; }
	[Sync( SyncFlags.FromHost )] public float LookFov { get; set; } = 62f;
	[Sync( SyncFlags.FromHost )] public int LookSkin { get; set; }
	[Sync( SyncFlags.FromHost )] public int LookViewSkin { get; set; }
	[Sync( SyncFlags.FromHost )] public long LookViewBody { get; set; }                     // the view model's body groups: a byte each, value + 1, 0 for not set
	[Sync( SyncFlags.FromHost )] public long LookViewBody2 { get; set; }                    // groups 8 to 15
	[Sync( SyncFlags.FromHost )] public bool LookHands { get; set; }                        // SWEP.UseHands: the view model has no arms of its own
	[Sync( SyncFlags.FromHost )] public float LookViewFov { get; set; }                     // the field of view the weapon draws its view model with, across at 16:9; 0: LookFov's
	[Sync( SyncFlags.FromHost )] public int LookTracer { get; set; } = 1;       // every how many bullets a tracer shows

	// Sights and scopes (GmcSight), for the holder's screen.
	[Sync( SyncFlags.FromHost )] public float LookAim { get; set; } = 75f;                  // ply:SetFOV; GMod's 75 is no zoom
	[Sync( SyncFlags.FromHost )] public Vector3 LookSightPos { get; set; }                  // GetViewModelPosition, relative to the eye
	[Sync( SyncFlags.FromHost )] public Rotation LookSightRot { get; set; } = Rotation.Identity;
	[Sync( SyncFlags.FromHost )] public Rotation LookTilt { get; set; } = Rotation.Identity;    // what CalcView adds to the view's angles
	[Sync( SyncFlags.FromHost )] public bool LookHide { get; set; }                         // ply:DrawViewModel( false )
	[Sync( SyncFlags.FromHost )] public bool LookCross { get; set; } = true;                // SWEP.DrawCrosshair
	[Sync( SyncFlags.FromHost )] public float LookTurn { get; set; } = 1f;                  // AdjustMouseSensitivity
	[Sync( SyncFlags.FromHost )] public float LookSway { get; set; } = 1f;
	[Sync( SyncFlags.FromHost )] public float LookBob { get; set; } = 1f;
	[Sync( SyncFlags.FromHost )] public string LookHud { get; set; } = "";                  // what DrawHUD drew, for a guest

	// The ammo HUD's numbers. The engine's own settings for these aren't networked.
	[Sync( SyncFlags.FromHost )] public bool LuaUsesAmmo { get; set; }
	[Sync( SyncFlags.FromHost )] public int LuaClipSize { get; set; }

	/// <summary>
	/// The engine refuses a second weapon of the same type and prefab (it donates its ammo instead). Every Lua
	/// class shares this component type, so the duplicate rule is ours: one per Lua class.
	/// </summary>
	protected override bool OnAdding( BaseInventoryComponent inventory )
	{
		var pending = GmcWeapons.State.PendingClass;
		if ( ( LuaClass is null || LuaClass == "" ) && pending is not null && pending != "" ) LuaClass = pending;
		ApplyTitle();      // before the pickup notice reads it
		if ( LuaClass is null || LuaClass == "" ) return base.OnAdding( inventory );
		foreach ( var other in inventory.GameObject.GetComponentsInChildren<LuaSwep>( true ) )
			if ( other != this && other.LuaClass == LuaClass ) return base.OnAdding( inventory );
		return true;
	}

	/// <summary>The weapon's own name for the weapon select menu and the pickup notice (the prefab only has "GMod weapon").</summary>
	public void ApplyTitle()
	{
		if ( LuaClass is null || LuaClass == "" ) return;
		DisplayName = GmcWeapons.State.Titles.TryGetValue( LuaClass, out var title ) ? title : LuaClass;
	}

	protected override bool WantsPrimaryAttack() => false;
	protected override bool WantsSecondaryAttack() => false;
	protected override bool WantsReload() => false;

	protected override void OnControl()
	{
		var inst = GmcSwep.Inst( this );
		if ( inst is not null ) { inst.ControlCalls++; GmcSwep.Control( inst ); }
	}

	bool FirstPerson => Owner is not null && Owner.IsValid() && Owner.Controller is not null && Owner.Controller.IsValid() && !Owner.Controller.ThirdPerson;

	/// <summary>The sights' zoom. The game calls this for the weapon in the local player's hands, once the view is set up.</summary>
	public override void OnCameraSetup( Player player, CameraComponent camera )
	{
		if ( !FirstPerson ) return;
		camera.FieldOfView = GmcSight.Zoomed( camera.FieldOfView, GmcLooks.Of( this ).Aim );
		if ( LookTilt != Rotation.Identity ) camera.WorldRotation = camera.WorldRotation * LookTilt;
	}

	// SWEP.DrawCrosshair = false: the game leaves the crosshair out. (Scripts can't override DrawHud: Painter is unavailable.)
	public override bool WantsHideHud => !LookCross;
	public override HudElement HiddenHudElements => HudElement.Crosshair;

	protected override void OnUpdate()
	{
		base.OnUpdate();
		var inst = GmcSwep.Inst( this );
		if ( inst is not null && inst.Ent is not null ) GmcLooks.Publish( this, inst );
		GmcLooks.Update( this );        // before Lua's Deploy, so its draw animation has a model to play on
		if ( inst is null ) GmcWeapons.ApplyEngineAmmo( this );
		else GmcSwep.Update( this );
		if ( Owner is not null && Owner.IsValid() && !Owner.IsProxy && Owner.GetComponent<PlayerInventory>()?.ActiveWeapon == this ) GmcLooks.Screen( this, Owner.Controller, FirstPerson );
	}

	/// <summary>Lua's own drawing of the view model, once the camera and the engine's view model stand where they will be seen.</summary>
	protected override void OnPreRender()
	{
		base.OnPreRender();
		if ( Owner is null || !Owner.IsValid() || Owner.IsProxy || !Networking.IsHost ) return;
		var inst = GmcSwep.Inst( this );
		if ( inst?.Client is null || !inst.Deployed || !GmcSwep.DrawsView( inst ) ) return;
		if ( FirstPerson && !LookHide ) GmcModels.Frame( this, inst, true ); else GmcModels.Hide();
	}

	protected override void OnDisabled()
	{
		// A holstered weapon's GameObject is disabled, so OnUpdate stops: holster and hide here.
		base.OnDisabled();
		GmcSwep.Disabled( this );
		GmcLooks.ScreenOff( this );
	}

	protected override void OnDestroy()
	{
		GmcSwep.Remove( this );
		GmcWeapons.State.Looks.Remove( GameObject.Id );
		base.OnDestroy();
	}

	/// <summary>Fires one bullet trace the engine's way (damage, force, impact effects).</summary>
	public void LuaShoot( SceneTraceResult tr, float damage, float force )
	{
		ShootBullet( tr, damage, force, hitboxTags: true );
	}

	/// <summary>The Lua reserve for primary fire, mirrored every frame (the HUD reads Ammo1).</summary>
	[Sync( SyncFlags.FromHost )] public int LuaReserve { get; set; }

	protected override int GetReserveAmmo( BaseAmmoResource type ) => LuaReserve;

	/// <summary>Tracers, impacts and muzzle presentation for a volley, the engine's way.</summary>
	public void LuaEffects( ShotEffect[] shots )
	{
		ShootEffects( shots );
		if ( HeldElsewhere ) NetShots( shots );
	}

	/// <summary>
	/// In a guest's hands. The engine's ShootEffects leaves the weapon's owner out (it expects them to have fired it
	/// themselves), but the host fires these, so the holder is sent the shots separately.
	/// </summary>
	bool HeldElsewhere => Networking.IsHost && Owner is not null && Owner.IsValid() && Owner.IsProxy;

	/// <summary>The muzzle flash without a bullet to show.</summary>
	public void LuaFlash()
	{
		ShootEffects();
		if ( HeldElsewhere ) NetFlash();
	}

	/// <summary>Runs on every machine for every bullet: the engine's impact, flash and attack pose, then our tracer.</summary>
	protected override void OnShootEffects( ShotEffect shot )
	{
		base.OnShootEffects( shot );
		GmcLooks.Tracer( this, shot );
	}

	// ---- from the host to the player holding it ----------------------------------------------

	[Rpc.Owner( NetFlags.HostOnly )]
	public void NetShots( ShotEffect[] shots )
	{
		foreach ( var shot in shots ) OnShootEffects( shot );
	}

	[Rpc.Owner( NetFlags.HostOnly )]
	public void NetFlash() => WeaponModel?.OnAttack();

	/// <summary>Plays a view-model clip (by name) or activity on the holder's screen.</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void NetView( string clip, string act ) => GmcLooks.Play( this, clip, act );

	/// <summary>Plays a view-model sequence at any speed, from any point (GmcSwep.PlaySequence).</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void NetGraph( string clip, float cycle, float rate, float length ) => GmcLooks.PlayGraph( this, clip, cycle, rate, length );

	/// <summary>ply:ViewPunch() for a guest.</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void NetPunch( Angles by ) => GmcSwep.Punch( by );

	/// <summary>ply:SetEyeAngles() for a guest, as a turn: the host's idea of where they look is a moment old.</summary>
	[Rpc.Owner( NetFlags.HostOnly )]
	public void NetTurn( Angles by )
	{
		var c = Owner?.Controller;
		if ( c is not null && c.IsValid() ) c.EyeAngles = c.EyeAngles + by;
	}

	/// <summary>A gesture of the holder's body (b_attack, b_reload), for everyone.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void NetBody( string trigger )
	{
		var body = HolderRenderer;
		if ( body is not null && body.IsValid() ) body.Animation.Parameters.TryTrigger( trigger );
	}
}

public static class GmcSwep
{
	public const string PrefabPath = "gmodcompat/weapons/lua_swep.prefab";

	static readonly GmcSwepState State = GmcWeapons.State;

	/// <summary>The Lua side of a weapon, created on first use (host only, after the loader is done).</summary>
	public static GmcSwepInst Inst( LuaSwep w )
	{
		if ( w.LuaClass is null || w.LuaClass == "" ) return null;
		if ( State.Insts.TryGetValue( w.GameObject.Id, out var have ) ) return have;
		if ( !Networking.IsHost ) return null;
		var box = GmcState.Box;
		if ( box.Phase != "done" || box.ServerEnv is null ) return null;

		var env = box.ServerEnv;
		var inst = new GmcSwepInst();
		inst.Swep = w;
		inst.Env = env;
		inst.ClassName = w.LuaClass;
		w.ApplyTitle();
		State.Insts[w.GameObject.Id] = inst;          // before Lua runs: a failure is reported once, not every frame

		var weapons = env.GetGlobal( "weapons" ) as LuaTable;
		var get = weapons?.RawGetStr( "Get" );
		var table = get is null ? null : LuaOps.Call1( get, w.LuaClass ) as LuaTable;
		if ( table is null )
		{
			box.Errors.Add( "weapon '" + w.LuaClass + "' is not registered" );
			return inst;
		}

		var ent = GmcWorld.Wrap( w.GameObject );
		ent.ClassName = w.LuaClass;
		ent.Swep = inst;
		ent.Lib = null;
		ent.Split = true;      // client code is sent to the client's instance ( LuaEntity.Seen )
		inst.Ent = ent;
		ent.Fields.RawSet( "Weapon", ent );      // GMod: SWEP.Weapon is the weapon itself
		int pos = -1;
		while ( ( pos = table.NextPosition( pos ) ) >= 0 ) ent.Fields.RawSet( table.KeyAt( pos ), table.ValueAt( pos ) );
		ent.Fields.RawSet( "Weapon", ent );
		GmcModels.AddDt( ent, env );
		inst.HoldType = LuaOps.ToStringRaw( ent.Fields.RawGetStr( "HoldType" ) ?? "pistol" );
		RefreshOwner( inst );
		GmcWeapons.CallSwep( inst, "SetupDataTables", null );
		GmcWeapons.CallSwep( inst, "Initialize", null );
		inst.Inited = true;
		return inst;
	}

	static void RefreshOwner( GmcSwepInst inst )
	{
		var go = GmcWeapons.OwnerGo( inst );
		object owner = go is null ? GmcWorld.State.Null : GmcWorld.Wrap( go );
		inst.Ent.Fields.RawSet( "Owner", owner );
		inst.Ent.Fields.RawSet( "_owner", owner );
		if ( go is not null ) GmcWeapons.GiveStartAmmo( inst );
	}

	public static void Remove( LuaSwep w )
	{
		if ( !State.Insts.TryGetValue( w.GameObject.Id, out var inst ) ) return;
		State.Insts.Remove( w.GameObject.Id );
		if ( inst.Ent is not null ) GmcWeapons.CallSwep( inst, "OnRemove", null );
	}

	/// <summary>Per frame: owner, Deploy/Holster, reload completion, Think.</summary>
	public static void Update( LuaSwep w )
	{
		var inst = Inst( w );
		if ( inst is null || inst.Ent is null ) return;
		RefreshOwner( inst );
		var look = GmcLooks.Of( w );
		inst.Vm = look.Vm;
		inst.FirstPerson = look.VmObject;
		GmcWeapons.TickReload( inst );
		GmcWeapons.SyncEngineAmmo( w, inst );

		var player = w.Owner;
		bool active = false;
		if ( player is not null && player.IsValid() )
		{
			var inv = player.GetComponent<PlayerInventory>();
			active = inv is not null && inv.ActiveWeapon == w;
		}

		if ( active && !inst.Deployed )
		{
			inst.Deployed = true;
			GmcSight.Reset( inst );
			GmcClient.Of( inst );
			GmcClient.Call( inst, "Deploy" );
			GmcWeapons.CallSwep( inst, "Deploy", null );
		}
		else if ( !active && inst.Deployed )
		{
			inst.Deployed = false;
			GmcClient.Call( inst, "Holster" );
			GmcWeapons.CallSwep( inst, "Holster", null );
			GmcSight.Reset( inst );
		}
		// The client's run comes first: it must see the values from before the server's run changes them.
		if ( active ) { GmcClient.Call( inst, "Think" ); GmcWeapons.CallSwep( inst, "Think", null ); }
		bool guest = active && RemoteHeld( inst );
		if ( guest ) Control( inst );        // the engine only runs OnControl on the holder's own machine
		if ( active ) GmcSight.Update( inst, player );
		if ( active ) SendGraph( inst );
		if ( active ) PlayViewModelEvents( w, inst );
		if ( guest && inst.Client is not null && DrawsView( inst ) ) GmcModels.Frame( w, inst, false );
		// GMod calls SWEP:PreDrawViewModel( vm, weapon, ply ) every frame it draws the view model (skins, materials).
		if ( active && inst.Client is null && ( guest || inst.Vm is not null && inst.Vm.IsValid() ) && inst.Ent.Fields.RawGetStr( "PreDrawViewModel" ) is not null )
		{
			var holder = GmcWorld.Wrap( player.GameObject );
			GmcWeapons.CallSwepArgs( inst, "PreDrawViewModel", new object[] { inst.Ent, GmcWeapons.ViewModelOf( inst.Env, holder, 0 ), inst.Ent, holder } );
		}
	}

	/// <summary>Plays the sound events (reload clip-out/in, bolt, draw...) of the view-model clip that is running.</summary>
	static void PlayViewModelEvents( LuaSwep w, GmcSwepInst inst )
	{
		var vm = inst.Vm;
		VmKey( inst );
		double now = Time.Now;
		string clip;
		if ( inst.Graph )
		{
			GraphEvents( w, inst );
			return;
		}
		if ( RemoteHeld( inst ) )
		{
			// A guest's view model is on their machine: follow the sequence the host asked for.
			clip = inst.SeqName;
			if ( inst.VmClipStart != inst.SeqStart ) { inst.VmClip = clip; inst.VmClipStart = inst.SeqStart; inst.VmClipNext = 0; }
		}
		else
		{
			if ( vm is null || !vm.IsValid() ) return;
			clip = "" + TypeLibrary.GetPropertyValue( vm, "Current" );
			if ( clip != inst.VmClip ) { inst.VmClip = clip; inst.VmClipStart = now; inst.VmClipNext = 0; }
		}
		var seq = GmcSound.SeqSounds( inst.VmModelKey, clip );
		if ( seq is null ) return;
		double t = now - inst.VmClipStart;
		while ( inst.VmClipNext < seq.Cycles.Count && seq.Cycles[inst.VmClipNext] * seq.Duration <= t )
		{
			EventSound( w, inst, seq.Names[inst.VmClipNext] );
			inst.VmClipNext++;
		}
	}

	/// <summary>A sound event of the view model's sequence, unless SWEP:FireAnimationEvent says it is handled.</summary>
	static void EventSound( LuaSwep w, GmcSwepInst inst, string name )
	{
		if ( GmcClient.Has( inst, "FireAnimationEvent" ) && LuaOps.Truthy( LuaOps.At( GmcClient.Call( inst, "FireAnimationEvent",
			new object[] { inst.Client, new LuaVec( w.WorldPosition.x, w.WorldPosition.y, w.WorldPosition.z ), new LuaAng( 0, 0, 0 ), 5004.0, name } ), 0 ) ) ) return;
		GmcSound.Play( w.WorldPosition, w.GameObject, name );
	}

	static void GraphEvents( LuaSwep w, GmcSwepInst inst )
	{
		if ( inst.VmSerial != inst.SeqSerial ) { inst.VmSerial = inst.SeqSerial; inst.VmClip = inst.SeqName; inst.VmClipNext = 0; }
		var seq = inst.SeqRate <= 0 ? null : GmcSound.SeqSounds( inst.VmModelKey, inst.SeqName );
		if ( seq is null ) return;
		double at = Cycle( inst );
		while ( inst.VmClipNext < seq.Cycles.Count && seq.Cycles[inst.VmClipNext] <= at )
		{
			EventSound( w, inst, seq.Names[inst.VmClipNext] );
			inst.VmClipNext++;
		}
	}

	// ---- sequences by name -------------------------------------------------------------------

	/// <summary>Does the weapon draw anything of its own with its view model?</summary>
	public static bool DrawsView( GmcSwepInst s ) => GmcClient.Has( s, "PreDrawViewModel" ) || GmcClient.Has( s, "ViewModelDrawn" ) || GmcClient.Has( s, "PostDrawViewModel" );

	/// <summary>How far the view model's sequence has got, 0 to 1.</summary>
	public static double Cycle( GmcSwepInst s ) =>
		s.SeqDuration <= 0 ? 0 : Math.Clamp( s.SeqCycle0 + ( GmcApi.State.Now - s.SeqStart ) * s.SeqRate / s.SeqDuration, 0, 1 );

	static void Started( GmcSwepInst s ) { s.SeqStart = GmcApi.State.Now; s.SeqRate = 1; s.SeqCycle0 = 0; s.SeqSerial++; }

	/// <summary>
	/// vm:SendViewModelMatchingSequence(). The mount plays the sequences that have an activity; the first one without turns
	/// this weapon over to a graph of our own, which can play them all (GmcModels.GraphOf).
	/// </summary>
	public static void PlaySequence( GmcSwepInst s, string clip )
	{
		s.SeqName = clip.ToLowerInvariant();
		s.SeqDuration = GmcWeapons.ClipLength( s, clip ) ?? 1;
		s.SeqActivity = 0;
		Started( s );
		s.ByName = true;
		var acts = GmcSound.VmActs( VmKey( s ) );
		if ( !s.Graph && ( acts is null || !acts.ActOf.TryGetValue( s.SeqName, out var act ) || act == "-" ) ) ToGraph( s );
		if ( s.Graph ) s.GraphDirty = true; else PlayView( s, clip, null );
	}

	/// <summary>Whether none of a view model's sequences has an activity (false when the packager's table lacks it).</summary>
	public static bool NoActivities( string path )
	{
		if ( GmcSound.VmActs( path.Replace( '\\', '/' ).ToLowerInvariant() ) is not { } acts ) return false;
		foreach ( var act in acts.ActOf.Values ) if ( act != "-" && act != "" ) return false;
		return GmcModels.Skel( path ) is { } k && k.Clips.Count > 0;
	}

	/// <summary>The sequence such a model rests in: the shortest name with "idle", else any.</summary>
	public static string RestClip( string path )
	{
		string best = null, any = null;
		foreach ( var n in GmcModels.Skel( path ).Clips.Values )
		{
			any ??= n;
			if ( n.ToLowerInvariant().Contains( "idle" ) && ( best is null || n.Length < best.Length ) ) best = n;
		}
		return best ?? any;
	}

	static void ToGraph( GmcSwepInst s )
	{
		if ( !s.Graph && s.SeqName != "" && GmcModels.ClipOf( GmcModels.Skel( VmKey( s ) ), s.SeqName ) is not null ) s.Graph = true;
	}

	/// <summary>vm:SetPlaybackRate(), from where the sequence is now.</summary>
	public static void SetRate( GmcSwepInst s, double rate )
	{
		if ( State.Client || rate == s.SeqRate || !( rate > -1000 && rate < 1000 ) ) return;
		s.SeqCycle0 = Cycle( s );
		s.SeqStart = GmcApi.State.Now;
		s.SeqRate = rate;
		ToGraph( s );
		s.GraphDirty = s.Graph;
	}

	public static void SetCycle( GmcSwepInst s, double cycle )
	{
		if ( State.Client || !( cycle >= 0 && cycle <= 1 ) || Math.Abs( cycle - Cycle( s ) ) < 0.001 ) return;
		s.SeqCycle0 = cycle;
		s.SeqStart = GmcApi.State.Now;
		ToGraph( s );
		s.GraphDirty = s.Graph;
	}

	/// <summary>Once a frame: the sequence, speed and place Lua settled on, for the machine that shows it.</summary>
	static void SendGraph( GmcSwepInst s )
	{
		if ( !s.GraphDirty ) return;
		s.GraphDirty = false;
		if ( RemoteHeld( s ) ) s.Swep.NetGraph( s.SeqName, (float)Cycle( s ), (float)s.SeqRate, (float)s.SeqDuration );
		else GmcLooks.PlayGraph( s.Swep, s.SeqName, (float)Cycle( s ), (float)s.SeqRate, (float)s.SeqDuration );
	}

	public static void Disabled( LuaSwep w )
	{
		if ( !State.Insts.TryGetValue( w.GameObject.Id, out var inst ) || inst.Ent is null ) return;
		if ( inst.Deployed )
		{
			inst.Deployed = false;
			GmcClient.Call( inst, "Holster" );
			GmcWeapons.CallSwep( inst, "Holster", null );
			GmcSight.Reset( inst );
		}
	}

	/// <summary>Input for the active weapon: GMod's +attack / +attack2 / reload rules.</summary>
	public static void Control( GmcSwepInst inst )
	{
		if ( inst?.Ent is null ) return;      // its Lua class is gone
		double now = GmcApi.State.Now;
		var fields = inst.Ent.Fields;
		var p = fields.RawGetStr( "Primary" ) as LuaTable;
		var q = fields.RawGetStr( "Secondary" ) as LuaTable;
		bool auto1 = p is not null && LuaOps.Truthy( p.RawGetStr( "Automatic" ) );
		bool auto2 = q is not null && LuaOps.Truthy( q.RawGetStr( "Automatic" ) );
		var holder = inst.Swep.Owner;
		bool down1 = GmcInput.Down( holder, "attack1" ) || State.ForceAttack1, down2 = GmcInput.Down( holder, "attack2" ) || State.ForceAttack2;
		if ( down1 ) inst.DownSeen++;
		if ( GmcInput.Pressed( holder, "attack1" ) ) inst.PressedSeen++;

		// GMod's rules: while the button is held and the weapon is ready, an automatic weapon fires every
		// time it is ready; a semi-automatic one fires once per press (as soon as it is ready, so a press
		// during the cooldown is not lost). Our own latch, not Input.Pressed, decides "once per press".
		if ( !down1 ) inst.Latched1 = false;
		if ( !down2 ) inst.Latched2 = false;
		if ( down1 && ( auto1 || !inst.Latched1 ) && now >= inst.Next1 )
		{
			inst.Latched1 = true;
			inst.PrimaryCalls++;
			GmcClient.Call( inst, "PrimaryAttack" );      // its shots and ammo are left to the server's run
			GmcWeapons.CallSwep( inst, "PrimaryAttack", null );
		}
		if ( down2 && ( auto2 || !inst.Latched2 ) && now >= inst.Next2 )
		{
			inst.Latched2 = true;
			GmcClient.Call( inst, "SecondaryAttack" );
			GmcWeapons.CallSwep( inst, "SecondaryAttack", null );
		}
		// GMod calls SWEP:Reload every tick while the reload key is held.
		if ( GmcInput.Down( holder, "Reload" ) )
		{
			GmcClient.Call( inst, "Reload" );
			GmcWeapons.CallSwep( inst, "Reload", null );
		}
	}


	// ---- models ----------------------------------------------------------------------------

	/// <summary>GMod models come from the GMod mount: "models/x.mdl" is "mount://gmod/models/x.mdl.vmdl".</summary>
	public static string MountPath( string luaPath )
	{
		if ( luaPath is null || luaPath == "" ) return null;
		return "mount://gmod/" + luaPath.Replace( "\\", "/" ).ToLowerInvariant() + ".vmdl";
	}

	/// <summary>
	/// A GMod model from the mount, or null while it is still loading (or missing). Loads start on the
	/// first request; a missing model is remembered so it isn't requested every frame.
	/// </summary>
	public static Model GetModel( string luaPath )
	{
		var path = MountPath( luaPath );
		if ( path is null ) return null;
		if ( State.Models.TryGetValue( path, out var have ) ) return have;
		// Not loaded yet (the mount may still be starting): retry a few times, spaced out, then give up.
		State.ModelTries.TryGetValue( path, out var tries );
		State.ModelNext.TryGetValue( path, out var next );
		if ( Time.Now < next && next - Time.Now < 20f ) return null;      // (a far-off time is left from an earlier play session)
		State.ModelTries[path] = tries + 1;
		State.ModelNext[path] = Time.Now + ( tries < 5 ? 1.5f : 15f );    // probably missing: look again now and then
		var m = Model.Load( path );
		if ( m is null || m.IsError ) return null;
		State.Models[path] = m;
		foreach ( var part in m.Materials ) BlankMissing( part );
		return m;
	}

	/// <summary>
	/// An unlit material without a $basetexture (scope glass that only reflects) is as good as invisible in Source; the mount
	/// shows its "missing texture" squares. The material is the mount's own, shared by all models that use it.
	/// </summary>
	static void BlankMissing( Material m )
	{
		if ( m is not null && m.ShaderName.EndsWith( "unlitgeneric.shader" ) && m.GetTexture( "g_tColor" ) is null ) m.Set( "g_tColor", Clear() );
	}

	/// <summary>Black with alpha 0: nothing in both blend modes (Texture.Transparent is white, which additive materials add).</summary>
	static Texture Clear() => Texture.Create( 1, 1 ).WithData( new byte[] { 0, 0, 0, 0 } ).Finish();

	/// <summary>True once a model has been asked for several times without success.</summary>
	public static bool Missing( string luaPath )
	{
		var path = MountPath( luaPath );
		return path is null || ( !State.Models.ContainsKey( path ) && State.ModelTries.TryGetValue( path, out var tries ) && tries >= 5 );
	}

	/// <summary>Is this weapon in the hands of a player on another machine?</summary>
	public static bool RemoteHeld( GmcSwepInst inst )
	{
		var p = inst.Swep is not null && inst.Swep.IsValid() ? inst.Swep.Owner : null;
		return p is not null && p.IsValid() && p.IsProxy;
	}

	/// <summary>Plays a view-model clip or activity where the view model is: here, or on the guest's machine.</summary>
	public static void PlayView( GmcSwepInst inst, string clip, string act )
	{
		if ( RemoteHeld( inst ) ) inst.Swep.NetView( clip ?? "", act ?? "" );
		else GmcLooks.Play( inst.Swep, clip, act );
	}

	/// <summary>Kicks this machine's camera; the aim doesn't move (ply:ViewPunch).</summary>
	public static void Punch( Angles by ) => Game.ActiveScene?.Camera?.AddPunch( by, 1f, 0.35f );

	/// <summary>
	/// SWEP:SendWeaponAnim( ACT_VM_* ): play the matching view-model animation. Returns the length of the sequence it chose,
	/// 0 when the model's table doesn't have one. The length is right also while no view model is showing (its first frame).
	/// </summary>
	public static double PlayActivity( GmcSwepInst inst, int act )
	{
		var names = State.ActNames;
		if ( names.Count == 0 )
		{
			var g = inst.Env.G;
			for ( int pos = g.NextPosition( -1 ); pos >= 0; pos = g.NextPosition( pos ) )
				if ( g.KeyAt( pos ) is string k && k.StartsWith( "ACT_" ) && g.ValueAt( pos ) is double d ) names[(int)d] = k;
		}
		Started( inst );
		if ( !names.TryGetValue( act, out var name ) ) { inst.SeqDuration = 1; return 0; }
		if ( State.LogAnims && State.AnimLog.Count < 400 ) State.AnimLog.Add( name );

		// GMod picks a sequence of the model that has this activity; the packager wrote that table ('Q' lines).
		var acts = GmcSound.VmActs( VmKey( inst ) );
		List<string> seqs = null;
		if ( acts is not null ) acts.ByAct.TryGetValue( name, out seqs );
		string pick = null;
		if ( seqs is not null && seqs.Count > 0 ) pick = seqs[seqs.Count == 1 ? 0 : Game.Random.Int( 0, seqs.Count - 1 )];
		inst.SeqName = pick ?? name.ToLowerInvariant();
		double length = pick is not null && acts.Durations.TryGetValue( pick, out var dur ) ? dur : 0;
		inst.SeqDuration = length > 0 ? length : 1;
		inst.SeqActivity = act;
		Gesture( inst, name );

		if ( inst.Graph )
		{
			if ( pick is not null ) { inst.ByName = true; inst.GraphDirty = true; return length; }
			inst.Graph = false; inst.GraphDirty = false;       // only the mount has something for this one
		}
		if ( name == "ACT_VM_IDLE" )
		{
			// The mount returns to idle by itself after its own clips; after a clip we played by name, play idle by name too.
			if ( inst.ByName && pick is not null ) PlayView( inst, pick, null );
			inst.ByName = false;
			return length;
		}
		// The model's table has the exact sequence, so it plays by name. The mount's methods only guess one: they play the plain
		// clip for a silenced, scoped or last-round activity, add a pump of their own after a shot, and hold the last frame of a
		// reload until told it is over. Only a shell-by-shell reload is theirs, because that hold is what joins the inserts.
		bool shells = name.Contains( "RELOAD_START" ) || name.Contains( "RELOAD_FINISH" ) || name.Contains( "RELOAD_END" )
			|| inst.ShellReload && name.Contains( "RELOAD" );
		if ( name.Contains( "RELOAD_START" ) ) inst.ShellReload = true;
		else if ( !shells || !name.EndsWith( "RELOAD" ) ) inst.ShellReload = false;
		inst.MountReload = false;
		if ( pick is not null && !shells )
		{
			PlayView( inst, pick, name );
			inst.ByName = true;
			return length;
		}
		inst.ByName = false;
		inst.MountReload = !shells && name.Contains( "RELOAD" );
		PlayView( inst, null, name );
		return length;
	}

	/// <summary>What the others see the holder's body do for a view-model activity.</summary>
	static void Gesture( GmcSwepInst inst, string name )
	{
		if ( inst.Swep is null || !inst.Swep.IsValid() || OwnerMissing( inst ) ) return;
		if ( name.Contains( "RELOAD" ) && !name.Contains( "FINISH" ) && !name.Contains( "END" ) ) Body( inst, "b_reload" );
		else if ( name.Contains( "ATTACK" ) || name.Contains( "HIT" ) || name.Contains( "MISS" ) || name.Contains( "SWING" ) || name.Contains( "THROW" ) ) Body( inst, "b_attack" );
	}

	/// <summary>A gesture of the holder's body, once: addons ask for it both through the view-model activity and ply:SetAnimation().</summary>
	public static void Body( GmcSwepInst inst, string trigger )
	{
		double now = GmcApi.State.Now;
		if ( inst.BodyLast == trigger && now >= inst.BodyAt && now - inst.BodyAt < 0.03 ) return;
		inst.BodyLast = trigger;
		inst.BodyAt = now;
		inst.Swep.NetBody( trigger );
	}

	static bool OwnerMissing( GmcSwepInst inst ) => GmcWeapons.OwnerGo( inst ) is null;

	/// <summary>The mount's own animation methods for an activity; false when it has none. Plays it when play is true.</summary>
	public static bool MountActivity( GmcLook look, Source1.ViewModel vm, string name, bool play )
	{
		if ( name.Contains( "DRYFIRE" ) ) { if ( play ) vm.OnDryFire(); return true; }
		if ( name.Contains( "ATTACH_SILENCER" ) ) { if ( play ) vm.OnSilencer( !name.Contains( "DETACH" ) ); return true; }
		if ( name.Contains( "RELOAD_FINISH" ) || name.Contains( "RELOAD_END" ) ) { if ( play ) { look.ShellReload = false; vm.OnReloadFinish(); } return true; }
		if ( name.Contains( "RELOAD_START" ) ) { if ( play ) { look.ShellReload = true; vm.OnReloadStart(); } return true; }
		if ( name.Contains( "RELOAD" ) )
		{
			// Inside a shell-by-shell reload (RELOAD_START ... RELOAD_FINISH) each ACT_VM_RELOAD is one insert.
			if ( play ) { if ( look.ShellReload ) vm.OnIncrementalReload(); else vm.OnReloadStart(); }
			return true;
		}
		if ( name.Contains( "UNDEPLOY" ) || name.Contains( "HOLSTER" ) || name.Contains( "IDLE" ) ) return play;
		if ( name.Contains( "DRAW" ) || name.Contains( "DEPLOY" ) ) { if ( play ) { look.ShellReload = false; vm.OnDeploy(); } return true; }
		if ( name.Contains( "PULLPIN" ) || name.Contains( "PULLBACK" ) || name.Contains( "HAULBACK" ) ) { if ( play ) vm.OnSecondaryWindup(); return true; }
		if ( name.Contains( "THROW" ) ) { if ( play ) vm.OnThrow( null ); return true; }
		if ( name.Contains( "SECONDARYATTACK" ) ) { if ( play ) vm.OnAlternateAttack( true ); return true; }
		if ( name.Contains( "ATTACK" ) || name.Contains( "HIT" ) || name.Contains( "MISS" ) || name.Contains( "SWING" ) || name.Contains( "RECOIL" )
			|| name.Contains( "SHOOT" ) || name.Contains( "FIRE" ) ) { if ( play ) vm.OnAttack(); return true; }
		return false;
	}

	/// <summary>The lower-case path of the weapon's view model ("models/weapons/v_x.mdl"), the key of the packager's tables.</summary>
	public static string VmKey( GmcSwepInst inst )
	{
		if ( inst.VmModelKey is null )
			inst.VmModelKey = LuaOps.ToStringRaw( inst.Ent.Fields.RawGetStr( "ViewModel" ) ).Replace( '\\', '/' ).ToLowerInvariant();
		return inst.VmModelKey;
	}

	// ---- giving weapons --------------------------------------------------------------------

	/// <summary>player:Give( class ) and the spawn menu both end up here (host).</summary>
	public static bool Give( Player player, string luaClass )
	{
		if ( player is null || !Networking.IsHost ) return false;
		var inv = player.GetComponent<PlayerInventory>();
		if ( inv is null ) return false;
		// Classes past the numbered prefabs share lua_swep.prefab: LuaSwep.OnAdding keeps one weapon per Lua class.
		var prefabPath = State.PrefabIndex.TryGetValue( luaClass, out var pi ) ? "gmodcompat/weapons/lua_swep_" + pi.ToString( "D3" ) + ".prefab" : PrefabPath;
		var before = new HashSet<Guid>();
		foreach ( var sw in player.GetComponentsInChildren<LuaSwep>( true ) ) before.Add( sw.GameObject.Id );
		State.PendingClass = luaClass;
		bool ok;
		try { ok = inv.Pickup( prefabPath, true ); }
		finally { State.PendingClass = null; }
		if ( !ok ) return false;
		foreach ( var sw in player.GetComponentsInChildren<LuaSwep>( true ) )
			if ( !before.Contains( sw.GameObject.Id ) ) { sw.LuaClass = luaClass; sw.ApplyTitle(); }
		return true;
	}

	/// <summary>A weapon's PrintName: the slot realm's, else the client's (many addons set it only there), else the class.</summary>
	static string TitleOf( LuaTable all, LuaTable clientAll, string cls )
	{
		var name = ( all.RawGetStr( cls ) as LuaTable )?.RawGetStr( "PrintName" );
		if ( name is null || LuaOps.ToStringRaw( name ).Trim() == "" ) name = ( clientAll?.RawGetStr( cls ) as LuaTable )?.RawGetStr( "PrintName" );
		var title = name is null ? "" : LuaOps.ToStringRaw( name ).Trim();
		return title == "" ? cls : title;
	}

	// ---- the spawn menu --------------------------------------------------------------------

	/// <summary>How many weapon slot files there are.</summary>
	public static readonly int Slots = 800;

	public static string SlotPath( int i ) => "gmodcompat/slots/weapon_" + i.ToString( "D3" ) + ".sent";

	/// <summary>
	/// The host's half of the weapon slots: one row per registered, spawnable weapon (sorted by class name), with
	/// everything a machine without the Lua needs to show it. Also names every class and gives it a prefab.
	/// </summary>
	public static void MenuRows( LuaEnv env, System.Text.StringBuilder into )
	{
		State.Titles.Clear();
		State.PrefabIndex.Clear();
		State.AllClasses.Clear();
		var list = ( env.GetGlobal( "list" ) as LuaTable )?.RawGetStr( "Get" );
		var all = list is null ? null : LuaOps.Call1( list, "Weapon" ) as LuaTable;
		if ( all is null ) return;

		// A prefab file per registered weapon class (spawnable or not), in sorted order.
		var every = new List<string>();
		int pos = -1;
		while ( ( pos = all.NextPosition( pos ) ) >= 0 ) every.Add( LuaOps.ToStringRaw( all.KeyAt( pos ) ) );
		every.Sort( string.CompareOrdinal );
		for ( int i = 0; i < every.Count && i < 128; i++ ) State.PrefabIndex[every[i]] = i;
		State.AllClasses.AddRange( every );

		var clientList = ( GmcState.Box.ClientEnv?.GetGlobal( "list" ) as LuaTable )?.RawGetStr( "Get" );
		var clientAll = clientList is null ? null : LuaOps.Call1( clientList, "Weapon" ) as LuaTable;
		var get = ( env.GetGlobal( "weapons" ) as LuaTable )?.RawGetStr( "Get" );
		var folders = GmcSpawnMenu.Folders();
		var icons = GmcSpawnMenu.IconList( GmcState.Box );
		int n = 0;
		foreach ( var cls in every )
		{
			State.Titles[cls] = TitleOf( all, clientAll, cls );
			var entry = all.RawGetStr( cls ) as LuaTable;
			if ( entry is null || !LuaOps.Truthy( entry.RawGetStr( "Spawnable" ) ) || ++n > Slots ) continue;   // slots 000-099 point at numbered prefabs, the others at lua_swep.prefab (OnSpawn gives the class either way)
			var swep = get is null ? null : LuaOps.Call1( get, cls ) as LuaTable;
			icons.TryGetValue( cls.ToLowerInvariant(), out var icon );
			GmcMenu.Row( into, "W", cls, State.Titles[cls], GmcSpawnMenu.FolderOf( folders, cls ),
				GmcSpawnMenu.Str( swep, "IconOverride" ), icon ?? "", GmcSpawnMenu.Str( swep, "WorldModel" ) );
		}
		if ( n > Slots ) GmcState.Box.Errors.Add( n + " weapons, but the spawn menu has " + Slots + " places: " + ( n - Slots ) + " are left out" );
	}

	/// <summary>Fills the pre-made slot resources from the rows (class, title, folder, icon override, icon, world model).</summary>
	public static void FillSlots( List<string[]> rows )
	{
		State.ClassBySlot.Clear();
		var known = GmcState.Box.MenuRows;
		known.Clear();
		for ( int i = 0; i < rows.Count && i < Slots; i++ )
		{
			var path = SlotPath( i );
			var slot = GameResource.Load<ScriptedEntity>( path );
			if ( slot is null ) continue;
			slot.Title = rows[i][2];
			// The empty level keeps Sandbox from also listing the folder under its mounted games (see GmcSpawnMenu).
			slot.Category = "Weapon//" + rows[i][3];
			slot.RequiredMount = null;      // GmcSpawnMenu.SetIcons fills these in
			slot.PreviewIcon = null;
			slot.PreviewModel = null;
			slot.Developer = false;
			State.ClassBySlot[path] = rows[i][1];
			known[path] = rows[i];
			if ( !Networking.IsHost ) State.Titles[rows[i][1]] = rows[i][2];
		}
		// Slots a bigger earlier run filled must not stay behind in an addon's folder.
		for ( int i = rows.Count; i < Slots; i++ )
		{
			var slot = GameResource.Load<ScriptedEntity>( SlotPath( i ) );
			if ( slot is null || slot.Developer ) continue;
			slot.Title = "(unused GMod slot)";
			slot.Category = "Weapon/GMod";
			slot.RequiredMount = null;
			slot.PreviewIcon = null;
			slot.PreviewModel = null;
			slot.Developer = true;
		}
	}
}

/// <summary>
/// What the spawn menu offers, as text: tab-separated rows, W (weapon) and E (scripted entity). The host builds it
/// from its Lua state and sends it to the guests as a script; every machine fills its own slots from it.
/// </summary>
public static class GmcMenu
{
	public static string Build( GmcBox box )
	{
		var text = new System.Text.StringBuilder();
		GmcSwep.MenuRows( box.ServerEnv, text );
		GmcEnts.MenuRows( box.ServerEnv, text );
		return text.ToString();
	}

	public static void Row( System.Text.StringBuilder into, string kind, string a, string b, string c, string d = "", string e = "", string f = "" )
	{
		into.Append( kind );
		foreach ( var cell in new[] { a, b, c, d, e, f } ) { into.Append( '\t' ); into.Append( cell.Replace( '\t', ' ' ).Replace( '\n', ' ' ).Replace( '\r', ' ' ) ); }
		into.Append( '\n' );
	}

	/// <summary>Every frame, on every machine: fills the slots when the rows are new, and keeps the menu's folders and icons up.</summary>
	public static void Update( GmcBox box )
	{
		if ( box.MenuText is not null && box.MenuText != box.MenuApplied ) Apply( box );
		GmcSpawnMenu.Update( box );
	}

	static void Apply( GmcBox box )
	{
		box.MenuApplied = box.MenuText;
		var weapons = new List<string[]>();
		var ents = new List<string[]>();
		foreach ( var line in box.MenuText.Split( '\n' ) )
		{
			var row = line.Split( '\t' );
			if ( row.Length != 7 ) continue;
			if ( row[0] == "W" ) weapons.Add( row ); else if ( row[0] == "E" ) ents.Add( row );
		}
		GmcSpawnMenu.Clear( box );
		GmcSwep.FillSlots( weapons );
		GmcEnts.FillSlots( ents );
		box.IconsPending = true;
		box.Log.Add( "spawn menu: " + GmcWeapons.State.ClassBySlot.Count + " weapon slot(s), " + GmcEnts.State.ClassBySlot.Count + " entity slot(s)" );
	}
}

/// <summary>
/// One folder per addon in the spawn menu's Weapons tab: a "GMod addons" section in the page's sidebar, added
/// from outside through its public AddHeader/AddOption. (Sandbox's own per-category folders are only for
/// entities with a RequiredMount, and would show the GMod mount's physgun in every one of them. The slots
/// need a RequiredMount for their icons, so their category is "Weapon//NAME": an empty name makes no folder.)
/// </summary>
public static class GmcSpawnMenu
{
	/// <summary>Addon id -> folder name: the Workshop title, with the id added where two addons share a title.</summary>
	public static Dictionary<string, string> Folders()
	{
		var folders = new Dictionary<string, string>();
		var used = new HashSet<string>();
		var titles = GmcState.Box.AddonTitles;
		foreach ( var id in titles.Keys.OrderBy( k => k ).ToList() )
		{
			var name = id == "gmod" ? "Garry's Mod" : ShortTitle( titles, id ).Replace( "/", " " ).Trim();
			if ( name == "" ) name = id;
			if ( !used.Add( name.ToLowerInvariant() ) ) { name += " (" + id + ")"; used.Add( name.ToLowerInvariant() ); }
			folders[id] = name;
		}
		return folders;
	}

	/// <summary>
	/// The sidebar shows about 15 letters of a name. In a series ("Some Long Game: Pistols", "Some Long Game: Rifles") those
	/// are all the same, so the shared words go to the end: "Pistols (Some Long Game)".
	/// </summary>
	static string ShortTitle( Dictionary<string, string> titles, string id )
	{
		var title = titles[id];
		int shared = 0;
		foreach ( var other in titles.Keys ) if ( other != id ) shared = Math.Max( shared, SharedWords( title, titles[other] ) );
		if ( shared < 12 ) return title;
		var rest = title.Substring( shared ).Trim();
		return rest == "" ? title : rest + " (" + title.Substring( 0, shared ).Trim().TrimEnd( ':', '-', '|' ).Trim() + ")";
	}

	/// <summary>How many letters of whole words two titles begin with alike.</summary>
	static int SharedWords( string a, string b )
	{
		int words = 0;
		for ( int i = 0; i < a.Length && i < b.Length && a[i] == b[i]; i++ ) if ( a[i] == ' ' ) words = i + 1;
		return words;
	}

	public static string FolderOf( Dictionary<string, string> folders, string luaClass )
	{
		if ( GmcState.Box.WeaponAddon.TryGetValue( luaClass.ToLowerInvariant(), out var id ) && folders.TryGetValue( id, out var name ) ) return name;
		return "Garry's Mod";
	}

	/// <summary>Takes the section out again (the loader is starting over).</summary>
	public static void Clear( GmcBox box )
	{
		if ( box.MenuPage is not null && box.MenuPage.IsValid && box.MenuHeader is not null ) box.MenuPage.RemoveOption( box.MenuHeader );
		box.MenuPage = null;
		box.MenuHeader = null;
		box.MenuNext = 0;
	}

	/// <summary>Twice a second: adds the section when the page exists, and again whenever the page has rebuilt its sidebar.</summary>
	public static void Update( GmcBox box )
	{
		if ( Time.Now < box.MenuNext && box.MenuNext - Time.Now < 1.0 ) return;
		box.MenuNext = Time.Now + 0.5;
		if ( box.IconsPending ) SetIcons( box );
		if ( GmcWeapons.State.ClassBySlot.Count == 0 ) return;
		if ( box.MenuPage is null || !box.MenuPage.IsValid )
		{
			box.MenuHeader = null;
			box.MenuPage = FindPage();
			if ( box.MenuPage is null ) return;
		}
		var roots = Roots( box.MenuPage );
		if ( roots is null || roots.Count == 0 ) return;      // the page hasn't filled its sidebar yet
		if ( box.MenuHeader is not null && roots.Contains( box.MenuHeader ) ) return;
		AddFolders( box, roots );
	}

	/// <summary>
	/// Every slot's icon, once the GMod mount is indexed: the addon's own GMod spawn icon, or else a picture of
	/// the weapon's world model. Weapons with neither keep the prefab's icon.
	/// </summary>
	static void SetIcons( GmcBox box )
	{
		var mount = Sandbox.Mounting.Directory.Get( "gmod" );
		if ( mount is null || !mount.IsInstalled ) { box.IconsPending = false; box.IconReport = "no GMod mount"; return; }
		if ( !mount.IsMounted ) return;
		if ( !mount.IsIndexed ) { var prepare = mount.PrepareAsync(); return; }

		var iconPrefab = GameResource.Load<PrefabFile>( "gmodcompat/weapons/lua_swep_icon.prefab" );
		int icons = 0, models = 0;
		var none = "";
		foreach ( var path in GmcWeapons.State.ClassBySlot.Keys.ToList() )
		{
			var cls = GmcWeapons.State.ClassBySlot[path];
			var slot = GameResource.Load<ScriptedEntity>( path );
			if ( slot is null ) continue;
			if ( !box.MenuRows.TryGetValue( path, out var row ) ) continue;

			var icon = FindIcon( mount, cls.ToLowerInvariant(), row[4], row[5] );
			if ( icon is not null )
			{
				slot.PreviewIcon = icon;
				slot.RequiredMount = "gmod";
				icons++;
				continue;
			}
			var model = row[6];
			if ( model != "" && mount.GetByPath( "mount://gmod/" + model + ".vmdl" ) is not null )
			{
				slot.PreviewModel = model;
				if ( iconPrefab is not null ) slot.Prefab = iconPrefab;   // no model of its own, so the preview model is drawn
				slot.RequiredMount = "gmod";
				models++;
				continue;
			}
			none += " " + cls;
		}
		ThumbnailLoader.Clear();     // it remembers pictures by slot, also from an earlier run
		box.IconReport = "icons=" + icons + " models=" + models + " none:" + none;
		box.IconsPending = false;    // last, so a pass that was cut short is done again
	}

	/// <summary>Class -> icon texture from the packager's icons.txt files (the addons' icon materials; host only).</summary>
	public static Dictionary<string, string> IconList( GmcBox box )
	{
		var map = new Dictionary<string, string>();
		foreach ( var id in box.AddonTitles.Keys )
		{
			var path = "gmodcompat/addons/" + id + "/icons.txt";
			if ( !FileSystem.Data.FileExists( path ) ) continue;
			foreach ( var row in FileSystem.Data.ReadAllText( path ).Split( '\n' ) )
			{
				var p = row.Split( '\t' );
				if ( p.Length == 2 ) map[p[0]] = p[1].Trim();
			}
		}
		return map;
	}

	public static string Str( LuaTable t, string key )
	{
		return t?.RawGetStr( key ) is string s ? s.Replace( '\\', '/' ).ToLowerInvariant() : "";
	}

	/// <summary>Where GMod's own spawn menu looks: materials/entities/CLASS.png, then the older vgui/entities/CLASS.</summary>
	static string FindIcon( Sandbox.Mounting.BaseGameMount mount, string cls, string custom, string listed )
	{
		var tries = new List<string>();
		if ( custom != "" )
		{
			if ( !custom.StartsWith( "materials/" ) ) custom = "materials/" + custom;
			tries.Add( custom.EndsWith( ".vmt" ) ? custom.Substring( 0, custom.Length - 4 ) + ".vtf" : custom );
			tries.Add( custom + ".vtf" );
		}
		tries.Add( "materials/entities/" + cls + ".png" );
		if ( listed != "" ) tries.Add( listed );
		tries.Add( "materials/vgui/entities/" + cls + ".vtf" );
		tries.Add( "materials/entities/" + cls + ".vtf" );
		foreach ( var t in tries )
			if ( mount.GetByPath( "mount://gmod/" + t + ".vtex" ) is not null ) return t;
		return null;
	}

	static WeaponsPage FindPage()
	{
		var host = Game.ActiveScene.Get<SpawnMenuHost>();
		if ( host is null || host.Panel is null ) return null;
		foreach ( var p in host.Panel.Descendants )
			if ( p is WeaponsPage page ) return page;
		return null;
	}

	/// <summary>The sidebar's own list of top level entries (the tree notices changes to it).</summary>
	static List<BaseSpawnMenu.SpawnMenuOption> Roots( WeaponsPage page )
	{
		foreach ( var p in page.Descendants )
			if ( p is TreeView<BaseSpawnMenu.SpawnMenuOption> tree ) return tree.Roots as List<BaseSpawnMenu.SpawnMenuOption>;
		return null;
	}

	static void AddFolders( GmcBox box, List<BaseSpawnMenu.SpawnMenuOption> roots )
	{
		var names = new HashSet<string>();
		foreach ( var path in GmcWeapons.State.ClassBySlot.Keys )
		{
			var slot = GameResource.Load<ScriptedEntity>( path );
			if ( slot is not null ) names.Add( slot.Category.Substring( 8 ) );   // after "Weapon//"
		}

		var page = box.MenuPage;
		var header = page.AddHeader( "GMod addons" );
		foreach ( var name in names.OrderBy( n => n.ToLowerInvariant() ).ToList() )
		{
			var category = "Weapon//" + name;
			var option = page.AddOption( "folder", name, () => new EntityListLocal { Category = category, Where = e => SpawnMenuCategory.Matches( e.Category, "Weapon", true ) } );
			option.Key = "gmodaddon:" + name;
			option.Tokenize = false;
		}

		// Above the other sections (mounted games, other addons' own).
		int at = 0;
		while ( at < roots.Count && roots[at].PanelCreator is not null ) at++;
		if ( roots.Remove( header ) ) roots.Insert( Math.Min( at, roots.Count ), header );
		box.MenuHeader = header;
	}
}



/// <summary>
/// How a Lua weapon looks on this machine. The host copies what matters from the Lua table into LuaSwep's synced
/// properties; every machine fills the models the engine spawned (LuaSwep's view and world model prefabs) from those,
/// so nothing here needs Lua. The engine creates, places and destroys the models, as for Sandbox's own weapons.
/// </summary>
public static class GmcLooks
{
	static readonly GmcSwepState State = GmcWeapons.State;

	public static GmcLook Of( LuaSwep w )
	{
		if ( State.Looks.TryGetValue( w.GameObject.Id, out var look ) ) return look;
		look = new GmcLook();
		State.Looks[w.GameObject.Id] = look;
		return look;
	}

	/// <summary>Host: copies the look of the Lua weapon into the synced properties (Lua may change it at any time).</summary>
	public static void Publish( LuaSwep w, GmcSwepInst inst )
	{
		var f = inst.Ent.Fields;
		var world = Str( f, "WorldModel" );
		var view = Str( f, "ViewModel" );
		if ( w.LookWorld != world ) w.LookWorld = world;
		if ( w.LookView != view ) w.LookView = view;
		if ( w.LookHold != inst.HoldType ) w.LookHold = inst.HoldType;
		var c = inst.Client?.Fields ?? f;      // many weapons set these two in an "if CLIENT" block
		bool flip = LuaOps.Truthy( c.RawGetStr( "ViewModelFlip" ) );
		if ( w.LookFlip != flip ) w.LookFlip = flip;
		float fov = LuaOps.ToNumberObj( c.RawGetStr( "ViewModelFOV" ) ) is double d && d > 0 ? (float)d : 62f;
		if ( w.LookFov != fov ) w.LookFov = fov;
		bool hands = LuaOps.Truthy( f.RawGetStr( "UseHands" ) );
		if ( w.LookHands != hands ) w.LookHands = hands;
		if ( w.LookSkin != inst.Skin ) w.LookSkin = inst.Skin;
		if ( w.LookViewSkin != inst.VmSkin ) w.LookViewSkin = inst.VmSkin;
		if ( w.LookViewBody != inst.VmBody ) w.LookViewBody = inst.VmBody;
		if ( w.LookViewBody2 != inst.VmBody2 ) w.LookViewBody2 = inst.VmBody2;
		var title = State.Titles.TryGetValue( inst.ClassName, out var t ) ? t : inst.ClassName;
		if ( w.LookTitle != title ) w.LookTitle = title;
	}

	static string Str( LuaTable t, string key ) => t.RawGetStr( key ) is string s ? s : "";

	/// <summary>Every frame, on every machine.</summary>
	public static void Update( LuaSwep w )
	{
		if ( w.LuaClass is null || w.LuaClass == "" ) return;
		if ( !State.MountAsked ) { State.MountAsked = true; var mounting = Sandbox.Mounting.Directory.Mount( "gmod" ); }
		var look = Of( w );
		if ( w.LookTitle != "" && w.DisplayName != w.LookTitle ) w.DisplayName = w.LookTitle;
		Hold( w );
		Dropped( w, look );
		World( w, look );
		Ease( w, look );
		View( w, look );
	}

	// ---- pose ------------------------------------------------------------------------------

	/// <summary>GMod's hold types as Sandbox's (WeaponHolds).</summary>
	public static string HoldOf( string gmod )
	{
		switch ( ( gmod ?? "" ).ToLowerInvariant() )
		{
			case "pistol": return "pistol";
			case "revolver": return "pistol_two_handed";
			case "duel": return "dual_pistols";
			case "smg": return "smg";
			case "ar2": case "crossbow": return "rifle";
			case "shotgun": return "shotgun";
			case "rpg": return "shoulder";
			case "melee": return "melee";
			case "melee2": return "melee_two_handed";
			case "knife": return "knife";
			case "fist": return "fists";
			case "grenade": return "throwable";
			case "slam": case "camera": case "magic": return "item";
			case "physgun": return "tool";
			case "normal": case "passive": return "none";
		}
		return "pistol_two_handed";
	}

	static void Hold( LuaSwep w )
	{
		var hold = HoldOf( w.LookHold );
		if ( w.HoldType == hold ) return;
		w.HoldType = hold;
		w.Handedness = hold == "melee" || hold == "knife" || hold == "throwable" || hold == "item"
			? BaseCombatWeapon.WeaponHandedness.Right : BaseCombatWeapon.WeaponHandedness.Both;
	}

	// ---- world model -----------------------------------------------------------------------

	/// <summary>The model lying in the world when the weapon is dropped, and its collision.</summary>
	static void Dropped( LuaSwep w, GmcLook look )
	{
		if ( look.DropPath != w.LookWorld )
		{
			var model = GmcSwep.GetModel( w.LookWorld );
			if ( model is null ) return;
			look.DropPath = w.LookWorld;
			look.DropSkin = -1;
			if ( w.DroppedGameObject.IsValid() )
				foreach ( var r in w.DroppedGameObject.GetComponentsInChildren<SkinnedModelRenderer>( true ) ) r.Model = model;
			foreach ( var c in w.GameObject.GetComponents<ModelCollider>( true ) ) c.Model = model;
		}
		if ( look.DropSkin == w.LookSkin || !w.DroppedGameObject.IsValid() ) return;
		look.DropSkin = w.LookSkin;
		foreach ( var r in w.DroppedGameObject.GetComponentsInChildren<SkinnedModelRenderer>( true ) ) GmcWeapons.ApplySkin( r, w.LookSkin );
	}

	/// <summary>
	/// Where a Source weapon model goes in the citizen's hand. Source attaches a weapon by its ValveBiped.Bip01_R_Hand
	/// bone; the numbers are where that bone sits relative to hold_R for the s&amp;box mount's own HL2 weapons (measured).
	/// </summary>
	public static Transform InHand( Model model )
	{
		for ( int i = 0; i < model.BoneCount; i++ )
		{
			if ( !string.Equals( model.GetBoneName( i ), "ValveBiped.Bip01_R_Hand", GmcK.NoCase ) ) continue;
			var hand = new Transform( new Vector3( -4.1727f, 0.5011f, -1.2026f ), Rotation.FromRoll( 180f ) );
			return hand.ToWorld( GmcCalls.Within( model.GetBoneTransform( i ), new Transform( Vector3.Zero, Rotation.Identity ) ) );
		}
		return new Transform( Vector3.Zero, Rotation.Identity );
	}

	/// <summary>Sandbox's own gun that stands in for a model this machine doesn't have.</summary>
	static string Stock( string hold )
	{
		switch ( hold )
		{
			case "smg": return "weapons/mp5/mp5_wm.prefab";
			case "rifle": return "weapons/m4a1/m4a1_wm.prefab";
			case "shotgun": return "weapons/shotgun/shotgun_wm.prefab";
			case "shoulder": return "weapons/rpg/rpg_wm.prefab";
			case "melee": case "melee_two_handed": case "knife": return "weapons/crowbar/crowbar_wm.prefab";
			case "throwable": return "weapons/grenade/grenade_wm.prefab";
			case "pistol": case "pistol_two_handed": case "dual_pistols": return "weapons/usp/usp_wm.prefab";
		}
		return null;
	}

	/// <summary>The model in the holder's hand, seen by everyone.</summary>
	static void World( LuaSwep w, GmcLook look )
	{
		var go = w.WorldModel;
		if ( go is null || !go.IsValid() ) { look.WorldGo = null; return; }
		if ( look.WorldGo != go ) { look.WorldGo = go; look.WorldPath = null; look.WorldSkin = -1; look.StockGo = null; }
		var part = go.GetComponent<BaseWeaponModel>( true );
		var r = part?.Renderer;
		if ( r is null || !r.IsValid() ) return;
		if ( look.WorldPath != w.LookWorld )
		{
			var model = GmcSwep.GetModel( w.LookWorld );
			if ( model is null )
			{
				if ( look.StockGo is null && GmcSwep.Missing( w.LookWorld ) && Stock( HoldOf( w.LookHold ) ) is { } stock )
				{
					look.StockGo = GameObject.Clone( stock, new CloneConfig { Parent = go, StartEnabled = true, Transform = new Transform( Vector3.Zero, Rotation.Identity ) } );
					if ( look.StockGo is not null ) look.StockGo.NetworkMode = GmcK.NoNet;
					r.Model = null;               // what it showed before; asking for that again must fill it anew
					look.WorldPath = null;
				}
				return;
			}
			look.WorldPath = w.LookWorld;
			look.WorldSkin = -1;
			if ( look.StockGo is not null && look.StockGo.IsValid() ) look.StockGo.Destroy();
			look.StockGo = null;
			r.Model = model;
			r.LocalTransform = InHand( model );
		}
		if ( look.WorldSkin != w.LookSkin ) { look.WorldSkin = w.LookSkin; GmcWeapons.ApplySkin( r, w.LookSkin ); }
		Muzzle( part, r );
	}

	/// <summary>Keeps the muzzle object (flash, tracer start) on the model's muzzle attachment.</summary>
	static void Muzzle( BaseWeaponModel part, SkinnedModelRenderer r )
	{
		if ( part.MuzzleGameObject is null || !part.MuzzleGameObject.IsValid() ) return;
		var at = r.GetAttachment( "muzzle" ) ?? r.GetAttachment( "muzzle_flash" ) ?? r.GetAttachment( "1" );   // "1": the first one, the muzzle in Source models
		if ( at is not null ) part.MuzzleGameObject.WorldTransform = GmcCalls.FullSize( at.Value );
	}

	// ---- view model ------------------------------------------------------------------------

	/// <summary>SWEP.ViewModelFOV is horizontal at 4:3, Sandbox's at 16:9.</summary>
	public static float Fov( float gmod ) => MathF.Atan( MathF.Tan( gmod.Clamp( 10f, 150f ) * GmcK.PiF / 360f ) * 4f / 3f ) * 360f / GmcK.PiF;

	/// <summary>
	/// The first-person model, which the engine spawns for the holder only. Its root is Sandbox's own ViewModel component,
	/// which the engine moves with the camera (bob, sway, jumps, shake, field of view); the Source clips play on its child.
	/// </summary>
	static void View( LuaSwep w, GmcLook look )
	{
		var go = w.ViewModel;
		if ( go is null || !go.IsValid() ) { look.ViewGo = null; look.Vm = null; look.VmObject = null; return; }
		if ( look.ViewGo != go ) { look.ViewGo = go; look.ViewPath = null; look.ViewSkin = -1; look.ViewBody = 0; look.ViewBody2 = 0; look.GraphShown = null; look.Vm = null; look.VmObject = null; look.ViewFallback = false; }
		var root = go.GetComponent<ViewModel>( true );
		var r = root?.Renderer;
		if ( r is null || !r.IsValid() ) return;
		// Source narrows the view model's field of view by as many degrees as the player's.
		float fov = w.LookViewFov > 0f ? w.LookViewFov : Fov( w.LookFov - ( 75f - look.Aim ) );
		if ( root.FieldOfView != fov ) root.FieldOfView = fov;

		if ( look.ViewPath != w.LookView )
		{
			var model = GmcSwep.GetModel( w.LookView );
			if ( model is not null && model.BoneCount > 0 )
			{
				look.ViewPath = w.LookView;          // set first: a failure below must not repeat every frame
				look.ViewSkin = -1; look.ViewBody = 0; look.ViewBody2 = 0; look.GraphShown = null; look.Dressed = null;
				look.ViewFallback = false;
				look.VmObject = r.GameObject;
				try
				{
					r.Model = model;
					var vm = r.GameObject.GetComponent<Source1.ViewModel>( true );
					if ( vm is not null ) vm.Destroy();
					vm = r.GameObject.Components.Create<Source1.ViewModel>();
					vm.ReplaceHands = false;          // keep the model's own hands
					vm.Renderer = r;
					vm.MuzzleAttachment = "1";        // Source view models: attachment 1 is the muzzle
					// The mount builds the animation graph from the clips it picks itself; any other sequence played by name
					// has no node in it ("AnimGraph2 ID selector: failed to select a valid option") and the model stands
					// still. This adds every sequence with an activity, and must be set before the first update builds it.
					vm.AdditionalActivityPrefix = "ACT_";
					look.Vm = vm;
					// A model whose sequences have no activities: the mount finds nothing to play in it, not even an idle.
					if ( look.GraphClip is null && GmcSwep.NoActivities( w.LookView ) ) look.GraphClip = GmcSwep.RestClip( w.LookView );
					if ( look.GraphClip is not null ) vm.Enabled = false; else vm.OnDeploy();
					if ( look.WaitClip is not null && Time.Now - look.WaitFrom < 1f ) PlayOn( look, look.WaitClip, look.WaitAct );
					look.WaitClip = null;
				}
				catch ( Exception e )
				{
					Log.Warning( "[gmodcompat] view model for " + w.LuaClass + " failed: " + e.Message );
					look.Vm = null;
				}
			}
			else if ( !look.ViewFallback && ( model is not null || GmcSwep.Missing( w.LookView ) ) && GmcSwep.GetModel( w.LookWorld ) is { } stand )
			{
				// No usable view model: the world model stands in.
				look.ViewFallback = true;
				look.VmObject = r.GameObject;
				r.Model = stand;
				r.LocalPosition = new Vector3( 18f, -8f, -8f );
			}
		}
		if ( look.ViewSkin != w.LookViewSkin && look.Vm is not null ) { look.ViewSkin = w.LookViewSkin; GmcWeapons.ApplySkin( r, w.LookViewSkin ); }
		if ( look.ViewBody != w.LookViewBody && look.Vm is not null ) { look.ViewBody = w.LookViewBody; GmcWeapons.ApplyBody( r, w.LookViewBody ); }
		if ( look.ViewBody2 != w.LookViewBody2 && look.Vm is not null ) { look.ViewBody2 = w.LookViewBody2; GmcWeapons.ApplyBody( r, w.LookViewBody2, 8 ); }
		if ( look.GraphClip is not null && look.Vm is not null ) ShowGraph( w, look, r );
		Hands( w, look, r );
		Sights( w, look, go, root, r );
		var at = r.GetAttachment( "1" ) ?? r.GetAttachment( "muzzle" );
		if ( at is not null && root.MuzzleGameObject.IsValid() ) root.MuzzleGameObject.WorldTransform = GmcCalls.FullSize( at.Value );
	}

	const string ArmsModel = "models/weapons/c_arms_citizen.mdl";

	/// <summary>SWEP.UseHands: GMod puts the player's arms on such a view model, which has their bones but no arms.</summary>
	static void Hands( LuaSwep w, GmcLook look, SkinnedModelRenderer r )
	{
		if ( !w.LookHands || look.Vm is null )
		{
			if ( look.Hands is not null && look.Hands.IsValid() ) look.Hands.GameObject.Destroy();
			look.Hands = null;
			return;
		}
		if ( look.Hands is null || !look.Hands.IsValid() || look.Hands.GameObject.Parent != r.GameObject )
		{
			if ( look.Hands is not null && look.Hands.IsValid() ) look.Hands.GameObject.Destroy();
			look.Hands = null;
			if ( GmcSwep.GetModel( ArmsModel ) is not { } arms ) return;
			var go = new GameObject( r.GameObject, true, "gmod_hands" );
			go.NetworkMode = GmcK.NoNet;
			look.Hands = go.Components.Create<SkinnedModelRenderer>();
			look.Hands.CreateAttachments = false;
			look.Hands.Model = arms;
			look.Hands.BoneMergeTarget = r;
		}
		if ( look.Hands.RenderType != r.RenderType ) look.Hands.RenderType = r.RenderType;
		look.Hands.RenderOptions.Overlay = r.RenderOptions.Overlay;
		look.Hands.RenderOptions.Game = r.RenderOptions.Game;
	}

	/// <summary>The host's values as they are; on a guest they arrive a few times a second, so they are eased.</summary>
	static void Ease( LuaSwep w, GmcLook look )
	{
		float t = Networking.IsHost ? 1f : MathF.Min( 1f, Time.Delta * 20f );
		look.Aim = t >= 1f || MathF.Abs( look.Aim - w.LookAim ) < 0.05f ? w.LookAim : look.Aim + ( w.LookAim - look.Aim ) * t;
		look.SightPos = t >= 1f ? w.LookSightPos : Vector3.Lerp( look.SightPos, w.LookSightPos, t );
		look.SightRot = t >= 1f ? w.LookSightRot : Rotation.Slerp( look.SightRot, w.LookSightRot, t );
	}

	const string HiddenTag = "gmc_scoped";

	/// <summary>
	/// Moves the gun to where GetViewModelPosition wants it, hides it behind a scope, and steadies it. The model sits on a
	/// child of the engine's view model, whose depth (x) the engine stretches to keep the gun's size when the camera's field
	/// of view differs. The child is turned inside that stretch, so its axes are worked out stretched: turned plainly, the
	/// sights would point past the middle of the screen.
	/// </summary>
	static void Sights( LuaSwep w, GmcLook look, GameObject go, ViewModel root, SkinnedModelRenderer r )
	{
		var camera = w.Scene.Camera;
		if ( camera is not null && !camera.RenderExcludeTags.Has( HiddenTag ) ) camera.RenderExcludeTags.Add( HiddenTag );
		if ( go.Tags.Has( HiddenTag ) != w.LookHide ) go.Tags.Set( HiddenTag, w.LookHide );
		root.LookInertiaAmount = w.LookSway;
		root.MovementBob = w.LookBob > 0.3f;
		if ( look.ViewFallback || look.ViewPath is null ) return;

		var pos = look.SightPos;
		var rot = look.SightRot;
		// SWEP.ViewModelFlip: GMod mirrors left-handed (CS:S) view models, after placing them.
		if ( w.LookFlip ) { pos = new Vector3( pos.x, -pos.y, pos.z ); rot = new Rotation( -rot.x, rot.y, -rot.z, rot.w ); }
		float s = root.WorldScale.x;
		if ( s < 0.01f ) s = 1f;
		// The engine frames the gun at 60 to 120 degrees only. Zoomed in, Source's is far narrower: the depth takes the rest.
		float k = MathF.Tan( root.FieldOfView * GmcK.PiF / 360f ) / MathF.Tan( root.FieldOfView.Clamp( 60f, 120f ) * GmcK.PiF / 360f );
		float scale = s;
		look.DepthS = s; look.DepthK = k;
		s *= k;
		var forward = rot.Forward; var up = rot.Up;
		forward = new Vector3( forward.x * s, forward.y, forward.z );
		up = new Vector3( up.x * s, up.y, up.z );
		r.LocalPosition = pos.WithX( pos.x * k );
		r.LocalRotation = Rotation.LookAt( forward, up );
		r.LocalScale = new Vector3( forward.Length / scale, w.LookFlip ? -1f : 1f, 1f );
	}

	/// <summary>
	/// Puts another model where it belongs beside the view model: pos and rot are relative to the eye, as Source would draw
	/// it; the engine's stretched depth (see Sights) is applied to it like to the gun.
	/// </summary>
	public static void PlaceInView( GmcLook look, GameObject go, Vector3 pos, Rotation rot, Vector3 scale )
	{
		float d = look.DepthS * look.DepthK;
		var f = rot.Forward; var l = rot.Left; var u = rot.Up;
		f = new Vector3( f.x * d, f.y, f.z ); l = new Vector3( l.x * d, l.y, l.z ); u = new Vector3( u.x * d, u.y, u.z );
		go.LocalPosition = new Vector3( pos.x * look.DepthK, pos.y, pos.z );
		go.LocalRotation = Rotation.LookAt( f, u );
		go.LocalScale = new Vector3( f.Length / look.DepthS * scale.x, l.Length * scale.y, u.Length * scale.z );
	}

	/// <summary>For the weapon in this machine's player's hands: shows what its DrawHUD drew, and slows turning while zoomed in.</summary>
	public static void Screen( LuaSwep w, PlayerController controller, bool firstPerson )
	{
		var look = Of( w );
		if ( !Networking.IsHost && look.HudText != w.LookHud ) { look.HudText = w.LookHud; look.Hud = GmcDraw.FromText( w.LookHud ); look.HudW = 1920; look.HudH = 1080; }
		GmcDraw.Paint( firstPerson ? look.Hud : null, look.HudW, look.HudH );
		Turn( look, controller, firstPerson ? w.LookTurn : 1f );
	}

	/// <summary>Put away: nothing of it stays on the screen.</summary>
	public static void ScreenOff( LuaSwep w )
	{
		var look = Of( w );
		if ( look.Turning is null ) return;       // it never was in this machine's player's hands
		GmcDraw.Paint( null, 0, 0 );
		Turn( look, look.Turning, 1f );
		look.Turning = null;
	}

	static void Turn( GmcLook look, PlayerController controller, float by )
	{
		if ( controller is null || !controller.IsValid() ) return;
		if ( look.Turning != controller ) { look.Turning = controller; look.TurnBy = 1f; }
		if ( look.TurnBy == by || by <= 0f ) return;
		controller.LookSensitivity *= by / look.TurnBy;      // relative, so somebody else's setting survives
		look.TurnBy = by;
	}

	// ---- animations and effects ------------------------------------------------------------

	/// <summary>Plays a view-model clip on this machine: by sequence name (act then only says what it is for), or by activity through the mount's own methods.</summary>
	public static void Play( LuaSwep w, string clip, string act )
	{
		var look = Of( w );
		if ( look.GraphClip is not null )
		{
			// Back to the mount's own graph, which is only made together with the model.
			look.GraphClip = null;
			look.ViewPath = null; look.Vm = null;
		}
		if ( look.Vm is not null && look.Vm.IsValid() ) { PlayOn( look, clip, act ); return; }
		look.WaitClip = clip ?? ""; look.WaitAct = act; look.WaitFrom = Time.Now;       // the model isn't there yet (just drawn)
	}

	public static void PlayGraph( LuaSwep w, string clip, float cycle, float rate, float length )
	{
		var look = Of( w );
		look.GraphClip = clip; look.GraphStart = Time.Now; look.GraphCycle = cycle; look.GraphRate = rate; look.GraphLength = MathF.Max( 0.001f, length );
		look.WaitClip = null;
	}

	/// <summary>Every frame while a weapon's sequences run on our own graph: the mount's component rests, and the time is ours to set.</summary>
	static void ShowGraph( LuaSwep w, GmcLook look, SkinnedModelRenderer r )
	{
		if ( look.GraphShown != look.GraphClip )
		{
			var g = GmcModels.GraphOf( GmcModels.Skel( w.LookView ), look.GraphClip );
			if ( g is null ) return;
			if ( look.Vm.Enabled ) look.Vm.Enabled = false;
			look.GraphShown = look.GraphClip;
			r.UseAnimGraph = true;
			r.Animation.Graph = g;
		}
		r.Animation.Parameters.Set( "time", ( look.GraphCycle + ( Time.Now - look.GraphStart ) * look.GraphRate / look.GraphLength ).Clamp( 0f, 1f ) );
	}

	static void PlayOn( GmcLook look, string clip, string act )
	{
		if ( clip is not null && clip != "" )
		{
			// Something else interrupts a shell-by-shell reload: the mount would keep holding for the next shell.
			if ( look.ShellReload && act is not null && act != "" ) { look.ShellReload = false; look.Vm.OnReloadCancel(); }
			look.Vm.OnThrow( clip );
		}
		else if ( act is not null && act != "" ) GmcSwep.MountActivity( look, look.Vm, act, true );
	}

	/// <summary>One bullet's tracer, from the muzzle of the model this machine shows, every LookTracer-th bullet.</summary>
	public static void Tracer( LuaSwep w, BaseCombatWeapon.ShotEffect shot )
	{
		if ( w.LookTracer <= 0 ) return;
		var look = Of( w );
		if ( ( look.Tracers++ % w.LookTracer ) != 0 ) return;
		GmcFx.Tracer( shot.Origin ?? w.WeaponModel?.GetMuzzleTransform().Position ?? w.WorldPosition, shot.HitPosition );
	}
}

/// <summary>A player's buttons, read on the host: its own keyboard, or a guest's through their connection.</summary>
public static class GmcInput
{
	static bool Guest( Player p ) => p is not null && p.IsValid() && p.IsProxy;

	public static bool Down( Player p, string action ) => Guest( p ) ? p.Network.Owner?.Down( action ) == true : Input.Down( action ) || GmcWeapons.State.TestDown.Contains( "," + action + "," );
	public static bool Pressed( Player p, string action ) => Guest( p ) ? p.Network.Owner?.Pressed( action ) == true : Input.Pressed( action ) || GmcWeapons.State.TestPressed.Contains( "," + action + "," );
	public static bool Released( Player p, string action ) => Guest( p ) ? p.Network.Owner?.Released( action ) == true : Input.Released( action ) || GmcWeapons.State.TestReleased.Contains( "," + action + "," );
}

/// <summary>Bullet presentation spawned directly: tracers, muzzle flashes and surface impacts.</summary>
public static class GmcFx
{
	public static void Tracer( Vector3 start, Vector3 end )
	{
		if ( ( end - start ).Length < 64f ) return;
		var go = GameObject.Clone( "prefabs/effects/default_tracer.prefab", new Transform( start, Rotation.LookAt( ( end - start ).Normal ) ) );
		if ( go is null ) return;
		go.NetworkMode = GmcK.NoNet;
		var t = go.Components.Get<TracerEffect>( true );
		if ( t is not null ) t.EndPoint = end;
	}

	public static void Muzzle( Vector3 at, Rotation rot )
	{
		var go = GameObject.Clone( "prefabs/effects/default_muzzleflash.prefab", new Transform( at, rot ) );
		if ( go is not null ) go.NetworkMode = GmcK.NoNet;
	}

	/// <summary>The hit surface's bullet impact and decal prefabs (falling back to its base surfaces).</summary>
	public static void Impact( SceneTraceResult r )
	{
		if ( !r.Hit ) return;
		var s = r.Surface;
		GameObject impact = null, decal = null;
		for ( int depth = 0; s is not null && depth < 6 && ( impact is null || decal is null ); depth++ )
		{
			var pc = s.PrefabCollection;
			if ( pc is not null )
			{
				impact ??= pc.BulletImpact;
				decal ??= pc.BulletImpactDecal;
			}
			s = s.BaseSurface is null || s.BaseSurface == "" ? null : Surface.FindByName( s.BaseSurface );
		}
		var rot = Rotation.LookAt( r.Normal );
		if ( impact is not null )
		{
			var fx = impact.Clone( new Transform( r.HitPosition, rot ) );
			if ( fx is not null ) fx.NetworkMode = GmcK.NoNet;
		}
		if ( decal is not null )
		{
			var d = decal.Clone( new Transform( r.HitPosition, rot ) );
			if ( d is not null )
			{
				d.NetworkMode = GmcK.NoNet;
				if ( r.GameObject is not null && r.GameObject.IsValid() ) d.SetParent( r.GameObject, true );
			}
		}
	}
}






