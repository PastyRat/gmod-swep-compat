//
// Checks for scripted-entity physics, projectiles and world traces.
//

public static class GmcPhysCheck
{
	static string Describe( SceneTraceResult r )
	{
		if ( !r.Hit ) return "no hit";
		var go = r.GameObject;
		if ( go is null || !go.IsValid() ) return "hit, no object";
		return "go=" + go.Name + " root=" + go.Root.Name + " tags=" + string.Join( ",", go.Tags ) + " body=" + r.Body?.BodyType + " frac=" + r.Fraction;
	}

	/// <summary>What a MASK_SHOT trace from the player's eye at the NPC hits, step by step, as util.TraceLine reports it.</summary>
	public static string Shot()
	{
		var p = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var eye = p.EyeTransform.Position;
		var s = "";
		foreach ( var n in Game.ActiveScene.GetAllComponents<Sandbox.Npcs.BaseNpc>() )
		{
			var to = eye + ( n.WorldPosition + Vector3.Up * 45f - eye ).Normal * 8192f;
			var plain = Game.ActiveScene.Trace.Ray( eye, to ).IgnoreGameObjectHierarchy( p.GameObject ).Run();
			var boxes = Game.ActiveScene.Trace.Ray( eye, to ).UseHitboxes().IgnoreGameObjectHierarchy( p.GameObject ).Run();
			s += "plain: " + Describe( plain ) + "\nhitboxes: " + Describe( boxes );
			if ( boxes.Hit ) { var e = GmcWorld.EntOf( boxes.GameObject ); s += "\nent=" + e.ClassName + " alive=" + e.Alive + " npc=" + GmcWorld.IsNpc( e ) + " world=" + ( e == GmcWorld.State.World ); }
		}
		return s;
	}

	/// <summary>GMod's own calls on the NPC, one at a time: trace, entity checks, then 20 damage through dmginfo.</summary>
	public static string Hurt()
	{
		var env = GmcState.Box.ServerEnv;
		var p = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		var me = GmcWorld.Wrap( p.GameObject );
		foreach ( var n in Game.ActiveScene.GetAllComponents<Sandbox.Npcs.BaseNpc>() )
		{
			var e = GmcWorld.EntOf( n.GameObject );
			var before = GmcProbe.NpcHealth();
			GmcWorld.ApplyDamage( e, 20, me, null, 1024 );
			var a = GmcProbe.NpcHealth();
			GmcWorld.ApplyDamage( e, 20, me, me, 1024 );
			return before + " -> " + a + " (no inflictor) -> " + GmcProbe.NpcHealth() + " (inflictor)";
		}
		return "no npc";
	}

	/// <summary>Spawns every spawn-menu entity the way the menu does, in a row ahead of the player.</summary>
	public static string SpawnAll()
	{
		var p = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int before = GmcState.Box.Errors.Count, n = 0;
		var fwd = p.EyeTransform.Rotation.Forward.WithZ( 0 ).Normal;
		var right = p.EyeTransform.Rotation.Right;
		foreach ( var cls in GmcEnts.State.ClassBySlot.Values.ToList() )
		{
			GmcEnts.SpawnAt( GmcState.Box.ServerEnv, cls, new Transform( p.WorldPosition + fwd * 150f + right * ( n * 30f - 300f ) + Vector3.Up * 10f, Rotation.Identity ) );
			n++;
		}
		return "spawned " + n + ", new errors " + ( GmcState.Box.Errors.Count - before );
	}

	/// <summary>State of the spawned entities; then presses Use on each as the player would.</summary>
	public static string UseAll()
	{
		var p = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int before = GmcState.Box.Errors.Count;
		var s = "";
		foreach ( var i in GmcEnts.State.Insts.Values.ToList() )
		{
			if ( !i.Ent.Alive ) continue;
			var rb = i.Ent.Go.Components.Get<Rigidbody>();
			var m = i.Ent.Go.Components.Get<ModelRenderer>()?.Model;
			s += i.ClassName + " model=" + ( m is null ? "none" : m.IsError ? "ERROR" : "ok" ) + " body=" + ( rb is not null ) + " z=" + (int)( i.Ent.Go.WorldPosition.z - p.WorldPosition.z );
			s += " use=" + GmcEnts.Use( i.Comp, p ) + " removed=" + i.Removing + "\n";
		}
		return s + "use errors " + ( GmcState.Box.Errors.Count - before );
	}

