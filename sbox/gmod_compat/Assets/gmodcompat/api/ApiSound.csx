//
// Sounds: sound.Add scripts, sound.Play, CreateSound and EmitSound, all resolved the same way.
// A name is either a sound file ("weapons/ak47/ak47-1.wav", played from the GMod mount) or a sound script
// registered with sound.Add (M9K's "an94.single" etc.), which picks one of its files and scales volume/pitch.
// Function ids 700-749.
//

/// <summary>One sound.Add entry.</summary>
public sealed class GmcSoundDef
{
	public readonly List<string> Files = new();
	public double VolMin = 1, VolMax = 1, PitchMin = 100, PitchMax = 100;
}

/// <summary>One view-model sequence's sound events (from the packager's vm_events.txt).</summary>
public sealed class GmcSeqSounds
{
	public double Duration = 1;
	public readonly List<double> Cycles = new();
	public readonly List<string> Names = new();
}

/// <summary>A view model's sequences by activity (from the packager's 'Q' lines), for SendWeaponAnim.</summary>
public sealed class GmcVmActs
{
	public readonly Dictionary<string, List<string>> ByAct = new();   // ACT_VM_* name -> sequence names (lower case)
	public readonly Dictionary<string, double> Durations = new();     // sequence -> seconds
	public readonly Dictionary<string, string> ActOf = new();         // sequence -> ACT_VM_* name ("-" for none)
	public bool Complete;                                              // the table lists every sequence ('C' line): others don't exist
}

public sealed class GmcSoundState
{
	public readonly Dictionary<string, GmcVmActs> VmActs = new();        // model path -> sequences by activity
	public readonly Dictionary<string, Dictionary<string, GmcSeqSounds>> VmEvents = new();   // model path -> sequence -> sounds
	public readonly Dictionary<string, GmcSoundDef> Scripts = new();   // lower-case name -> entry
	public readonly HashSet<string> Missing = new();                     // names already reported as unresolvable
	public readonly Dictionary<string, SoundEvent> Events = new();       // file path -> runtime event wrapping it
	public int Played, Failed;
	public readonly List<string> Recent = new();   // tests: the last names played
}

public static class GmcSound
{
	public static readonly GmcSoundState State = new();

	public const int SoundAdd = 700, SoundPlay = 701, CreateSoundFn = 702, SndPlay = 703, SndPlayEx = 704, SndStop = 705, SndVolume = 706,
		SndPitch = 707, SndIsPlaying = 708, SndNoop = 709, EntEmit = 710, SoundGetProps = 711, SndLevel = 712;

	static void F( LuaTable t, LuaEnv env, string name, int id ) => t.RawSet( name, new GmcNative( env, id, name ) );
	static object[] R( object v ) => new object[] { v };

	public static void Install( LuaEnv env )
	{
		var g = env.G;
		if ( g.RawGetStr( "sound" ) is not LuaTable snd ) { snd = new LuaTable(); g.RawSet( "sound", snd ); }
		F( snd, env, "Add", SoundAdd );
		F( snd, env, "Play", SoundPlay );
		F( snd, env, "PlayFile", SndNoop );
		F( snd, env, "EmitHint", SndNoop );      // tells NPCs about a danger
		F( snd, env, "GetProperties", SoundGetProps );
		F( g, env, "CreateSound", CreateSoundFn );
		LoadVmEvents();
	}

	/// <summary>
	/// Reads every addon's vm_events.txt (view-model animation sound events, written by the packager). One small
	/// method per row on purpose: Breen compiles a method after a few calls but never in the middle of a loop, so
	/// as one long method this took 300 ms the first time instead of 30.
	/// </summary>
	public static void LoadVmEvents()
	{
		State.VmEvents.Clear();
		State.VmActs.Clear();
		if ( !FileSystem.Data.FileExists( "gmodcompat/index.txt" ) ) return;
		foreach ( var line in FileSystem.Data.ReadAllText( "gmodcompat/index.txt" ).Split( '\n' ) )
		{
			if ( !line.StartsWith( "A\t" ) ) continue;
			var path = "gmodcompat/addons/" + line.Split( '\t' )[1] + "/vm_events.txt";
			if ( !FileSystem.Data.FileExists( path ) ) continue;
			string model = null;
			foreach ( var row in FileSystem.Data.ReadAllText( path ).Split( '\n' ) ) model = VmEventRow( row, model );
		}
	}

