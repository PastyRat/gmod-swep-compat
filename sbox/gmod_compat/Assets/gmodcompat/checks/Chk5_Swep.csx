//
// Phase 5 check: gives the local player a Lua weapon, runs its attack from Lua and reports ammo,
// fire timing and what the weapon spawned.
//

public static class GmcSwepCheck
{
	public static string Give( string luaClass )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		return player is null ? "no player" : "given=" + GmcSwep.Give( player, luaClass );
	}

	/// <summary>Gives every registered weapon (or those whose class starts with the given prefix) to the player. The weapons need a frame or two to set up.</summary>
	public static string GiveAll()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int ok = 0, total = 0;
		var prefix = GmcWeapons.State.GivePrefix ?? "";
		foreach ( var c in GmcWeapons.State.AllClasses.ToList() )
		{
			if ( !c.StartsWith( prefix ) ) continue;
			total++;
			if ( GmcSwep.Give( player, c ) ) ok++;
		}
		return "given " + ok + "/" + total;
	}

	/// <summary>Gives the registered weapons AllClasses[start .. start+count) (sorted class names).</summary>
	public static string GiveSome( int start, int count )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var all = GmcWeapons.State.AllClasses;
		int ok = 0, total = 0;
		for ( int i = start; i < all.Count && i < start + count; i++ ) { total++; if ( GmcSwep.Give( player, all[i] ) ) ok++; }
		return "given " + ok + "/" + total + " of " + all.Count;
	}

	/// <summary>The names the weapon select menu shows for the held weapons.</summary>
	public static string Names()
	{
		var lines = new List<string>();
		foreach ( var w in Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault().GetComponentsInChildren<LuaSwep>( true ) )
			lines.Add( w.LuaClass + " = " + w.DisplayName );
		return string.Join( " | ", lines );
	}

	/// <summary>Fires and reloads every weapon from Lua, then reports the distinct errors.</summary>
	public static string FireAll()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int made = 0, fired = 0, missing = 0;
		var errors = new Dictionary<string, int>();
		foreach ( var swep in player.GetComponentsInChildren<LuaSwep>( true ) )
		{
			var inst = GmcSwep.Inst( swep );
			if ( inst is null || inst.Ent is null ) { missing++; continue; }
			made++;
			int before = inst.Errors;
			double clip = inst.Clip1;
			GmcWeapons.CallSwep( inst, "PrimaryAttack", null );
			GmcWeapons.CallSwep( inst, "SecondaryAttack", null );
			GmcClient.Call( inst, "Reload" );
			GmcWeapons.CallSwep( inst, "Reload", null );
			GmcWeapons.CallSwep( inst, "Think", null );
			if ( inst.Clip1 != clip || inst.Next1 > GmcApi.State.Now ) fired++;
		}
		foreach ( var e in GmcState.Box.Errors )
		{
			var line = e.Replace( "\n", " / " );
			var k = line.Length > 160 ? line.Substring( 0, 160 ) : line;
			var colon = k.IndexOf( ": " );
			if ( colon > 0 ) k = k.Substring( colon + 2 );
			errors[k] = errors.TryGetValue( k, out var n ) ? n + 1 : 1;
		}
		return "instances=" + made + " noinst=" + missing + " fired=" + fired + "\n" + string.Join( "\n", errors.OrderByDescending( p => p.Value ).Take( 25 ).Select( p => p.Value + "x " + p.Key ) );
	}

	public static string FirstPerson()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var lines = new List<string>();
		foreach ( var s in player.GetComponentsInChildren<LuaSwep>( true ) )
		{
			foreach ( var rr in s.GameObject.GetComponentsInChildren<SkinnedModelRenderer>( true ) ) lines.Add( "renderer on '" + rr.GameObject.Name + "' model=" + rr.Model?.Name );
			var go = GmcSwep.Inst( s )?.FirstPerson;
			if ( go is null ) continue;
			var r = go.Components.Get<SkinnedModelRenderer>();
			var inst0 = GmcSwep.Inst( s );
			lines.Add( "ViewModel='" + LuaOps.ToStringRaw( inst0.Ent.Fields.RawGetStr( "ViewModel" ) ) + "' WorldModel='" + LuaOps.ToStringRaw( inst0.Ent.Fields.RawGetStr( "WorldModel" ) ) + "' vm=" + ( GmcSwep.GetModel( LuaOps.ToStringRaw( inst0.Ent.Fields.RawGetStr( "ViewModel" ) ) ) is null ) + " wm=" + ( GmcSwep.GetModel( LuaOps.ToStringRaw( inst0.Ent.Fields.RawGetStr( "WorldModel" ) ) ) is null ) + " tries=" + string.Join( ",", GmcWeapons.State.ModelTries.Select( k => k.Key + "=" + k.Value ) ) );
			lines.Add( s.LuaClass + ": enabled=" + go.Enabled + " pos=" + go.WorldPosition + " model=" + r?.Model?.Name + " err=" + r?.Model?.IsError + " bounds=" + r?.Bounds );
		}
		var cam = Game.ActiveScene.Camera;
		lines.Add( "camera at " + cam.WorldPosition + " fwd " + cam.WorldRotation.Forward );
		return string.Join( "\n", lines );
	}

	public static string Equip( string luaClass )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var inv = player.GetComponent<PlayerInventory>();
		foreach ( var s in player.GetComponentsInChildren<LuaSwep>( true ) )
			if ( s.LuaClass == luaClass ) { if ( inv.ActiveWeapon != s ) inv.SwitchWeapon( s ); return "switched"; }
		return "not found";
	}

	public static string Run( string luaClass )
	{
		var scene = Game.ActiveScene;
		var player = scene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player in the scene";
		var lines = new List<string>();
		LuaSwep swep = null;
		foreach ( var s in player.GetComponentsInChildren<LuaSwep>( true ) ) if ( s.LuaClass == luaClass ) swep = s;
		if ( swep is null ) return string.Join( " | ", lines ) + " | no LuaSwep found after Give";
		var inst = GmcSwep.Inst( swep );
		if ( inst is null || inst.Ent is null ) return string.Join( " | ", lines ) + " | no Lua instance (" + GmcState.Box.Errors.LastOrDefault() + ")";
		lines.Add( "owner=" + ( inst.Ent.Fields.RawGetStr( "Owner" ) as LuaEntity )?.ClassName );
		lines.Add( "clip1=" + inst.Clip1 + " reserve=" + GmcWeapons.Reserve( player.GameObject, GmcWeapons.AmmoId( LuaOps.ToStringRaw( ( inst.Ent.Fields.RawGetStr( "Primary" ) as LuaTable )?.RawGetStr( "Ammo" ) ) ) ) );
		lines.Add( "deployed=" + inst.Deployed );
		GmcWeapons.CallSwep( inst, "PrimaryAttack", null );
		lines.Add( "after attack: clip1=" + inst.Clip1 + " next1=" + Math.Round( inst.Next1 - GmcApi.State.Now, 3 ) + "s" );
		GmcClient.Call( inst, "Reload" );
		GmcWeapons.CallSwep( inst, "Reload", null );
		lines.Add( "reloading=" + inst.Reloading );
		lines.Add( "errors=" + inst.Errors );
		foreach ( var e in GmcState.Box.Errors.Skip( Math.Max( 0, GmcState.Box.Errors.Count - 4 ) ) ) lines.Add( "ERR " + e.Replace( "\n", " / " ) );
		return string.Join( " | ", lines );
	}
}