	/// <summary>Steps the player sideways, e.g. out of a mine's beam so it goes off. Booms( cls ) before and after tell.</summary>
	public static string StepAside( string cls )
	{
		var p = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int count = GmcEnts.State.Insts.Values.Count( i => i.ClassName == cls );
		p.WorldPosition += p.EyeTransform.Rotation.Right * 150f;
		return cls + "=" + count + " booms=" + GmcWorld.State.Explosions;
	}

	/// <summary>Live entities of one class, explosions so far and Lua errors.</summary>
	public static string Booms( string cls ) => cls + "=" + GmcEnts.State.Insts.Values.Count( i => i.ClassName == cls ) + " booms=" + GmcWorld.State.Explosions + " errors=" + GmcState.Box.Errors.Count;

	/// <summary>Whether the class name contains any of the comma-separated parts.</summary>
	static bool HasPart( string cls, string parts )
	{
		foreach ( var k in parts.Split( ',' ) ) if ( k != "" && cls.Contains( k ) ) return true;
		return false;
	}

	/// <summary>Gives every 40th weapon, plus every class containing one of the comma-separated parts.</summary>
	public static string GiveSample( string parts = "" )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int ok = 0; var s = "";
		var all = GmcWeapons.State.AllClasses;
		for ( int i = 0; i < all.Count; i++ )
		{
			var c = all[i];
			if ( i % 40 != 0 && !HasPart( c, parts ) ) continue;
			if ( GmcSwep.Give( player, c ) ) { ok++; s += c + " "; }
		}
		return "given " + ok + ": " + s;
	}

	/// <summary>Physics parts and masses of models under models/weapons/, comma-separated names without ".mdl".</summary>
	public static string Masses( string models )
	{
		var s = "";
		foreach ( var n in models.Split( ',' ) )
		{
			if ( n == "" ) continue;
			var m = Model.Load( "mount://gmod/models/weapons/" + n + ".mdl.vmdl" );
			s += n + " error=" + m.IsError + " parts=" + ( m.Physics is null ? -1 : m.Physics.Parts.Count );
			if ( m.Physics is not null ) foreach ( var part in m.Physics.Parts ) s += " mass=" + part.Mass;
			s += "\n";
		}
		return s;
	}

	/// <summary>Gives every class containing one of the comma-separated parts.</summary>
	public static string Give( string parts )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		int ok = 0;
		foreach ( var c in GmcWeapons.State.AllClasses.ToList() ) if ( HasPart( c, parts ) && GmcSwep.Give( player, c ) ) ok++;
		return "given " + ok;
	}

	public static string Traces()
	{
		var scene = Game.ActiveScene;
		var p = scene.GetAllComponents<Player>().FirstOrDefault();
		if ( p is null ) return "no player";
		var eye = p.EyeTransform.Position;
		var s = "down: " + Describe( scene.Trace.Ray( eye, eye + Vector3.Down * 500 ).IgnoreGameObjectHierarchy( p.GameObject ).Run() );
		s += "\nstatic down: " + Describe( scene.Trace.Ray( eye, eye + Vector3.Down * 500 ).IgnoreDynamic().IgnoreGameObjectHierarchy( p.GameObject ).Run() );
		for ( int i = 0; i < 4; i++ )
		{
			var d = Rotation.FromYaw( i * 90 ).Forward;
			s += "\nyaw " + ( i * 90 ) + ": " + Describe( scene.Trace.Ray( eye, eye + d * 8000 ).IgnoreGameObjectHierarchy( p.GameObject ).Run() );
		}
		// At the NPC, if one is spawned.
		foreach ( var n in scene.GetAllComponents<Sandbox.Npcs.BaseNpc>() )
		{
			var at = n.WorldPosition + Vector3.Up * 40;
			s += "\nnpc: " + Describe( scene.Trace.Ray( eye, at ).IgnoreGameObjectHierarchy( p.GameObject ).Run() );
			s += "\nnpc hitboxes: " + Describe( scene.Trace.Ray( eye, at ).UseHitboxes().IgnoreGameObjectHierarchy( p.GameObject ).Run() );
			s += "\nnpc static: " + Describe( scene.Trace.Ray( eye, at ).IgnoreDynamic().IgnoreGameObjectHierarchy( p.GameObject ).Run() );
		}
		return s;
	}
}