	/// <summary>One row of vm_events.txt. Returns the model the next rows belong to.</summary>
	static string VmEventRow( string row, string modelKey )
	{
		var p = row.Split( '\t' );
		if ( p.Length == 2 && p[0] == "M" )
		{
			if ( !State.VmEvents.ContainsKey( p[1] ) ) State.VmEvents[p[1]] = new Dictionary<string, GmcSeqSounds>();
			return p[1];
		}
		if ( modelKey is null ) return null;
		if ( p.Length == 4 && p[0] == "S" ) State.VmEvents[modelKey][p[1]] = VmSounds( p[2], p[3] );
		else if ( ( p.Length == 4 && p[0] == "Q" ) || row.Trim() == "C" )
		{
			if ( !State.VmActs.TryGetValue( modelKey, out var acts ) ) { acts = new GmcVmActs(); State.VmActs[modelKey] = acts; }
			if ( p.Length != 4 ) { acts.Complete = true; return modelKey; }
			if ( !acts.ByAct.TryGetValue( p[2], out var list ) ) { list = new List<string>(); acts.ByAct[p[2]] = list; }
			list.Add( p[1] );
			acts.ActOf[p[1]] = p[2];
			acts.Durations[p[1]] = VmDuration( p[3] );
		}
		return modelKey;
	}

	static double VmDuration( string text ) =>
		double.TryParse( text, GmcK.FloatStyle, System.Globalization.CultureInfo.InvariantCulture, out var d ) && d > 0 ? d : 1;

	static GmcSeqSounds VmSounds( string duration, string events )
	{
		var seq = new GmcSeqSounds();
		seq.Duration = VmDuration( duration );
		foreach ( var ev in events.Split( ';' ) )
		{
			int eq = ev.IndexOf( '=' );
			if ( eq <= 0 ) continue;
			if ( !double.TryParse( ev.Substring( 0, eq ), GmcK.FloatStyle, System.Globalization.CultureInfo.InvariantCulture, out var cyc ) ) continue;
			seq.Cycles.Add( cyc ); seq.Names.Add( ev.Substring( eq + 1 ) );
		}
		return seq;
	}

	/// <summary>A view model's sequences by activity, or null.</summary>
	public static GmcVmActs VmActs( string model )
	{
		if ( model is null ) return null;
		return State.VmActs.TryGetValue( model, out var m ) ? m : null;
	}

	/// <summary>The sound events of a view model's sequence, or null.</summary>
	public static GmcSeqSounds SeqSounds( string model, string seq )
	{
		if ( model is null || seq is null ) return null;
		if ( !State.VmEvents.TryGetValue( model, out var m ) ) return null;
		return m.TryGetValue( seq.ToLowerInvariant(), out var s ) ? s : null;
	}