public static class GmcEntCheck
{
	/// <summary>Creates and spawns every spawnable scripted entity (max 60) at the player.</summary>
	public static string SpawnAll()
	{
		var env = GmcState.Box.ServerEnv;
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var list = ( env.GetGlobal( "list" ) as LuaTable )?.RawGetStr( "Get" );
		var all = LuaOps.Call1( list, "SpawnableEntities" ) as LuaTable;
		int pos = -1, n = 0, ok = 0;
		while ( ( pos = all.NextPosition( pos ) ) >= 0 && n < 60 )
		{
			n++;
			var cls = LuaOps.ToStringRaw( all.KeyAt( pos ) );
			if ( GmcEnts.SpawnAt( env, cls, new Transform( player.WorldPosition + Vector3.Forward * 100 + Vector3.Up * 50 ) ) ) ok++;
		}
		return "spawned " + ok + "/" + n + " slots=" + GmcEnts.State.ClassBySlot.Count;
	}

	public static string Report()
	{
		int withModel = 0, spawned = 0;
		foreach ( var i in GmcEnts.State.Insts.Values )
		{
			if ( i.Spawned ) spawned++;
			if ( i.Ent.Go.IsValid() && i.Ent.Go.Components.Get<ModelRenderer>() is not null ) withModel++;
		}
		var errors = new Dictionary<string, int>();
		foreach ( var e in GmcState.Box.Errors )
		{
			var k = e.Replace( "\n", " / " );
			if ( k.Length > 170 ) k = k.Substring( 0, 170 );
			errors[k] = errors.TryGetValue( k, out var c ) ? c + 1 : 1;
		}
		return "instances=" + GmcEnts.State.Insts.Count + " spawned=" + spawned + " withModel=" + withModel + "\n" + string.Join( "\n", errors.OrderByDescending( p => p.Value ).Take( 20 ).Select( p => p.Value + "x " + p.Key ) );
	}
}

/// <summary>Holds an input action down for a number of frames, to test weapons without a real mouse.</summary>
public sealed class GmcFakeInput : Component, PlayerController.IEvents
{
	public int PreInputs;

	public void PreInput()
	{
		PreInputs++;
		if ( Done < Frames ) Input.SetAction( Action, true );
	}

	[Property] public string Action { get; set; } = "attack1";
	[Property] public int Frames { get; set; } = 60;
	public int Done;

	protected override void OnUpdate()
	{
		if ( Done >= Frames ) { Input.SetAction( Action, false ); Log.Info( "[gmodcompat] fake input: preinputs=" + PreInputs ); Destroy(); return; }
		Done++;
		Input.SetAction( Action, true );
	}
}

public static class GmcInputCheck
{
	public static string Hold( int frames )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var c = player.GameObject.Components.Create<GmcFakeInput>();
		c.Frames = frames;
		return "holding attack1 for " + frames + " frames";
	}

	public static string Usp()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var inv = player.GetComponent<PlayerInventory>();
		foreach ( var w in inv.Weapons ) if ( w is UspWeapon u ) { inv.SwitchWeapon( u, true ); return "usp clip1=" + u.Clip1; }
		return "no usp";
	}

	public static string UspClip()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		foreach ( var w in player.GetComponent<PlayerInventory>().Weapons ) if ( w is UspWeapon u ) return "usp clip1=" + u.Clip1;
		return "no usp";
	}

	public static string Counters()
	{
		var lines = new List<string>();
		foreach ( var i in GmcWeapons.State.Insts.Values )
			lines.Add( i.ClassName + ": control=" + i.ControlCalls + " primary=" + i.PrimaryCalls + " down=" + i.DownSeen + " pressed=" + i.PressedSeen + " clip1=" + i.Clip1 + " deployed=" + i.Deployed + " next1-now=" + Math.Round( i.Next1 - GmcApi.State.Now, 2 ) + " errors=" + i.Errors );
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var inv = player?.GetComponent<PlayerInventory>();
		lines.Add( "active=" + ( inv?.ActiveWeapon is LuaSwep als ? "LuaSwep " + als.LuaClass : "" + inv?.ActiveWeapon ) + " suppressed=" + Input.Suppressed );
		foreach ( var e in GmcState.Box.Errors.Skip( Math.Max( 0, GmcState.Box.Errors.Count - 5 ) ) ) lines.Add( "ERR " + e.Replace( "\n", " / " ) );
		return string.Join( "\n", lines );
	}
}