/// <summary>
/// Fires weapons at an NPC and reports what it did to the world: NPC health, reserve ammo, explosions, new
/// entities, errors. Plans are "class:button:hold:wait:distance" separated by spaces.
/// </summary>
public sealed class GmcEffectRun
{
	public readonly List<string> Plan = new();
	public readonly List<string> Results = new();
	public int Index = -1, Phase, ErrorsAt, BoomsAt, TracersAt;
	public double T0, AmmoAt, Hold, Wait;
	public int Button;
	public string Class = "", Made = "";
	public bool Running, Done;
	public Vector3 Home;
	public GameObject Wall;
}

public sealed class GmcEffectTester : Component
{
	public static readonly GmcEffectRun Run = new();

	/// <summary>Runs a plan on the local player; add ":wall" to an entry for a test wall. Button 3 fires while aiming. Then poll Report().</summary>
	public static string Start( string plan )
	{
		var player = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();
		if ( player is null ) return "no player";
		var r = Run;
		r.Plan.Clear(); r.Results.Clear();
		foreach ( var p in plan.Split( ' ' ) ) if ( p != "" ) r.Plan.Add( p );
		r.Index = -1; r.Phase = 0; r.Done = false; r.Running = true;
		r.Home = player.WorldPosition;
		GmcWeapons.State.KillHeldAt = Time.Now;   // a tested weapon must not kill the tester
		if ( player.GameObject.Components.Get<GmcEffectTester>() is null ) player.GameObject.Components.Create<GmcEffectTester>();
		return "started " + r.Plan.Count;
	}


	public static string Report() => ( Run.Done ? "done" : "running " + ( Run.Index + 1 ) + "/" + Run.Plan.Count ) + "\n" + string.Join( "\n", Run.Results );

	/// <summary>The last NPC goes too: a wounded one would shoot the tester, whose health is back to normal now.</summary>
	static void End( Player player )
	{
		Run.Running = false; Run.Done = true;
		foreach ( var n in Game.ActiveScene.GetAllComponents<Sandbox.Npcs.BaseNpc>().ToList() ) n.GameObject.Destroy();
		player.Health = player.MaxHealth;
	}

	static double AmmoOf( GameObject player )
	{
		double n = 0;
		if ( GmcWeapons.State.Ammo.TryGetValue( player, out var d ) ) foreach ( var v in d.Values ) n += v;
		foreach ( var i in GmcWeapons.State.Insts.Values ) if ( i.ClassName == Run.Class && i.Clip1 > 0 ) n += i.Clip1;
		return n;
	}

