//
// Tells the host, once a game, that their addons were packaged by a picker that is too old for this version.
//
// Every picker writes its version into addons.json, next to each addon it packaged. (The version at the top of that file
// is the last picker that saved it, also when it left some addons as they were, so it is not looked at.)
//

public sealed class GmcPickerState
{
	public GameObject Box;       // the message while it is on screen
	public float Until;
	public int Old = -1;         // addons found too old at the last check; -1: not checked, or no list
}

public static class GmcPicker
{
	/// <summary>
	/// The oldest picker whose packages have everything this version uses. Raise it by hand, and only when a release really
	/// needs newly packaged addons: older packages must go on working, this only says that something is missing.
	/// 0.1.6 marks files that have a faster C# version (GmcArc9) and lists see-through sight glass.
	/// </summary>
	public static readonly string Needed = "0.1.6";
	public static readonly GmcPickerState State = new GmcPickerState();
	const float Seconds = 15f;
	const string Page = "github.com/PastyRat/gmod-swep-compat/releases";      // as in README.md

	/// <summary>Once the addons have loaded, on the host.</summary>
	public static void Check()
	{
		Hide();
		State.Old = -1;
		if ( !FileSystem.Data.FileExists( "gmodcompat/addons.json" ) ) return;
		State.Old = CountOld( FileSystem.Data.ReadAllText( "gmodcompat/addons.json" ) );
		if ( State.Old == 0 ) return;
		Log.Warning( "[gmodcompat] " + Title() + " " + Advice() + " " + Page );
		Show();
	}

	public static void Update()
	{
		if ( State.Box is not null && Time.Now > State.Until ) Hide();
	}

	static string Title() => ( State.Old == 1 ? "One of your GMod addons was" : State.Old + " of your GMod addons were" ) + " packaged by an old picker.";
	static string Advice() => "They still work, but miss some fixes and speed-ups. Close s&box, download the new picker and click Apply changes. The link is on this addon's Workshop page, or go to:";

	/// <summary>How many addons that are switched on were packaged by a picker older than Needed.</summary>
	public static int CountOld( string json )
	{
		// Three spaces: an addon's own entry (one at the top of the file). Quotes in a title are escaped, so it can't look like this.
		const string mark = "\n   \"translator\": \"";
		int old = 0, from = 0;
		while ( json is not null )
		{
			int at = json.IndexOf( mark, from, System.StringComparison.Ordinal );
			if ( at < 0 ) break;
			int start = at + mark.Length, end = json.IndexOf( '"', start );
			if ( end < 0 ) break;
			bool off = json.Substring( from, at - from ).Contains( "\n   \"enabled\": false" );
			if ( !off && Older( json.Substring( start, end - start ), Needed ) ) old++;
			from = end;
		}
		return old;
	}

	/// <summary>Whether version a ("0.1.4") comes before b. Parts that aren't numbers count as 0.</summary>
	public static bool Older( string a, string b )
	{
		var x = a.Split( '.' ); var y = b.Split( '.' );
		for ( int i = 0; i < x.Length || i < y.Length; i++ )
		{
			int m = Part( x, i ), n = Part( y, i );
			if ( m != n ) return m < n;
		}
		return false;
	}

	static int Part( string[] v, int i ) => i < v.Length && int.TryParse( v[i], out var n ) ? n : 0;

	static void Hide()
	{
		if ( State.Box is not null && State.Box.IsValid() ) State.Box.Destroy();
		State.Box = null;
	}

	static void Show()
	{
		var go = new GameObject( true, "gmod_picker_notice" );
		go.NetworkMode = GmcK.NoNet;
		go.Flags |= GmcK.NotSaved;
		var screen = go.Components.Create<ScreenPanel>();
		screen.ZIndex = 200;
		State.Box = go;
		State.Until = Time.Now + Seconds;
		var root = screen.GetPanel();
		if ( root is null ) return;
		var box = new Sandbox.UI.Panel();
		box.Parent = root;
		Set( box, "position: absolute; top: 90px; left: 50%; width: 640px; margin-left: -320px; padding: 18px 24px; flex-direction: column; background-color: rgba( 18, 20, 24, 0.94 ); border-left: 5px solid #ffb02e; border-radius: 6px; pointer-events: none;" );
		Line( box, Title(), "font-size: 22px; font-weight: 700; color: white;" );
		Line( box, Advice(), "font-size: 17px; color: #d5d9e0; margin-top: 6px;" );
		Line( box, Page, "font-size: 17px; font-weight: 600; color: #ffc766; margin-top: 6px;" );
	}

	static void Line( Sandbox.UI.Panel box, string text, string style )
	{
		var l = new Sandbox.UI.Label();
		l.Parent = box;
		l.Text = text;
		Set( l, style );
	}

	static void Set( Sandbox.UI.Panel p, string style )
	{
		foreach ( var part in style.Split( ';' ) )
		{
			int colon = part.IndexOf( ':' );
			if ( colon > 0 ) p.Style.Set( part.Substring( 0, colon ).Trim(), part.Substring( colon + 1 ).Trim() );
		}
	}
}