/// <summary>Equips every Lua weapon in turn and holds attack1 through the per-frame control path.</summary>
public sealed class GmcFireRun
{
	public readonly List<LuaSwep> Todo = new();
	public readonly List<string> Results = new();
	public readonly Dictionary<string, int> ErrorKinds = new();
	public readonly List<string> Seen = new();
	public int Index = -1, Phase, ErrorsAt, CallsAt, Fired, NoShot, WithErrors;
	public double ClipAt, T0;
	public string Pending = "";
	public bool Running, Done;
}

public sealed class GmcFireTester : Component
{
	public static readonly GmcFireRun Run = new();

	public static string Start() => Start( "" );

	/// <summary>Only the held weapons whose class starts with one of the comma-separated prefixes ("" = all).</summary>
	public static string Start( string prefix )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player";
		var r = Run;
		r.Todo.Clear(); r.Results.Clear(); r.ErrorKinds.Clear();
		r.Index = -1; r.Phase = 0; r.Fired = 0; r.NoShot = 0; r.WithErrors = 0; r.Done = false; r.Running = true;
		foreach ( var s in player.GetComponentsInChildren<LuaSwep>( true ) )
			foreach ( var part in prefix.Split( ',' ) ) if ( s.LuaClass.StartsWith( part ) && !r.Todo.Contains( s ) ) r.Todo.Add( s );
		GmcWeapons.State.KillHeldAt = Time.Now;
		player.Health = 100000;   // explosives would otherwise kill the tester part-way (IsGodMode can't be set from scripts)
		if ( player.GameObject.Components.Get<GmcFireTester>() is null ) player.GameObject.Components.Create<GmcFireTester>();
		return "testing " + r.Todo.Count + " weapons";
	}

	public static string Report()
	{
		var r = Run;
		int fpOn = 0;
		foreach ( var i in GmcWeapons.State.Insts.Values ) if ( i.FirstPerson is not null && i.FirstPerson.IsValid() && i.FirstPerson.Enabled ) fpOn++;
		var head = "first-person objects enabled=" + fpOn + " | " + ( r.Done ? "done" : "running " + ( r.Index + 1 ) + "/" + r.Todo.Count ) + ": fired=" + r.Fired + " noshot=" + r.NoShot + " witherrors=" + r.WithErrors;
		return head + "\n" + string.Join( "\n", r.Results ) + "\n-- errors --\n" + string.Join( "\n", r.ErrorKinds.OrderByDescending( p => p.Value ).Take( 25 ).Select( p => p.Value + "x " + p.Key ) );
	}

	protected override void OnUpdate()
	{
		var r = Run;
		if ( !r.Running ) return;
		var inv = GetComponent<PlayerInventory>();
		GetComponent<Player>().Health = 100000;
		double now = Time.Now;
		GmcWeapons.State.KillHeldAt = now;
		if ( r.Phase == 0 )
		{
			GmcWeapons.State.ForceAttack1 = false;
			r.Index++;
			if ( r.Index >= r.Todo.Count ) { r.Running = false; r.Done = true; GetComponent<Player>().Health = GetComponent<Player>().MaxHealth; return; }
			var w = r.Todo[r.Index];
			if ( !w.IsValid() ) return;
			r.Pending = w.LuaClass;     // what is reported if the weapon removes itself before its attack is measured
			r.Seen.Clear(); GmcWeapons.State.AnimLog.Clear(); GmcWeapons.State.LogAnims = true;
			r.ErrorsAt = GmcState.Box.Errors.Count;     // from the switch on: errors in Deploy and Think count too
			if ( inv.ActiveWeapon != w ) inv.SwitchWeapon( w );
			r.T0 = now; r.Phase = 1;
			return;
		}
		var sw = r.Todo[r.Index];
		var inst = sw.IsValid() ? GmcSwep.Inst( sw ) : null;
		if ( inst is null ) { r.Results.Add( r.Pending + " [the weapon removed itself after use]" ); r.Phase = 0; return; }
		if ( inst.Vm is not null && inst.Vm.IsValid() )
		{
			var cur = GmcVmTester.Showing( inst );
			if ( cur != "" && !r.Seen.Contains( cur ) && r.Seen.Count < 30 ) r.Seen.Add( cur );
		}
		if ( r.Phase == 3 )
		{
			if ( now - r.T0 < 2.2 ) return;
			GmcWeapons.State.LogAnims = false;
			int late = GmcState.Box.Errors.Count - r.ErrorsAt;     // during Reload and after it
			for ( int i = r.ErrorsAt; i < GmcState.Box.Errors.Count; i++ )
			{
				var line = GmcState.Box.Errors[i].Replace( "\n", " / " );
				var k = line.Length > 170 ? line.Substring( 0, 170 ) : line;
				r.ErrorKinds[k] = r.ErrorKinds.TryGetValue( k, out var n ) ? n + 1 : 1;
			}
			r.Results.Add( r.Pending + ( late > 0 ? " late errs=" + late : "" ) + " acts=[" + string.Join( ",", GmcWeapons.State.AnimLog.Distinct() ) + "] clips=[" + string.Join( ",", r.Seen ) + "]" );
			r.Phase = 0;
			return;
		}
		if ( r.Phase == 1 && now - r.T0 > 0.6 )
		{
			r.ClipAt = inst.Clip1; r.CallsAt = inst.PrimaryCalls;
			GmcWeapons.State.ForceAttack1 = true;
			r.T0 = now; r.Phase = 2;
			return;
		}
		if ( r.Phase == 2 && now - r.T0 > 1.2 )
		{
			GmcWeapons.State.ForceAttack1 = false;
			int calls = inst.PrimaryCalls - r.CallsAt;
			int errs = GmcState.Box.Errors.Count - r.ErrorsAt;
			bool active = inv.ActiveWeapon == sw;
			bool shot = calls > 0 && ( inst.Clip1 < r.ClipAt || inst.Next1 > GmcApi.State.Now - 1.2 );
			if ( shot && errs == 0 ) r.Fired++; else r.NoShot++;
			if ( errs > 0 ) r.WithErrors++;
			string first = "";
			for ( int i = r.ErrorsAt; i < GmcState.Box.Errors.Count; i++ )
			{
				var line = GmcState.Box.Errors[i].Replace( "\n", " / " );
				var k = line.Length > 170 ? line.Substring( 0, 170 ) : line;
				r.ErrorKinds[k] = r.ErrorKinds.TryGetValue( k, out var n ) ? n + 1 : 1;
				if ( first == "" ) first = k;
			}
			r.Pending = ( inst.ClassName + ": active=" + active + " deployed=" + inst.Deployed + " calls=" + calls + " clip " + r.ClipAt + "->" + inst.Clip1 + " errs=" + errs + " vm=" + ( inst.Vm is not null ? "anim" : inst.FirstPerson is not null ? "worldmodel" : "none" ) + ( first != "" ? " | " + first : "" ) );
			r.ErrorsAt = GmcState.Box.Errors.Count;
			GmcClient.Call( inst, "Reload" );
			GmcWeapons.CallSwep( inst, "Reload", null );
			r.T0 = now; r.Phase = 3;
		}
	}
}