	protected override void OnUpdate()
	{
		var r = Run;
		if ( !r.Running ) return;
		var player = GetComponent<Player>();
		player.Health = 100000;
		GmcWeapons.State.KillHeldAt = Time.Now;
		var st = GmcWeapons.State;
		double now = Time.Now;
		// Keep aiming at the NPC's chest: it walks about.
		if ( r.Phase >= 1 && r.Phase <= 3 )
			foreach ( var n in Scene.GetAllComponents<Sandbox.Npcs.BaseNpc>() )
				GetComponent<PlayerController>().EyeAngles = Rotation.LookAt( ( n.WorldPosition + Vector3.Up * 45f - player.EyeTransform.Position ).Normal ).Angles();
		if ( r.Phase == 0 )
		{
			st.ForceAttack1 = false; st.ForceAttack2 = false;
			if ( ++r.Index >= r.Plan.Count ) { End( player ); return; }
			var p = r.Plan[r.Index].Split( ':' );
			var inv = System.Globalization.CultureInfo.InvariantCulture;
			r.Class = p[0]; r.Button = int.Parse( p[1] ); r.Hold = double.Parse( p[2], inv ); r.Wait = double.Parse( p[3], inv );
			player.WorldPosition = r.Home;
			GmcProbe.SpawnNpcAhead( float.Parse( p[4], inv ) );
			if ( r.Wall is not null && r.Wall.IsValid() ) r.Wall.Destroy();
			if ( p.Length > 5 )
			{
				// A wall within reach, for things that are stuck on one. It counts as map geometry.
				r.Wall = new GameObject( true, "test wall" );
				var fwd = player.EyeTransform.Rotation.Forward.WithZ( 0 ).Normal;
				r.Wall.WorldPosition = player.WorldPosition + fwd * 45f + Vector3.Up * 50f;
				r.Wall.WorldRotation = Rotation.LookAt( fwd );
				r.Wall.Components.Create<BoxCollider>().Scale = new Vector3( 8, 60, 100 );
				r.Wall.Tags.Add( "world" );
			}
			LuaSwep w = null;
			foreach ( var s in player.GetComponentsInChildren<LuaSwep>( true ) ) if ( s.LuaClass == r.Class ) w = s;
			if ( w is null ) { r.Results.Add( r.Plan[r.Index] + ": not in the inventory" ); return; }
			r.ErrorsAt = GmcState.Box.Errors.Count;
			GetComponent<PlayerInventory>().SwitchWeapon( w );
			r.T0 = now; r.Phase = 1;
		}
		else if ( r.Phase == 1 && now - r.T0 > ( r.Button == 3 ? 4.5 : 2.5 ) )
		{
			for ( int id = 1; id <= st.AmmoNames.Count; id++ ) GmcWeapons.SetReserve( GameObject, id, 30 );   // also for ammo the addon doesn't give
			r.AmmoAt = AmmoOf( GameObject ); r.BoomsAt = GmcWorld.State.Explosions; r.TracersAt = GmcWorld.State.Tracers; r.Made = "";
			if ( r.Button == 3 ) st.ForceAttack2 = true;
			r.T0 = now; r.Phase = 2;
		}
		else if ( r.Phase == 2 && now - r.T0 > ( r.Button == 3 ? 2.0 : 0.1 ) )
		{
			if ( r.Button != 2 ) st.ForceAttack1 = true;
			if ( r.Button != 1 ) st.ForceAttack2 = true;
			r.T0 = now; r.Phase = 3;
		}
		else if ( r.Phase >= 3 )
		{
			foreach ( var i in GmcEnts.State.Insts.Values )
				if ( i.Spawned && !r.Made.Contains( i.ClassName ) ) r.Made += i.ClassName + " v=" + (int)( i.Ent.Go.Components.Get<Rigidbody>()?.Velocity.Length ?? -1f ) + " ";
			if ( r.Phase == 3 && now - r.T0 > r.Hold ) { st.ForceAttack1 = false; st.ForceAttack2 = false; r.T0 = now; r.Phase = 4; }
			else if ( r.Phase == 4 && now - r.T0 > r.Wait )
			{
				int errs = GmcState.Box.Errors.Count - r.ErrorsAt;
				string first = "";
				if ( errs > 0 ) { first = GmcState.Box.Errors[r.ErrorsAt].Replace( "\n", " / " ); if ( first.Length > 260 ) first = first.Substring( 0, 260 ); }
				r.Results.Add( r.Plan[r.Index] + ": npc=" + GmcProbe.NpcHealth() + " ammo " + r.AmmoAt + "->" + AmmoOf( GameObject ) + " booms=" + ( GmcWorld.State.Explosions - r.BoomsAt )
					+ " tracers=" + ( GmcWorld.State.Tracers - r.TracersAt ) + " made=[" + r.Made.Trim() + "] errs=" + errs + ( errs > 0 ? " | " + first : "" ) );
				r.Phase = 0;
			}
		}
	}
}

/// <summary>Follows projectiles: every scripted entity's place and speed, a line per call.</summary>
public static class GmcEntWatch
{
	public static string Now()
	{
		var text = "";
		foreach ( var i in GmcEnts.State.Insts.Values )
			if ( i.Spawned && i.Ent.Alive )
				text += i.ClassName + " pos=" + i.Ent.Go.WorldPosition + " v=" + ( i.Ent.Go.Components.Get<Rigidbody>()?.Velocity ?? Vector3.Zero ) + " ang=" + i.Ent.Go.WorldRotation.Angles() + " | ";
		foreach ( var n in Game.ActiveScene.GetAllComponents<Sandbox.Npcs.BaseNpc>() ) text += "npc " + n.WorldPosition + " ";
		return text;
	}
}