	/// <summary>Entities' EmitSound goes here (registered by GmcWorld for every entity).</summary>
	public static GmcNative EmitFn( LuaEnv env ) => new GmcNative( env, EntEmit, "EmitSound" );

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		switch ( id )
		{
			case 700 /*SoundAdd*/:
			{
				if ( LuaOps.At( a, 0 ) is not LuaTable t ) return LuaOps.Empty;
				var name = t.RawGetStr( "name" ) is string n ? n.ToLowerInvariant() : null;
				if ( name is null ) return LuaOps.Empty;
				var d = new GmcSoundDef();
				var s = t.RawGetStr( "sound" );
				if ( s is string one ) d.Files.Add( one );
				else if ( s is LuaTable many ) for ( int i = 1; many.RawGetInt( i ) is string fi; i++ ) d.Files.Add( fi );
				var vol = t.RawGetStr( "volume" ); var pit = t.RawGetStr( "pitch" );
				d.VolMin = RangeAt( vol, 1, 1 ); d.VolMax = RangeAt( vol, 2, d.VolMin );
				d.PitchMin = RangeAt( pit, 1, 100 ); d.PitchMax = RangeAt( pit, 2, d.PitchMin );
				State.Scripts[name] = d;
				return LuaOps.Empty;
			}
			case 701 /*SoundPlay*/:
			{
				// sound.Play( name, pos, level, pitch, volume )
				var pos = LuaOps.At( a, 1 ) is LuaVec v ? new Vector3( (float)v.X, (float)v.Y, (float)v.Z ) : Vector3.Zero;
				Play( pos, null, LuaOps.At( a, 0 ) as string, GmcMath.Num( a, 3, 100 ), GmcMath.Num( a, 4, 1 ) );
				return LuaOps.Empty;
			}
			case 710 /*EntEmit*/:
			{
				// ent:EmitSound( name, level, pitch, volume, channel )
				if ( LuaOps.At( a, 0 ) is LuaEntity e && e.Alive ) Play( e.Go.WorldPosition, e.Go, LuaOps.At( a, 1 ) as string, GmcMath.Num( a, 3, 100 ), GmcMath.Num( a, 4, 1 ) );
				return LuaOps.Empty;
			}
			case 711 /*SoundGetProps*/:
			{
				var name = LuaOps.At( a, 0 ) as string;
				if ( name is null || !State.Scripts.TryGetValue( Clean( name ).ToLowerInvariant(), out var d ) ) return R( null );
				var t = new LuaTable();
				t.RawSet( "name", name );
				t.RawSet( "sound", d.Files.Count == 1 ? d.Files[0] : (object)ListTable( d.Files ) );
				t.RawSet( "volume", d.VolMax ); t.RawSet( "pitch", d.PitchMax ); t.RawSet( "level", 75.0 ); t.RawSet( "channel", 0.0 );
				return R( t );
			}
			case 702 /*CreateSoundFn*/:
			{
				// CreateSound( ent, name ): an object with Play/Stop/ChangeVolume/...; plays on demand.
				var o = new LuaTable();
				o.RawSet( "\u0001ent", LuaOps.At( a, 0 ) );
				o.RawSet( "\u0001name", LuaOps.At( a, 1 ) );
				o.RawSet( "\u0001vol", 1.0 ); o.RawSet( "\u0001pitch", 100.0 );
				F( o, f.Env, "Play", SndPlay ); F( o, f.Env, "PlayEx", SndPlayEx ); F( o, f.Env, "Stop", SndStop ); F( o, f.Env, "FadeOut", SndStop );
				F( o, f.Env, "ChangeVolume", SndVolume ); F( o, f.Env, "ChangePitch", SndPitch ); F( o, f.Env, "IsPlaying", SndIsPlaying );
				F( o, f.Env, "SetSoundLevel", SndNoop ); F( o, f.Env, "SetDSP", SndNoop ); F( o, f.Env, "GetSoundLevel", SndLevel );
				F( o, f.Env, "GetVolume", SndVolume ); F( o, f.Env, "GetPitch", SndPitch );
				return R( o );
			}
			case 703 /*SndPlay*/: case 704 /*SndPlayEx*/:
			{
				if ( LuaOps.At( a, 0 ) is not LuaTable o ) return LuaOps.Empty;
				if ( id == 704 /*SndPlayEx*/ ) { o.RawSet( "\u0001vol", GmcMath.Num( a, 1, 1 ) ); o.RawSet( "\u0001pitch", GmcMath.Num( a, 2, 100 ) ); }
				if ( o.RawGetStr( "\u0001h" ) is SoundHandle old && old.IsValid() ) old.Stop( 0 );
				var e = o.RawGetStr( "\u0001ent" ) as LuaEntity;
				var go = e is not null && e.Alive ? e.Go : null;
				var h = Play( go?.WorldPosition ?? Vector3.Zero, go, o.RawGetStr( "\u0001name" ) as string, (double)o.RawGetStr( "\u0001pitch" ), (double)o.RawGetStr( "\u0001vol" ) );
				o.RawSet( "\u0001h", h );
				return LuaOps.Empty;
			}
			case 705 /*SndStop*/:
			{
				if ( LuaOps.At( a, 0 ) is LuaTable o && o.RawGetStr( "\u0001h" ) is SoundHandle h && h.IsValid() ) h.Stop( (float)GmcMath.Num( a, 1, 0 ) );
				return LuaOps.Empty;
			}
			case 706 /*SndVolume*/: case 707 /*SndPitch*/:
			{
				if ( LuaOps.At( a, 0 ) is not LuaTable o ) return R( 0.0 );
				var key = id == 706 /*SndVolume*/ ? "\u0001vol" : "\u0001pitch";
				if ( f.FnName.StartsWith( "Get" ) ) return R( o.RawGetStr( key ) );
				double v = GmcMath.Num( a, 1, id == 706 /*SndVolume*/ ? 1 : 100 );
				o.RawSet( key, v );
				if ( o.RawGetStr( "\u0001h" ) is SoundHandle h && h.IsValid() )
				{
					if ( id == 706 /*SndVolume*/ ) h.Volume = (float)v; else h.Pitch = (float)( v / 100 );
				}
				return LuaOps.Empty;
			}
			case 708 /*SndIsPlaying*/:
			{
				// Braces: an unbraced pattern variable would share the switch block's scope with the other cases.
				bool playing = LuaOps.At( a, 0 ) is LuaTable po && po.RawGetStr( "\u0001h" ) is SoundHandle ph && ph.IsValid() && ph.IsPlaying;
				return R( LuaOps.Bool( playing ) );
			}
			case 712 /*SndLevel*/: return R( 75.0 );
			default: return LuaOps.Empty;
		}
	}

	static LuaTable ListTable( List<string> items )
	{
		var t = new LuaTable();
		for ( int i = 0; i < items.Count; i++ ) t.SetInt( i + 1, items[i] );
		return t;
	}

	/// <summary>A volume/pitch field is a number or { min, max }: element i (1 = min, 2 = max), or def.</summary>
	static double RangeAt( object v, int i, double def )
	{
		if ( v is double d ) return d;
		if ( v is LuaTable t && t.RawGetInt( i ) is double x ) return x;
		return def;
	}

	/// <summary>Source sound names may start with flag characters (^ ) ( * # ~ &lt; &gt; @ ! ?) and use backslashes.</summary>
	static string Clean( string name )
	{
		int i = 0;
		while ( i < name.Length && "^)(*#~<>@!?".IndexOf( name[i] ) >= 0 ) i++;
		return name.Substring( i ).Replace( '\\', '/' );
	}

	/// <summary>Plays a sound file or sound script at a position (following go when given). Returns the handle or null.</summary>
	public static SoundHandle Play( Vector3 pos, GameObject go, string name, double pitch = 100, double volume = 1 )
	{
		if ( name is null || name == "" || GmcWeapons.State.Client ) return null;      // a weapon's client side: the server's run plays it
		if ( State.Recent.Count >= 40 ) State.Recent.RemoveAt( 0 );
		State.Recent.Add( name );
		var path = Clean( name );
		// Sound scripts may point at other scripts; follow a few levels.
		for ( int depth = 0; depth < 4 && State.Scripts.TryGetValue( path.ToLowerInvariant(), out var d ); depth++ )
		{
			if ( d.Files.Count == 0 ) return null;
			path = Clean( d.Files[Game.Random.Int( 0, d.Files.Count - 1 )] );
			volume *= Game.Random.Float( (float)d.VolMin, (float)d.VolMax );
			pitch = pitch * Game.Random.Float( (float)d.PitchMin, (float)d.PitchMax ) / 100;
		}
		var at = go is not null && go.IsValid() ? go.WorldPosition : pos;
		if ( !path.Contains( "/" ) && !path.EndsWith( ".wav" ) && !path.EndsWith( ".mp3" ) && !path.EndsWith( ".ogg" ) )
		{
			// Not ours: maybe a GMod/HL2 sound script the mount registered as an event.
			var mh = PlayFile( path, true, at, volume, pitch );
			if ( mh is not null ) { Share( path, true, at, volume, pitch ); return mh; }
			State.Failed++;
			if ( State.Missing.Add( path.ToLowerInvariant() ) )
			{
				var api = GmcApi.State.For( GmcState.Box.ServerEnv );
				api.Unsupported.Add( "sound script " + path );
			}
			return null;
		}
		var h = PlayFile( path, false, at, volume, pitch );
		if ( h is null ) { State.Failed++; State.Missing.Add( path ); }
		Share( path, false, at, volume, pitch );
		return h;
	}

	/// <summary>The guests hear it too, each from their own copy of the file.</summary>
	static void Share( string path, bool script, Vector3 at, double volume, double pitch )
	{
		if ( !Networking.IsActive || !Networking.IsHost ) return;
		var driver = GmcState.Box.Driver;
		if ( driver is not null && driver.IsValid() ) driver.GetComponent<GmcDriver>()?.NetSound( path, script, at, (float)volume, (float)pitch );
	}

	/// <summary>Plays one sound file of the GMod mount (or one of its sound events) on this machine.</summary>
	public static SoundHandle PlayFile( string path, bool script, Vector3 at, double volume, double pitch )
	{
		SoundHandle h;
		if ( script ) h = Sound.Play( "mount://gmod/sounds/events/" + path + ".sound", at );
		else
		{
			// Sound.Play( string ) only takes .sound event resources, so a raw mounted file is wrapped in a runtime event.
			if ( !State.Events.TryGetValue( path, out var ev ) )
			{
				ev = new SoundEvent();
				ev.Sounds = new List<SoundFile> { SoundFile.Load( "mount://gmod/sound/" + path + ".vsnd" ) };
				State.Events[path] = ev;
			}
			h = Sound.Play( ev, at );
		}
		if ( h is null || !h.IsValid() ) return null;
		State.Played++;
		h.Volume = (float)Math.Clamp( volume, 0, 4 );
		h.Pitch = (float)Math.Clamp( pitch / 100, 0.05, 4 );
		return h;
	}

	public static void Play( GameObject at, string name )
	{
		if ( at is null || !at.IsValid() ) return;
		Play( at.WorldPosition, at, name );
	}
}