public static class GmcProbe
{
	public static string Ammo()
	{
		GmcWeapons.State.ForceAttack1 = false;
		var lines = new List<string>();
		lines.Add( "playing=" + Game.IsPlaying + " insts=" + GmcWeapons.State.Insts.Count + " errors=" + GmcState.Box.Errors.Count );
		foreach ( var i in GmcWeapons.State.Insts.Values )
			if ( i.Swep is not null && i.Swep.IsValid() )
				lines.Add( i.ClassName + " lua clip=" + i.Clip1 + " engine clip=" + i.Swep.Clip1 + "/" + i.Swep.ClipMaxSize + " ammo1=" + i.Swep.Ammo1 + " uses=" + i.Swep.UsesAmmo + " reloading=" + i.Reloading );
		return string.Join( "\n", lines );
	}

	public static string ReloadActive()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var w = player?.GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		if ( w is null ) return "no lua weapon active";
		var inst = GmcSwep.Inst( w );
		int before = GmcState.Box.Errors.Count;
		GmcClient.Call( inst, "Reload" );
		GmcWeapons.CallSwep( inst, "Reload", null );
		string errs = "";
		for ( int i = before; i < GmcState.Box.Errors.Count; i++ ) errs += "\nERR " + GmcState.Box.Errors[i];
		return "called Reload on " + inst.ClassName + errs + "\n" + Ammo();
	}

	/// <summary>Spawns a friendly Sandbox NPC just in front of the player, for melee tests.</summary>
	public static string SpawnNpcAhead( float dist )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player";
		foreach ( var old in Game.ActiveScene.GetAllComponents<Sandbox.Npcs.BaseNpc>().ToList() ) old.GameObject.Destroy();
		var fwd = player.EyeTransform.Rotation.Forward.WithZ( 0 ).Normal;
		var pos = player.WorldPosition + fwd * dist;
		var go = GameObject.Clone( "entities/sents/npc/combat_npc_friendly.prefab", new Transform( pos, Rotation.LookAt( -fwd ) ) );
		return go is null ? "spawn failed" : "npc at " + pos + " health=" + NpcHealth();
	}

	public static string NpcHealth()
	{
		var parts = new List<string>();
		foreach ( var n in Game.ActiveScene.GetAllComponents<Sandbox.Npcs.BaseNpc>() )
		{
			var d = n.GameObject.Root.Components.Get<Component.IDamageable>( FindMode.EverythingInSelfAndDescendants );
			parts.Add( d is null ? "no damageable" : "" + d.Health );
		}
		return parts.Count == 0 ? "no npc" : string.Join( ",", parts );
	}

	/// <summary>Tries a view-model playback route on the active Lua weapon: mode fire = set Fire then OnAttack.</summary>
	public static string PlayClip( string clip, string mode )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var w = player?.GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		var vm = w is not null ? GmcSwep.Inst( w )?.Vm : null;
		if ( vm is null ) return "no vm";
		var oldFire = vm.Fire;
		if ( mode == "fire" ) { vm.Fire = clip; vm.OnAttack(); vm.Fire = oldFire; }
		else if ( mode == "renderer" ) { vm.Renderer.Sequence.Name = clip; }
		else vm.OnThrow( clip );
		return "played " + clip + " via " + mode + ", current=" + TypeLibrary.GetPropertyValue( vm, "Current" ) + " fire was " + oldFire;
	}

	/// <summary>Can this sound path be loaded? Tries the sound event and the raw sound file.</summary>
	public static string SoundCheck( string path )
	{
		var h = Sound.Play( path, Vector3.Zero );
		var file = SoundFile.Load( path.EndsWith( ".vsnd" ) ? path.Substring( 0, path.Length - 5 ) : path );
		return "handle=" + ( h is not null ) + " valid=" + ( h is not null && h.IsValid() ) + " playing=" + ( h is not null && h.IsPlaying )
			+ " file=" + ( file is not null ) + ( file is not null ? " loaded=" + file.IsLoaded : "" );
	}

	public static readonly List<SoundHandle> TestHandles = new();

	/// <summary>Wraps a raw sound file in a runtime SoundEvent and plays it.</summary>
	public static string PlayFile( string path )
	{
		var ev = new SoundEvent();
		ev.Sounds = new List<SoundFile> { SoundFile.Load( path ) };
		var h = Sound.Play( ev, Vector3.Zero );
		TestHandles.Add( h );
		return "handle=" + ( h is not null ) + " valid=" + ( h is not null && h.IsValid() ) + " playing=" + ( h is not null && h.IsPlaying );
	}

	public static readonly List<SoundFile> TestFiles = new();
	public static readonly List<string> TestPaths = new();

	public static string LoadFile( string path )
	{
		var f = SoundFile.Load( path );
		TestFiles.Add( f ); TestPaths.Add( path );
		return "file=" + ( f is not null );
	}

	public static string FileStates()
	{
		var parts = new List<string>();
		for ( int i = 0; i < TestFiles.Count; i++ )
		{
			var f = TestFiles[i];
			parts.Add( TestPaths[i] + " -> " + ( f is null ? "null" : "valid=" + f.IsValid() + " loaded=" + f.IsLoaded + ( f.IsLoaded ? " dur=" + f.Duration : "" ) ) );
		}
		return string.Join( "\n", parts );
	}

	public static string TestHandleStates()
	{
		var parts = new List<string>();
		foreach ( var h in TestHandles ) parts.Add( h is null ? "null" : "valid=" + h.IsValid() + " playing=" + h.IsPlaying );
		TestHandles.Clear();
		return string.Join( " ; ", parts );
	}

	public static string Errors()
	{
		var lines = new List<string>();
		foreach ( var e in GmcState.Box.Errors ) { var l = e.Split( '\n' )[0]; lines.Add( l.Length > 260 ? l.Substring( 0, 260 ) : l ); }
		return string.Join( "\n", lines );
	}

	public static string SoundStats()
	{
		var st = GmcSound.State;
		return "vm models=" + st.VmEvents.Count + " recent: " + string.Join( ", ", st.Recent ) + "\nscripts=" + st.Scripts.Count + " played=" + st.Played + " failed=" + st.Failed + " missing: " + string.Join( " | ", st.Missing.Take( 40 ) );
	}

	public static string Order()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player";
		var list = player.GetComponentsInChildren<LuaSwep>( true ).Select( s => s.LuaClass ).ToList();
		return "health=" + player.Health + " n=" + list.Count + " 45..52: " + string.Join( ",", list.Skip( 45 ).Take( 7 ) );
	}
}




