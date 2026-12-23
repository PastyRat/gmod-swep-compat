//
// Checks iron sights and scopes: draws each held Lua weapon, holds the secondary attack through the weapons' input path,
// lets go again, and reports what the sights did to the view.
//

public sealed class GmcSightRun
{
	public readonly List<LuaSwep> Todo = new();
	public readonly List<string> Results = new();
	public int Index = -1, Step, Clicks;
	public double Next;
	public bool Running;
	public string Line = "";
	public string Hold = "";        // comma-separated actions to keep pressed
}

/// <summary>Start( class prefixes ) then Report(). Hold( actions ) keeps input actions pressed until Hold( "" ), for screenshots.</summary>
public sealed class GmcSightTester : Component
{
	public static readonly GmcSightRun Run = new();

	static Player Me() => Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault();

	static void Ensure()
	{
		var go = Me().GameObject;
		if ( go.Components.Get<GmcSightTester>() is null ) go.Components.Create<GmcSightTester>();
	}

	public static string Hold( string actions ) 
	{
		Ensure();
		Run.Hold = actions;
		return "holding " + actions;
	}

	public static string Start( string prefix )
	{
		var r = Run;
		r.Todo.Clear(); r.Results.Clear();
		foreach ( var part in prefix.Split( ',' ) )
			foreach ( var s in Me().GetComponentsInChildren<LuaSwep>( true ) )
				if ( s.LuaClass.StartsWith( part ) && !r.Todo.Contains( s ) ) r.Todo.Add( s );
		r.Index = -1; r.Step = 0; r.Next = 0; r.Running = true; r.Hold = "";
		Ensure();
		return "testing " + r.Todo.Count + " weapons";
	}

	public static string Report() => ( Run.Running ? "running " + ( Run.Index + 1 ) + "/" + Run.Todo.Count : "done" ) + "\n" + string.Join( "\n", Run.Results );

	/// <summary>What the held weapon's sights are doing now.</summary>
	public static string Now()
	{
		var w = Me().GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		return w is null ? "no Lua weapon in hand" : w.LuaClass + " " + State( w ) + " camera=" + Me().Scene.Camera.FieldOfView.ToString( "F1" ) + " screen=" + Screen.Width + "x" + Screen.Height
			+ " turn=" + w.LookTurn.ToString( "F2" ) + " look=" + Me().Controller.LookSensitivity.ToString( "F2" ) + " errors=" + string.Join( ",", GmcSwep.Inst( w ).ClientErrors.Select( e => e.Key + ":" + e.Value ) );
	}

	static string State( LuaSwep w )
	{
		var look = GmcLooks.Of( w );
		var a = w.LookSightRot.Angles();
		return "fov=" + w.LookAim.ToString( "F1" ) + " pos=" + w.LookSightPos.x.ToString( "F1" ) + "," + w.LookSightPos.y.ToString( "F1" ) + "," + w.LookSightPos.z.ToString( "F1" )
			+ " ang=" + a.pitch.ToString( "F1" ) + "," + a.yaw.ToString( "F1" ) + "," + a.roll.ToString( "F1" ) + ( w.LookHide ? " hidden" : "" ) + ( w.LookCross ? " crosshair" : "" ) + " hud=" + ( look.Hud?.Count ?? 0 )
			+ Missing( look );
	}

	/// <summary>A field or networked value ("nw:Name") of the held weapon, on the server's and on the client's instance.</summary>
	public static string Field( string name )
	{
		var w = Me().GetComponent<PlayerInventory>()?.ActiveWeapon as LuaSwep;
		if ( w is null ) return "no Lua weapon in hand";
		var s = GmcSwep.Inst( w );
		var key = name.StartsWith( "nw:" ) ? "_nw_" + name.Substring( 3 ) : name;
		return name + " server=" + LuaOps.ToStringRaw( s.Ent.Fields.RawGetStr( key ) ) + " client=" + LuaOps.ToStringRaw( s.Client?.Fields.RawGetStr( key ) );
	}

	static string Missing( GmcLook look )
	{
		var s = "";
		if ( look.Hud is not null ) foreach ( var op in look.Hud ) if ( op.Tex != "" && GmcDraw.Load( op.Tex ) is null ) s += " MISSING:" + op.Tex;
		return s;
	}

	protected override void OnUpdate()
	{
		var r = Run;
		Keys( r.Running ? ( r.Step == 1 || r.Step == 3 ? "attack2" : "" ) : r.Hold );
		if ( !r.Running ) return;
		if ( Time.Now < r.Next && r.Next - Time.Now < 10 ) return;
		Advance( r );
	}

	/// <summary>
	/// Presses, holds and releases actions. Input.SetAction is no use here: the engine rebuilds its input every frame, and
	/// weapons updated before this component wouldn't see it. Every weapon updates once between two calls of this.
	/// </summary>
	static void Keys( string want )
	{
		var st = GmcWeapons.State;
		var now = want == "" ? "" : "," + want + ",";
		st.TestPressed = Only( now, st.TestDown );
		st.TestReleased = Only( st.TestDown, now );
		st.TestDown = now;
	}

	/// <summary>The keys of one list that aren't in the other.</summary>
	static string Only( string keys, string other )
	{
		var s = "";
		foreach ( var k in keys.Split( ',' ) ) if ( k != "" && !other.Contains( "," + k + "," ) ) s += "," + k + ",";
		return s;
	}

	static void Advance( GmcSightRun r )
	{
		if ( r.Index >= 0 && r.Index < r.Todo.Count && r.Todo[r.Index].IsValid() )
		{
			var w = r.Todo[r.Index];
			if ( r.Step == 0 ) { r.Line = w.LuaClass + ": rest " + State( w ); r.Step = 1; r.Next = Time.Now + 0.5; return; }
			if ( r.Step == 1 ) { r.Line += " | held " + State( w ); r.Step = 2; r.Next = Time.Now + 0.45; return; }
			// Still zoomed in after letting go: a sight that a click turns on. Click until it is off again (some scopes have several steps).
			if ( r.Step == 2 && w.LookAim < 74.9f && r.Clicks < 4 ) { if ( r.Clicks++ == 0 ) r.Line += " (toggles)"; r.Step = 3; r.Next = Time.Now + 0.15; return; }
			if ( r.Step == 3 ) { r.Line += " | click " + State( w ); r.Step = 2; r.Next = Time.Now + 0.45; return; }
			var bad = GmcSwep.Inst( w )?.ClientErrors;
			r.Results.Add( r.Line + " | after " + State( w ) + ( bad is not null && bad.Count > 0 ? " | ERRORS " + string.Join( ",", bad.Keys ) : "" ) );
		}
		r.Index++;
		r.Step = 0; r.Clicks = 0;
		if ( r.Index >= r.Todo.Count ) { r.Running = false; return; }
		if ( r.Todo[r.Index].IsValid() ) Me().GetComponent<PlayerInventory>().SwitchWeapon( r.Todo[r.Index] );
		r.Next = Time.Now + 1.1;
	}
}