/// <summary>Equips one Lua weapon, attacks once and logs the view model's clip changes with timestamps.</summary>
public sealed class GmcAnimTimeline
{
	public readonly List<string> Log = new();
	public string Class = "", Last = "", Bone = "";
	public Vector3 LastBone;
	public double T0;
	public int Phase;
}

public sealed class GmcAnimProbe : Component
{
	public static readonly GmcAnimTimeline Run = new();

	public static string StartBone( string luaClass, string bone )
	{
		Run.Bone = bone;
		return Start( luaClass );
	}

	public static string Start( string luaClass )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player";
		var r = Run;
		r.Log.Clear(); r.Class = luaClass; r.Last = ""; r.Phase = 1; r.T0 = Time.Now;
		GmcSwepCheck.Equip( luaClass );
		if ( player.GameObject.Components.Get<GmcAnimProbe>() is null ) player.GameObject.Components.Create<GmcAnimProbe>();
		return "probing " + luaClass;
	}

	public static string Report() => string.Join( "\n", Run.Log );

	protected override void OnUpdate()
	{
		var r = Run;
		if ( r.Phase == 0 ) return;
		double t = Time.Now - r.T0;
		var w = GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		var inst = w is not null ? GmcSwep.Inst( w ) : null;
		var vm = inst?.Vm;
		var cur = vm is not null && vm.IsValid() ? "" + TypeLibrary.GetPropertyValue( vm, "Current" ) + ( "" + TypeLibrary.GetPropertyValue( vm, "IsSwinging" ) == "True" ? " swinging" : "" ) : "(no vm)";
		if ( cur != r.Last ) { r.Log.Add( Math.Round( t, 2 ) + "s " + cur ); r.Last = cur; }
		// Bone motion: where the named bone sits relative to the view model renderer.
		var rr = vm is not null && vm.IsValid() ? vm.Renderer : null;
		if ( rr is not null && r.Bone != "" && rr.TryGetBoneTransform( r.Bone, out var bt ) )
		{
			var lp = rr.WorldTransform.PointToLocal( bt.Position );
			if ( ( lp - r.LastBone ).Length > 1.5f && r.Log.Count < 80 ) { r.Log.Add( Math.Round( t, 2 ) + "s bone " + r.Bone + " " + lp ); r.LastBone = lp; }
		}
		// Press attack for 0.05 s every 1.5 s, five times.
		if ( r.Phase >= 1 && r.Phase <= 10 )
		{
			int n = ( r.Phase - 1 ) / 2;
			double at = 1.2 + n * 1.5;
			if ( r.Phase % 2 == 1 && t > at ) { r.Log.Add( Math.Round( t, 2 ) + "s attack" ); GmcWeapons.State.ForceAttack1 = true; r.Phase++; }
			else if ( r.Phase % 2 == 0 && t > at + 0.05 ) { GmcWeapons.State.ForceAttack1 = false; r.Phase++; }
		}
		else if ( r.Phase == 11 && t > 9.5 ) { r.Log.Add( Math.Round( t, 2 ) + "s done, seqs=" + string.Join( ",", GmcWeapons.State.SeqNames ) ); r.Phase = 0; }
	}
}





public static class GmcLuaProbe
{
	/// <summary>The active Lua weapon's view model: its material groups (Source skins) and whether its bones move while a clip plays.</summary>
	public static string Skins()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var w = player?.GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		if ( w is null ) return "no lua weapon active";
		var inst = GmcSwep.Inst( w );
		if ( inst is null || inst.Ent is null ) return "no Lua instance";
		var path = GmcSwep.MountPath( LuaOps.ToStringRaw( inst.Ent.Fields.RawGetStr( "ViewModel" ) ) );
		var m = path is null ? null : Model.Load( path );
		if ( m is null || m.IsError ) return inst.ClassName + " has no view model (" + path + ")";
		var s = "groups=" + m.MaterialGroupCount + ":";
		for ( int i = 0; i < m.MaterialGroupCount; i++ ) s += " [" + i + "]" + m.GetMaterialGroupName( i );
		if ( inst?.Vm is not null )
		{
			var r = inst.Vm.Renderer as SkinnedModelRenderer;
			s += "\nrenderer group=" + r.MaterialGroup + " current=" + TypeLibrary.GetPropertyValue( inst.Vm, "Current" );
			for ( int b = 0; b < r.Model.BoneCount; b += 6 )
			{
				var tx = r.GetBoneObject( b );
				s += "\n bone " + b + " " + r.Model.GetBoneName( b ) + " " + ( tx is null ? "-" : tx.LocalPosition.ToString() + " " + tx.LocalRotation.Angles().ToString() );
			}
		}
		return s;
	}

	/// <summary>A few local bone positions of the active view model (call twice to see whether a clip moves them).</summary>
	public static string Bones()
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var w = player?.GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		var inst = w is null ? null : GmcSwep.Inst( w );
		if ( inst?.Vm is null ) return "no view model";
		var r = inst.Vm.Renderer as SkinnedModelRenderer;
		var tx = r.GetBoneTransforms( false );
		var s = "current=" + TypeLibrary.GetPropertyValue( inst.Vm, "Current" ) + " n=" + tx.Length;
		for ( int b = 0; b < tx.Length; b += 10 ) s += " | " + b + ":" + tx[b].Position.x.ToString( "F2" ) + "," + tx[b].Position.y.ToString( "F2" ) + "," + tx[b].Position.z.ToString( "F2" );
		return s;
	}

	/// <summary>Which GMod addon models the mount can load.</summary>
	public static string Models( string paths )
	{
		var lines = new List<string>();
		foreach ( var part in paths.Split( ',' ) )
		{
			var p = part.Trim();
			if ( p == "" ) continue;
			var m = Model.Load( GmcSwep.MountPath( p ) );
			lines.Add( p + " -> " + ( m is null ? "null" : m.IsError ? "error" : "ok bones=" + m.BoneCount ) + " exists=" + FileSystem.Mounted.FileExists( p ) );
		}
		return string.Join( "\n", lines );
	}

	/// <summary>The active Lua weapon's state: model loads, a few globals, timing, and the bool convars named (comma separated).</summary>
	public static string Active( string convars = "" )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var w = player?.GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		if ( w is null ) return "no lua weapon active";
		var inst = GmcSwep.Inst( w );
		var f = inst.Ent.Fields;
		var lines = new List<string>();
		lines.Add( inst.ClassName + " base=" + LuaOps.ToStringRaw( f.RawGetStr( "Base" ) ) + " hold=" + inst.HoldType + " next1=" + inst.Next1 + " now=" + GmcApi.State.Now + " vm=" + ( inst.Vm is not null ) + " seq=" + inst.SeqName + " dur=" + inst.SeqDuration );
		foreach ( var key in new[] { "ViewModel", "WorldModel" } )
		{
			var p = GmcSwep.MountPath( LuaOps.ToStringRaw( f.RawGetStr( key ) ) );
			var m = p is null ? null : Model.Load( p );
			lines.Add( key + " " + p + " -> " + ( m is null ? "null" : m.IsError ? "error" : "ok bones=" + m.BoneCount + " groups=" + m.MaterialGroupCount ) );
		}
		var g = inst.Env.G;
		lines.Add( "SERVER=" + LuaOps.ToStringRaw( g.RawGetStr( "SERVER" ) ) + " CLIENT=" + LuaOps.ToStringRaw( g.RawGetStr( "CLIENT" ) ) );
		var cv = g.RawGetStr( "cvars" ) as LuaTable;
		if ( cv is not null )
			foreach ( var part in convars.Split( ',' ) )
			{
				var n = part.Trim();
				if ( n != "" ) lines.Add( n + "=" + LuaOps.ToStringRaw( LuaOps.Call1( cv.RawGetStr( "Bool" ), n ) ) );
			}
		int e0 = Math.Max( 0, GmcState.Box.Errors.Count - 5 );
		for ( int i = e0; i < GmcState.Box.Errors.Count; i++ ) lines.Add( "ERR " + GmcState.Box.Errors[i] );
		return string.Join( "\n", lines );
	}

	public static string Reload() => Call( "Reload" );
	public static string Primary() => Call( "PrimaryAttack" );
	public static string Secondary() => Call( "SecondaryAttack" );

	/// <summary>Calls one method of the active Lua weapon and reports the errors and activities it caused.</summary>
	public static string Call( string method )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var w = player?.GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		if ( w is null ) return "no lua weapon active";
		var inst = GmcSwep.Inst( w );
		int e0 = GmcState.Box.Errors.Count;
		GmcWeapons.State.AnimLog.Clear(); GmcWeapons.State.LogAnims = true;
		GmcWeapons.CallSwep( inst, method, null );
		GmcWeapons.State.LogAnims = false;
		var s = method + ": acts=[" + string.Join( ",", GmcWeapons.State.AnimLog ) + "] seq=" + inst.SeqName + " dur=" + inst.SeqDuration
			+ " current=" + ( inst.Vm is not null ? "" + TypeLibrary.GetPropertyValue( inst.Vm, "Current" ) : "-" ) + " next1=" + inst.Next1;
		for ( int i = e0; i < GmcState.Box.Errors.Count; i++ ) s += "\nERR " + GmcState.Box.Errors[i];
		return s;
	}
}

/// <summary>How the local player's active weapon is shown: models, layer, pose, and where the view model sits against the camera.</summary>
public static class GmcLookCheck
{
	public static string Report()
	{
		var lines = new List<string>();
		foreach ( var p in Game.ActiveScene.GetAllComponents<Player>() )
		{
			var w = p.GetComponent<PlayerInventory>()?.ActiveWeapon;
			if ( w is null ) { lines.Add( p.GameObject.Name + ": nothing in hand" ); continue; }
			var s = ( p.IsProxy ? "GUEST " : "LOCAL " ) + ( w is LuaSwep l ? l.LuaClass : w.GameObject.Name ) + " hold=" + w.HoldType + "/" + w.Handedness;
			s += " world=[" + Models( w.WorldModel ) + "] view=[" + Models( w.ViewModel ) + "]";
			if ( w.WorldModel is not null && w.WorldModel.Parent is not null ) s += " on=" + w.WorldModel.Parent.Name;
			s += " view-camera=" + Offset( w );
			lines.Add( s );
		}
		int loose = 0;
		foreach ( var o in Game.ActiveScene.Children ) if ( o.Name == "gmc first person" ) loose++;
		lines.Add( "loose first-person objects=" + loose );
		return string.Join( "\n", lines );
	}

	static string Models( GameObject go )
	{
		if ( go is null || !go.IsValid() ) return "-";
		var s = "";
		foreach ( var r in go.GetComponentsInChildren<SkinnedModelRenderer>( true ) )
			s += ( s == "" ? "" : ", " ) + ( r.Model is null ? "none" : r.Model.Name ) + ( r.RenderOptions.Overlay ? " overlay" : "" ) + ( r.MaterialGroup is null || r.MaterialGroup == "" ? "" : " " + r.MaterialGroup );
		return s;
	}

	/// <summary>The view model's place as the camera sees it: moves with bob and sway, 0 when it is glued to the camera.</summary>
	public static string Offset( BaseCombatWeapon w )
	{
		if ( w?.ViewModel is null || !w.ViewModel.IsValid() ) return "-";
		var t = Game.ActiveScene.Camera.WorldTransform.ToLocal( w.ViewModel.WorldTransform );
		return t.Position.x.ToString( "F3" ) + "," + t.Position.y.ToString( "F3" ) + "," + t.Position.z.ToString( "F3" );
	}
}

/// <summary>One weapon clip as it was seen on the view model.</summary>
public sealed class GmcVmClip
{
	public string Name = "";
	public double At;
	public float Moved;         // the furthest any bone got from where it was when the clip began
	public Transform[] From;
}

public sealed class GmcVmRun
{
	public readonly List<LuaSwep> Todo = new();
	public readonly List<string> Results = new();
	public readonly List<GmcVmClip> Clips = new();
	public readonly List<string> Wrong = new();
	public readonly List<string> Names = new();     // Sweep: the sequences still to play
	public int Index = -1, Step, Played, Still, NotShown;
	public double T0, SeqStart, AskedAt;
	public string Class = "", Asked = "", StillNames = "", NotShownNames = "";
	public readonly float[] Body = new float[5];     // per step: how far the holder's right hand moved in third person
	public Vector3 HandFrom;
	public int HandStep = -1;
	public bool Running, Sweep;
}

/// <summary>
/// View-model animations, from scene data. Start( prefix ) takes every held Lua weapon through draw, attack, second attack and
/// reload, and reports which clips ran, whether they moved bones, and where the running clip isn't the one Lua asked for.
/// StartSweep( prefix ) plays every sequence of the weapons' models by name. Each weapon is announced in the log
/// ("[gmcvm] class"), so engine messages (AnimGraph2 ...) can be counted per weapon.
/// </summary>
public sealed class GmcVmTester : Component
{
	public static readonly GmcVmRun Run = new();

	public static string Start( string prefix ) => Begin( prefix, false );
	public static string StartSweep( string prefix ) => Begin( prefix, true );

	static string Begin( string prefix, bool sweep )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player";
		var r = Run;
		r.Todo.Clear(); r.Results.Clear();
		r.Index = -1; r.Step = 0; r.Running = true; r.Sweep = sweep;
		foreach ( var part in prefix.Split( ',' ) )
			foreach ( var s in player.GetComponentsInChildren<LuaSwep>( true ) )
				if ( s.LuaClass.StartsWith( part ) && !r.Todo.Contains( s ) ) r.Todo.Add( s );
		GmcWeapons.State.KillHeldAt = Time.Now;
		if ( player.GameObject.Components.Get<GmcVmTester>() is null ) player.GameObject.Components.Create<GmcVmTester>();
		return "testing " + r.Todo.Count + " weapons";
	}

	public static string Report() => ( Run.Running ? "running " + ( Run.Index + 1 ) + "/" + Run.Todo.Count : "done" ) + "\n" + string.Join( "\n", Run.Results );

	static void Finish( GmcVmRun r )
	{
		var gone = !r.Todo[r.Index].IsValid();
		var cls = gone ? r.Class + " (removed itself)" : r.Class;
		if ( r.Sweep ) r.Results.Add( cls + ": played=" + r.Played + " still=" + r.Still + " [" + r.StillNames.Trim() + "] notshown=" + r.NotShown + " [" + r.NotShownNames.Trim() + "]" );
		else r.Results.Add( cls + ": " + string.Join( " ", r.Clips.Select( c => c.Name + "@" + c.At.ToString( "F1" ) + "(" + c.Moved.ToString( "F1" ) + ")" ) )
			+ " | body " + ( gone ? "-" : "" + r.Todo[r.Index].HoldType ) + " draw=" + r.Body[1].ToString( "F1" ) + " attack=" + r.Body[2].ToString( "F1" ) + " attack2=" + r.Body[3].ToString( "F1" ) + " reload=" + r.Body[4].ToString( "F1" )
			+ ( r.Wrong.Count > 0 ? " | ASKED/PLAYED " + string.Join( " ", r.Wrong ) : "" ) );
	}

	protected override void OnUpdate()
	{
		var r = Run;
		if ( !r.Running ) return;
		var player = GetComponent<Player>();
		player.Health = 100000;
		double now = Time.Now;
		GmcWeapons.State.KillHeldAt = now;
		if ( r.Step == 0 )
		{
			GmcWeapons.State.ForceAttack1 = false; GmcWeapons.State.ForceAttack2 = false;
			r.Index++;
			if ( r.Index >= r.Todo.Count ) { r.Running = false; player.Health = player.MaxHealth; Log.Info( "[gmcvm] end" ); return; }
			r.Clips.Clear(); r.Wrong.Clear(); r.Names.Clear(); r.SeqStart = 0; r.Asked = "";
			for ( int i = 0; i < 5; i++ ) r.Body[i] = 0;
			r.HandStep = -1;
			r.Played = 0; r.Still = 0; r.NotShown = 0; r.StillNames = ""; r.NotShownNames = "";
			var next = r.Todo[r.Index];
			if ( !next.IsValid() ) return;
			r.Class = next.LuaClass;
			Log.Info( "[gmcvm] " + next.LuaClass );
			var inv = GetComponent<PlayerInventory>();
			if ( inv.ActiveWeapon != next ) inv.SwitchWeapon( next );
			r.T0 = now; r.Step = 1;
			return;
		}
		var w = r.Todo[r.Index];
		var inst = w.IsValid() ? GmcSwep.Inst( w ) : null;
		if ( inst is null || inst.Ent is null ) { Finish( r ); r.Step = 0; return; }
		double t = now - r.T0;
		var vm = inst.Vm is not null && inst.Vm.IsValid() ? inst.Vm : null;
		if ( vm is not null ) Watch( r, inst, vm, now );
		if ( r.Sweep ) { SweepStep( r, inst, vm, now, t ); return; }
		var holder = GetComponent<PlayerController>()?.Renderer;
		if ( holder is not null && r.Step < 5 && holder.TryGetBoneTransform( "hand_R", out var hand ) )
		{
			var at = holder.WorldTransform.PointToLocal( hand.Position );
			if ( r.HandStep != r.Step ) { r.HandStep = r.Step; r.HandFrom = at; }
			r.Body[r.Step] = Math.Max( r.Body[r.Step], ( at - r.HandFrom ).Length );
		}

		if ( r.Step == 1 && t > 3.0 ) { GmcWeapons.State.ForceAttack1 = true; r.Step = 2; r.T0 = now; }
		else if ( r.Step == 2 && t > 0.5 ) { GmcWeapons.State.ForceAttack1 = false; if ( t > 2.5 ) { GmcWeapons.State.ForceAttack2 = true; r.Step = 3; r.T0 = now; } }
		else if ( r.Step == 3 && t > 0.3 ) { GmcWeapons.State.ForceAttack2 = false; if ( t > 1.5 ) { r.Step = 4; r.T0 = now; } }
		else if ( r.Step == 4 )
		{
			if ( t < 0.2 ) GmcWeapons.CallSwep( inst, "Reload", null );
			if ( t > 4.5 ) { Finish( r ); r.Step = 0; }
		}
	}

	/// <summary>The clip on the view model: our own graph's (a sequence without an activity), else the mount's.</summary>
	public static string Showing( GmcSwepInst inst )
	{
		var look = GmcLooks.Of( inst.Swep );
		if ( look.GraphShown is not null ) return look.GraphShown;
		return "" + TypeLibrary.GetPropertyValue( inst.Vm, "Current" );
	}

	static void Watch( GmcVmRun r, GmcSwepInst inst, Source1.ViewModel vm, double now )
	{
		var body = vm.Renderer as SkinnedModelRenderer;
		var cur = Showing( inst );
		if ( cur == "" || body is null ) return;
		var clip = r.Clips.Count > 0 ? r.Clips[r.Clips.Count - 1] : null;
		if ( clip is null || clip.Name != cur )
		{
			if ( r.Clips.Count >= 60 ) return;
			clip = new GmcVmClip { Name = cur, At = now - r.T0 + r.Step * 100 };      // hundreds: the step (1 draw, 2 attack, 3 second attack, 4 reload)
			r.Clips.Add( clip );
		}
		var bones = body.GetBoneTransforms( false );
		if ( clip.From is null ) clip.From = bones;
		for ( int i = 0; i < bones.Length && i < clip.From.Length; i++ )
		{
			float d = ( bones[i].Position - clip.From[i].Position ).Length + bones[i].Rotation.Distance( clip.From[i].Rotation ) * 0.1f;
			if ( d > clip.Moved ) clip.Moved = d;
		}
		// The clip Lua asked for has to be the one running shortly after.
		if ( r.Sweep || inst.SeqName == "" ) return;
		if ( inst.SeqStart != r.SeqStart ) { r.SeqStart = inst.SeqStart; r.Asked = inst.SeqName; r.AskedAt = now; }
		else if ( r.Asked != "" && now - r.AskedAt > 0.04 )
		{
			if ( !string.Equals( r.Asked, cur, StringComparison.OrdinalIgnoreCase ) && r.Wrong.Count < 30 ) r.Wrong.Add( r.Asked + "/" + cur );
			r.Asked = "";
		}
	}

	static void SweepStep( GmcVmRun r, GmcSwepInst inst, Source1.ViewModel vm, double now, double t )
	{
		if ( r.Step == 1 )
		{
			if ( t < 1.5 || vm is null ) { if ( t > 6 ) { r.Results.Add( inst.ClassName + ": no view model" ); r.Step = 0; } return; }
			var acts = GmcSound.VmActs( GmcSwep.VmKey( inst ) );
			if ( acts is not null ) r.Names.AddRange( acts.Durations.Keys );
			r.Step = 2; r.T0 = now - 10;
			return;
		}
		if ( t < 0.45 ) return;
		if ( r.Asked != "" )
		{
			GmcVmClip seen = null;
			foreach ( var c in r.Clips ) if ( string.Equals( c.Name, r.Asked, StringComparison.OrdinalIgnoreCase ) ) seen = c;
			r.Played++;
			if ( seen is null ) { r.NotShown++; r.NotShownNames += " " + r.Asked; }
			else if ( seen.Moved < 0.002f ) { r.Still++; r.StillNames += " " + r.Asked; }
		}
		if ( r.Names.Count == 0 || vm is null ) { Finish( r ); r.Step = 0; return; }
		r.Asked = r.Names[r.Names.Count - 1];
		r.Names.RemoveAt( r.Names.Count - 1 );
		r.Clips.Clear();
		vm.OnThrow( r.Asked );
		r.T0 = now;
	}
}
