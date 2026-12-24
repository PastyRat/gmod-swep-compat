//
// Models Lua places and draws itself (ids 1207-1212): ClientsideModel, the parts a weapon base hangs on its view model,
// bone poses, sub-materials, and the frame in which a weapon's client side draws its view model.
//
// GMod draws a view model at the player's eye with a field of view of its own, and Lua puts further models at its bones.
// The engine here stretches the view model's depth instead of changing the field of view (GmcLooks.Sights). So during the
// draw hooks Lua sees the view model where Source would have it (GmcModelState.View), and what it draws there is put
// through the same stretch as the view model itself (GmcLooks.PlaceInView).
//

/// <summary>A model's bones and sequences.</summary>
public sealed class GmcSkel
{
	public Model Model;
	public string Folder = "", Skeleton = "";
	public string[] Names;
	public int[] Parents;
	public Transform[] Bind;                                                 // in the model's space
	public readonly Dictionary<string, int> Bones = new();                   // lower-case name -> number
	public readonly Dictionary<string, int> BonesAsked = new();              // name as Lua wrote it -> number, or -1
	public readonly Dictionary<string, string> Clips = new();                // lower-case name -> name
	public readonly Dictionary<string, Sandbox.Animation.Clip> Loaded = new();
	public readonly Dictionary<string, Sandbox.Animation.Graph> Graphs = new();
	public string[] Materials;                                               // as ent:GetMaterials() names them
	public bool SameBones;                                                   // the clips number the bones like the model
}

/// <summary>What Lua set on a model: a ClientsideModel, or the view model of a weapon (then Inst is set).</summary>
public sealed class GmcCs
{
	public GmcSwepInst Inst;
	public string Path = "";
	public Vector3 Pos, Scale = Vector3.One, MatrixAt;
	public Rotation Rot = Rotation.Identity, MatrixRot = Rotation.Identity;
	public Vector3 MatrixScale = Vector3.One;
	public bool NoDraw, Merge;
	public string Clip;                       // sequence shown; null for the pose the model was made in
	public double Cycle, Rate = 1;
	public int Skin;
	public readonly Dictionary<int, int> Body = new();
	public readonly Dictionary<int, string> SubMats = new();
	public string Mat = "";
	public Color Color = Color.White;
	public readonly Dictionary<int, Vector3> BoneScale = new();
	public LuaEntity Parent;
	public int Rev = 1, Applied;              // of everything the renderer has to be told about
	public GameObject Go, LensGo;
	public SkinnedModelRenderer R, LensR;
	public double Drawn = -1, LensDrawn = -1; // the frames it was last drawn in, and last shown a reticle in
	public readonly GmcPic Lens = new();      // what shows only through this model (the stencil)
	public int LensIndex = -1;                // which of its materials is a render target's picture
	public string LensTex;
	public string ShownClip;
	public bool Covered;                          // some of its materials are replaced on the renderer
}

/// <summary>What self.dt answers from: the entity's networked values by the names NetworkVar gave them.</summary>
public sealed class GmcDt : LuaUserdata
{
	readonly LuaEntity _ent;
	readonly LuaTable _table;
	public GmcDt( LuaEntity ent, LuaTable table ) { _ent = ent; _table = table; }

	public override object Field( object key )
	{
		Dictionary<string, string> slots = _ent.DtSlots;
		return key is string name && slots.TryGetValue( name, out var slot ) ? GmcPhys.DtGet( _ent, slot ) : null;
	}

	public override void SetField( object key, object value )
	{
		Dictionary<string, string> slots = _ent.DtSlots;
		if ( key is string name && slots.TryGetValue( name, out var slot ) ) GmcPhys.DtSet( _ent, slot, value );
		else _table.RawSet( key, value );
	}
}

/// <summary>SafeRemoveEntityDelayed.</summary>
public sealed class GmcLater
{
	public LuaEntity Ent;
	public double At;
	public bool Client;
}

public sealed class GmcModelState
{
	public SkinnedModelRenderer PosedOf;      // the view model PosedAt last looked at in this drawing, and what it found
	public Transform Posed;
	public double MaxSpeed = 4000;      // physenv's MaxVelocity: nothing physical flies faster
	public readonly List<GmcLater> Later = new();
	public readonly List<LuaEntity> All = new();
	public readonly Dictionary<string, GmcSkel> Skels = new();
	public readonly Dictionary<string, GmcSkel> SkelsAsked = new();   // the same by the path as Lua wrote it
	public readonly Dictionary<string, Material> Mats = new();
	public bool Drawing, Before;              // inside the draw hooks; inside PreDrawViewModel
	public Transform View;                    // where Source would have the view model
	public double ViewFov;                    // the field of view a cam.Start3D in PreDrawViewModel asked for, across; 0: none
	public double Frame;
	public GameObject CamGo;
	public CameraComponent Cam;               // the scopes' view
	public Texture Target;
	public double CamFov, CamUsed = -1;
	public readonly Dictionary<string, int> HookErrors = new();
}

public static class GmcModels
{
	public static readonly GmcModelState State = new GmcModelState();

	static object[] R( object v ) => new object[] { v };
	static LuaVec V( Vector3 v ) => new LuaVec( v.x, v.y, v.z );
	static Vector3 V3( LuaVec v ) => new Vector3( (float)v.X, (float)v.Y, (float)v.Z );
	static LuaAng A( Rotation r ) { var an = r.Angles(); return new LuaAng( an.pitch, an.yaw, an.roll ); }
	static Rotation Rot( LuaAng a ) => Rotation.From( (float)a.P, (float)a.Y, (float)a.R );
	static double N( object[] a, int i, double def = 0 ) => LuaOps.ToNumberObj( LuaOps.At( a, i ) ) is double d ? d : def;
	static string S( object[] a, int i ) => LuaOps.At( a, i ) is null ? "" : LuaOps.ToStringRaw( LuaOps.At( a, i ) );
	static void F( LuaTable t, LuaEnv env, string name, int id ) => t.RawSet( name, new GmcNative( env, id, name ) );

	/// <summary>Entity methods that work on any model; for things without one they give GMod's empty answers.</summary>
	public static readonly string[] ModelNames = { "GetMaterials", "GetSubMaterial", "SetSubMaterial", "SetBodyGroups", "GetBodygroupCount", "GetModelBounds", "GetModelRenderBounds", "GetRenderBounds",
		"GetChildBones", "BoneLength", "SetBonePosition", "SetBoneMatrix", "GetSequenceName", "GetSequenceCount", "GetSequenceList", "LookupPoseParameter", "GetPoseParameterName", "GetPoseParameterRange",
		"SetRenderOrigin", "SetRenderAngles", "GetRenderOrigin", "GetRenderAngles", "DisableMatrix", "GetNoDraw", "AddEffects", "RemoveEffects", "IsEffectActive", "SetLOD", "SetIK", "GetBoneMatrix", "GetAttachmentCount" };
	/// <summary>Methods that other files may define already (weapons do); those stay.</summary>
	static readonly string[] SpareNames = { "LookupSequence", "SequenceDuration", "ResetSequence", "SetSequence", "GetSequence", "ResetSequenceInfo" };
	/// <summary>What a view model has on top: its fields are looked at before the general methods.</summary>
	static readonly string[] ViewNames = { "SetPlaybackRate", "GetPlaybackRate", "SetCycle", "GetCycle", "SetMaterial", "GetMaterial", "LookupBone", "GetBoneCount", "GetBoneName", "GetBoneParent", "GetBonePosition",
		"ManipulateBoneScale", "GetManipulateBoneScale", "LookupAttachment", "GetAttachments", "GetNumBodyGroups", "GetNumPoseParameters", "SetPoseParameter", "GetPoseParameter", "SetupBones", "InvalidateBoneCache", "DrawModel", "FrameAdvance" };
	static readonly string[] MoreNames = { "GetAbsVelocity", "GetViewOffset", "GetViewOffsetDucked", "GetCurrentViewOffset", "SetViewOffset", "SetViewOffsetDucked", "SetCurrentViewOffset", "GetHands", "GetInfoNum", "GetInfo",
		"GetPreviousWeapon", "SetLaggedMovementValue", "GetLaggedMovementValue", "SetSpawnEffect", "SetLightingOriginEntity", "WorldToLocalAngles", "LocalToWorldAngles", "IsEFlagSet", "GetMoveParent",
		"GetInternalVariable", "IsSolid", "SetNotSolid", "GetSpawnFlags", "HasSpawnFlags", "GetBrushSurfaces", "GetElasticity", "GetHitboxSet", "GetHitboxSetCount", "GetHitBoxCount", "GetHitBoxBone", "GetHitBoxGroup",
		"TranslatePhysBoneToBone", "TranslateBoneToPhysBone", "EnableCustomCollisions", "SetCustomCollisionCheck", "GetTouchTrace", "SetGroundEntity", "GetViewEntity", "GetAllowWeaponsInVehicle", "GetWeaponColor",
		"GetPlayerColor", "Flashlight", "AllowFlashlight", "GetFlags", "CapabilitiesGet", "GetCurrentWeaponProficiency", "SetCurrentWeaponProficiency", "AddEntityRelationship", "SetNPCState", "SetSchedule", "ClearEnemyMemory",
		"SetLastPosition", "SetEnemy", "FireAnimationEvent", "CallOnClient" };
	static readonly string[] Globals = { "ClientsideModel", "CreateParticleSystem", "CreateParticleSystemNoEntity", "DynamicLight", "ProjectedTexture", "RecipientFilter", "UnPredictedCurTime", "RealFrameTime", "FrameNumber", "GetHUDPanel", "SafeRemoveEntity", "SafeRemoveEntityDelayed" };

	public static void Install( LuaEnv env )
	{
		foreach ( var e in State.All ) Drop( e );
		State.All.Clear(); State.Skels.Clear(); State.SkelsAsked.Clear(); State.HookErrors.Clear(); State.Later.Clear(); State.Drawing = false;
		var g = env.G;
		foreach ( var n in ModelNames ) F( GmcWorld.EntMethods, env, n, 1210 );
		foreach ( var n in SpareNames ) if ( GmcWorld.EntMethods.RawGetStr( n ) is null ) F( GmcWorld.EntMethods, env, n, 1210 );
		foreach ( var n in ViewNames ) if ( GmcWorld.EntMethods.RawGetStr( n ) is null ) F( GmcWorld.EntMethods, env, n, 1210 );
		if ( g.RawGetStr( "vgui" ) is LuaTable vgui ) { F( vgui, env, "Create", 1207 ); F( vgui, env, "CreateFromTable", 1207 ); }
		foreach ( var n in MoreNames ) if ( GmcWorld.EntMethods.RawGetStr( n ) is null ) F( GmcWorld.EntMethods, env, n, 1212 );
		foreach ( var n in Globals ) F( g, env, n, 1207 );
		F( g, env, "LocalToWorld", 1207 ); F( g, env, "WorldToLocal", 1207 );
		foreach ( var n in new[] { "MsgAll", "SuppressHostEvents", "Derma_Hook", "DrawBloom", "DrawSharpen", "DrawBokehDOF", "DrawColorModify", "DrawTexturize", "DrawMotionBlur", "DrawMaterialOverlay", "DrawToyTown", "DrawSobel", "DrawSunbeams" } )
			F( g, env, n, 124 );
		F( (LuaTable)g.RawGetStr( "util" ), env, "GetModelInfo", 1208 );
		F( (LuaTable)g.RawGetStr( "physenv" ), env, "GetPerformanceSettings", 1208 );
		F( (LuaTable)g.RawGetStr( "physenv" ), env, "SetPerformanceSettings", 1208 );
		State.MaxSpeed = 4000;
		if ( g.RawGetStr( "engine" ) is LuaTable engine ) F( engine, env, "GetDemoPlaybackTimeScale", 144 );
		if ( g.RawGetStr( "matproxy" ) is null )
		{
			var proxies = new LuaTable();
			foreach ( var n in new[] { "Add", "Init", "Call" } ) F( proxies, env, n, 124 );
			g.RawSet( "matproxy", proxies );
		}
		if ( g.RawGetStr( "ents" ) is LuaTable ents ) F( ents, env, "CreateClientProp", 1207 );
		if ( g.RawGetStr( "math" ) is LuaTable math ) math.RawSet( "Max", math.RawGetStr( "max" ) );
		F( GmcWeapons.Methods, env, "CallOnClient", 1212 );
	}

	/// <summary>The view model's own versions of the methods above.</summary>
	public static void ViewMethods( LuaTable fields, LuaEnv env )
	{
		foreach ( var n in ModelNames ) F( fields, env, n, 1211 );
		foreach ( var n in ViewNames ) F( fields, env, n, 1211 );
	}

	public static object[] Dispatch( GmcNative f, int id, object[] a )
	{
		switch ( id )
		{
			case 1207: return GlobalFn( f, a );
			case 1208: return InfoFn( f, a );
			case 1209: return DtFn( f, a );
			case 1210:
			{
				var e = Ent( a );
				return Shared( f.FnName, new GmcCs { Path = PathOf( e ), Pos = e.Alive ? e.Go.WorldPosition : Vector3.Zero, Rot = e.Alive ? e.Go.WorldRotation : Rotation.Identity }, a, e ) ?? LuaOps.Empty;
			}
			case 1211: return ViewFn( f, a );
			case 1212: return MoreFn( f, a );
		}
		return LuaOps.Empty;
	}

	static LuaEntity Ent( object[] a ) => LuaOps.At( a, 0 ) as LuaEntity ?? throw new LuaError( "bad argument #1 (Entity expected, got " + LuaOps.TypeName( LuaOps.At( a, 0 ) ) + ")" );

	static string PathOf( LuaEntity e )
	{
		if ( e.Fields.RawGetStr( "_model" ) is string m ) return m;
		return e.Swep is not null && e.Fields.RawGetStr( "WorldModel" ) is string w ? w : "";
	}

	// ---- globals ---------------------------------------------------------------------------

	static object[] GlobalFn( GmcNative f, object[] a )
	{
		switch ( f.FnName )
		{
			case "LocalToWorld":
			{
				// LocalToWorld( pos, ang, origin, originAng ): two results, the place and the angle.
				var turn = Rot( GmcMath.Ang( a, 3 ) );
				var at = V3( GmcMath.Vec( a, 2 ) ) + turn * V3( GmcMath.Vec( a, 0 ) );
				return new object[] { V( at ), A( turn * Rot( GmcMath.Ang( a, 1 ) ) ) };
			}
			case "WorldToLocal":
			{
				var back = Rot( GmcMath.Ang( a, 3 ) );
				back = back.Inverse;
				var from = V3( GmcMath.Vec( a, 0 ) ) - V3( GmcMath.Vec( a, 2 ) );
				return new object[] { V( back * from ), A( back * Rot( GmcMath.Ang( a, 1 ) ) ) };
			}
			case "ClientsideModel": case "CreateClientProp":
			{
				var e = new LuaEntity( null );
				e.Cs = new GmcCs { Path = S( a, 0 ) };
				e.ClassName = "class C_BaseFlex";
				e.Index = -1;
				State.All.Add( e );
				return R( e );
			}
			case "CreateParticleSystem": case "CreateParticleSystemNoEntity": case "ProjectedTexture": case "RecipientFilter": case "GetHUDPanel": case "Create": case "CreateFromTable":
			{
				// Source particle systems, lamps and panels have no counterpart yet: an object that says it isn't valid.
				var o = GmcApi.StubObject( f );
				F( o, f.Env, "IsValid", 129 );
				return R( o );
			}
			case "SafeRemoveEntity": case "SafeRemoveEntityDelayed":
			{
				if ( LuaOps.At( a, 0 ) is not LuaEntity gone || !gone.Alive || gone.IsPlayerEnt ) return LuaOps.Empty;
				if ( f.FnName == "SafeRemoveEntity" ) Remove( gone );
				else State.Later.Add( new GmcLater { Ent = gone, At = GmcApi.State.Now + N( a, 1 ), Client = GmcWeapons.State.Client } );
				return LuaOps.Empty;
			}
			case "DynamicLight": return R( new LuaTable() );
			case "RealFrameTime": return R( GmcApi.State.Delta );
			case "FrameNumber": return R( State.Frame );
		}
		return R( GmcApi.State.Now );
	}

	static void Remove( LuaEntity e )
	{
		if ( e.Cs is not null ) Drop( e );
		else LuaOps.Call1( GmcWorld.EntMethods.RawGetStr( "Remove" ), e );
	}

	/// <summary>self.dt: the NetworkVars by name, read and written straight.</summary>
	public static void AddDt( LuaEntity e, LuaEnv env )
	{
		var t = new LuaTable();
		var meta = new LuaTable();
		meta.RawSet( "\u0001ent", e );
		F( meta, env, "__index", 1209 ); F( meta, env, "__newindex", 1209 );
		t.Meta = meta;
		t.Source = new GmcDt( e, t );
		e.Fields.RawSet( "dt", t );
	}

	static object[] DtFn( GmcNative f, object[] a )
	{
		if ( LuaOps.At( a, 0 ) is not LuaTable t || t.Meta?.RawGetStr( "\u0001ent" ) is not LuaEntity e || LuaOps.At( a, 1 ) is not string name ) return R( null );
		Dictionary<string, string> slots = e.DtSlots;
		if ( !slots.TryGetValue( name, out var key ) ) { if ( f.FnName == "__newindex" ) t.RawSet( name, LuaOps.At( a, 2 ) ); return R( null ); }
		if ( f.FnName == "__index" ) return R( GmcPhys.DtGet( e, key ) );
		GmcPhys.DtSet( e, key, LuaOps.At( a, 2 ) );
		return LuaOps.Empty;
	}

	static object[] InfoFn( GmcNative f, object[] a )
	{
		if ( f.FnName == "SetPerformanceSettings" )
		{
			if ( ( LuaOps.At( a, 0 ) as LuaTable )?.RawGetStr( "MaxVelocity" ) is double mv ) State.MaxSpeed = mv;
			return LuaOps.Empty;
		}
		var t = new LuaTable();
		if ( f.FnName == "GetPerformanceSettings" )
		{
			t.RawSet( "MaxVelocity", State.MaxSpeed ); t.RawSet( "MaxAngularVelocity", 7200.0 ); t.RawSet( "LookAheadTimeObjectsVsWorld", 1.0 ); t.RawSet( "LookAheadTimeObjectsVsObject", 0.5 );
			t.RawSet( "MinFrictionMass", 10.0 ); t.RawSet( "MaxFrictionMass", 2500.0 ); t.RawSet( "MaxCollisionsPerObjectPerTimestep", 10.0 ); t.RawSet( "MaxCollisionChecksPerTimestep", 50000.0 );
			return R( t );
		}
		var k = Skel( S( a, 0 ) );
		if ( k is null ) return R( null );
		t.RawSet( "MaterialCount", (double)k.Materials.Length );
		t.RawSet( "SkinCount", (double)Math.Max( 1, k.Model.MaterialGroupCount ) );
		t.RawSet( "KeyValues", "" ); t.RawSet( "ModelKeyValues", "" );
		return R( t );
	}

	/// <summary>Small answers about players, weapons and entities.</summary>
	static object[] MoreFn( GmcNative f, object[] a )
	{
		var e = Ent( a );
		var p = e.IsPlayerEnt && e.Alive ? e.Go.Components.Get<Player>() : null;
		switch ( f.FnName )
		{
			case "GetAbsVelocity": return R( LuaOps.Call1( e.Fields.RawGetStr( "GetVelocity" ) ?? GmcWorld.EntMethods.RawGetStr( "GetVelocity" ), e ) );
			case "GetViewOffset": return R( new LuaVec( 0, 0, 64 ) );
			case "GetViewOffsetDucked": return R( new LuaVec( 0, 0, 28 ) );
			case "GetCurrentViewOffset": return R( new LuaVec( 0, 0, p is not null && GmcInput.Down( p, "Duck" ) ? 28 : 64 ) );
			case "CallOnClient":
				if ( e.Swep?.Client is { } mine && !GmcWeapons.State.Client ) GmcClient.Call( e.Swep, S( a, 1 ), new object[] { mine, LuaOps.At( a, 2 ) } );
				return LuaOps.Empty;
			case "GetHands": case "GetPreviousWeapon": case "GetMoveParent": return R( GmcWorld.State.Null );
			case "GetInfoNum": case "GetInfo":
			{
				// A client convar of that player: this machine's client state has them.
				var env = GmcState.Box.ClientEnv;
				LuaTable cv = null;
				if ( env is not null ) GmcApi.State.For( env ).ConVars.TryGetValue( S( a, 1 ), out cv );
				var v = cv?.RawGetStr( "_v" );
				return f.FnName == "GetInfo" ? R( v ?? "" ) : R( LuaOps.ToNumberObj( v ) is double d ? d : LuaOps.At( a, 2 ) ?? 0.0 );
			}
			case "GetLaggedMovementValue": case "GetElasticity": return R( 1.0 );
			case "WorldToLocalAngles": case "LocalToWorldAngles":
			{
				if ( !e.Alive ) return R( new LuaAng( 0, 0, 0 ) );
				var turn = Rot( GmcMath.Ang( a, 1 ) );
				var stand = Where( e ).Rotation;
				return R( A( f.FnName == "WorldToLocalAngles" ? stand.Inverse * turn : stand * turn ) );
			}
			case "IsEFlagSet": case "HasSpawnFlags": case "GetAllowWeaponsInVehicle": return R( LuaOps.False );
			case "IsSolid": return R( LuaOps.Bool( e.Alive ) );
			case "GetBrushSurfaces": return R( new LuaTable() );
			case "GetTouchTrace": return R( new LuaTable() );
			case "GetViewEntity": return R( e );
			case "GetWeaponColor": case "GetPlayerColor": return R( new LuaVec( 0.3, 0.5, 0.6 ) );
			case "GetInternalVariable": return R( null );
			case "TranslatePhysBoneToBone": case "TranslateBoneToPhysBone": return R( N( a, 1 ) );
		}
		if ( f.FnName.StartsWith( "Get" ) || f.FnName == "CapabilitiesGet" ) return R( 0.0 );
		return LuaOps.Empty;
	}

	// ---- bones and sequences ----------------------------------------------------------------

	/// <summary>A model's skeleton; null while the model isn't loaded, or doesn't exist.</summary>
	public static GmcSkel Skel( string path )
	{
		// By the path as it was written: cleaning it up costs more than the rest of a bone lookup.
		if ( path is null ) return null;
		if ( State.SkelsAsked.TryGetValue( path, out var asked ) ) return asked;
		var found = FindSkel( path );
		if ( found is not null ) State.SkelsAsked[path] = found;
		return found;
	}

	/// <summary>A bone's number by its name, any case; -1 when the model has none.</summary>
	public static int BoneOf( GmcSkel k, string name )
	{
		Dictionary<string, int> asked = k.BonesAsked;
		if ( asked.TryGetValue( name, out var i ) ) return i;
		if ( !k.Bones.TryGetValue( name.ToLowerInvariant(), out i ) ) i = -1;
		if ( asked.Count > 2000 ) asked.Clear();
		asked[name] = i;
		return i;
	}

	static GmcSkel FindSkel( string path )
	{
		path = ( path ?? "" ).Replace( '\\', '/' ).ToLowerInvariant();
		if ( path == "" ) return null;
		if ( State.Skels.TryGetValue( path, out var k ) ) return k;
		var m = GmcSwep.GetModel( path );
		if ( m is null ) return null;
		k = new GmcSkel { Model = m, Names = new string[m.BoneCount], Parents = new int[m.BoneCount], Bind = new Transform[m.BoneCount] };
		for ( int i = 0; i < m.BoneCount; i++ ) AddBone( k, m, i );
		var data = m.GetData<Source1.SourceModelAnimationData>();
		if ( data is not null && data.Clips is not null && data.Skeleton is not null )
		{
			k.Folder = data.ClipFolder; k.Skeleton = data.Skeleton;
			foreach ( var c in data.Clips ) k.Clips[c.ToLowerInvariant()] = c;
			k.SameBones = SameBones( k );
		}
		var names = new List<string>();
		foreach ( var part in m.Materials ) names.Add( MaterialPath( part ) );
		k.Materials = names.ToArray();
		State.Skels[path] = k;
		return k;
	}

	static void AddBone( GmcSkel k, Model m, int i )
	{
		k.Names[i] = m.GetBoneName( i );
		k.Parents[i] = m.GetBoneParent( i );
		k.Bind[i] = m.GetBoneTransform( i );
		k.Bones[k.Names[i].ToLowerInvariant()] = i;
	}

	static bool SameBones( GmcSkel k )
	{
		var s = Sandbox.Animation.Skeleton.Load( k.Skeleton );
		if ( s is null || s.BoneCount != k.Names.Length ) return false;
		for ( int i = 0; i < k.Names.Length; i++ ) if ( s.Bones[i].Name != k.Names[i] ) return false;
		return true;
	}

	/// <summary>"source1/gmod/materials/models/x/y.vmat" as Source writes it: "models/x/y".</summary>
	static string MaterialPath( Material m )
	{
		var n = m?.Name ?? "";
		int at = n.IndexOf( "/materials/" );
		if ( at >= 0 ) n = n.Substring( at + 11 );
		return n.EndsWith( ".vmat" ) ? n.Substring( 0, n.Length - 5 ) : n;
	}

	public static Sandbox.Animation.Clip ClipOf( GmcSkel k, string clip )
	{
		if ( k is null || clip is null || !k.Clips.TryGetValue( clip.ToLowerInvariant(), out var name ) ) return null;
		if ( k.Loaded.TryGetValue( name, out var c ) ) return c;
		c = Sandbox.Animation.Clip.Load( k.Folder + "/" + name + ".anim" );
		if ( c is not null && c.IsError ) c = null;
		k.Loaded[name] = c;
		return c;
	}

	/// <summary>
	/// A graph that shows one clip at the time its "time" parameter says. The mount's own graphs only have the clips it
	/// picked; this plays any sequence, at any speed, backwards or standing still.
	/// </summary>
	public static Sandbox.Animation.Graph GraphOf( GmcSkel k, string clip )
	{
		var c = ClipOf( k, clip );
		if ( c is null ) return null;
		if ( k.Graphs.TryGetValue( clip, out var g ) ) return g;
		var b = new Sandbox.Animation.GraphBuilder();
		b.WithSkeleton( Sandbox.Animation.Skeleton.Load( k.Skeleton ) );
		g = b.Create( b.Pose( c, b.FloatParameter( "time", 0f, 1f ) ), clip );
		k.Graphs[clip] = g;
		return g;
	}

	/// <summary>A bone's place in the model's space, at a moment of a clip (null: as the model was made).</summary>
	public static Transform BoneAt( GmcSkel k, string clip, double cycle, int bone )
	{
		var c = k.SameBones ? ClipOf( k, clip ) : null;
		if ( c is null ) return k.Bind[bone];
		float t = (float)Math.Clamp( cycle, 0, 1 );
		var tx = c.GetLocalTransform( t, bone );
		for ( int up = k.Parents[bone], n = 0; up >= 0 && n < 128; up = k.Parents[up], n++ ) tx = GmcCalls.Join( c.GetLocalTransform( t, up ), tx );
		return tx;
	}

	// ---- one model's functions ---------------------------------------------------------------

	static GmcLook LookOf( GmcCs c ) => c.Inst?.Swep is { } w && w.IsValid() ? GmcLooks.Of( w ) : null;

	/// <summary>Where the model stands. A view model: where Source would have it while it is drawn, else where it really is.</summary>
	static Transform BaseOf( GmcCs c )
	{
		if ( c.Inst is null ) return new Transform( c.Pos, c.Rot );
		if ( State.Drawing ) return State.View;
		var go = LookOf( c )?.VmObject;
		if ( go is not null && go.IsValid() ) return go.WorldTransform;
		var p = c.Inst.Swep.Owner;
		return p is not null && p.IsValid() ? p.EyeTransform : Transform.Zero;
	}

	/// <summary>
	/// Where an entity stands for Lua's local and world conversions. While a view model is drawn that is the place its
	/// attachments are given from: its engine object is also turned by the camera's own tilt, which would feed back into CalcView.
	/// </summary>
	public static Transform Where( LuaEntity e ) => State.Drawing && e.VmOwner is not null ? State.View : e.Go.WorldTransform;

	/// <summary>
	/// Where a model stood when the engine last placed its bones: a frame behind its object while the camera turns, so parts
	/// hung on the bones would swing off the gun. Found from an attachment, which can be had both in the world and in the model.
	/// </summary>
	public static Transform PosedAt( SkinnedModelRenderer r )
	{
		if ( !State.Drawing ) return FindPose( r );
		if ( State.PosedOf != r ) { State.Posed = FindPose( r ); State.PosedOf = r; }      // the same for a whole drawing: asked once per bone
		return State.Posed;
	}

	static Transform FindPose( SkinnedModelRenderer r )
	{
		if ( r.Model is null || r.Model.AttachmentCount < 1 ) return r.WorldTransform;
		var name = r.Model.GetAttachmentName( 0 );
		if ( r.GetAttachment( name ) is not { } world || r.GetAttachment( name, false ) is not { } local ) return r.WorldTransform;
		var turn = world.Rotation * local.Rotation.Inverse;
		// Bones are placed without the object's scale (a view model is squeezed in depth), so it only counts on the way back.
		return new Transform( world.Position - turn * local.Position, turn ) { Scale = r.WorldScale };
	}

	/// <summary>GetBoneMatrix of a clientside model or a view model; null for a bone it doesn't have.</summary>
	public static LuaMatrix BoneMatrix( GmcCs c, double bone )
	{
		var k = Skel( c.Path );
		int i = (int)bone;
		if ( k is null || i < 0 || i >= k.Names.Length ) return null;
		var tx = BoneWorld( c, k, i );
		return GmcRender.Of( tx.Position, tx.Rotation, Vector3.One );
	}

	/// <summary>LookupBone of the same: the number, or null.</summary>
	public static object FindBone( GmcCs c, string name )
	{
		var k = Skel( c.Path );
		int i = k is null ? -1 : BoneOf( k, name );
		return i < 0 ? null : LuaOps.Num( i );
	}

	/// <summary>A bone in the world, as Lua sees it.</summary>
	static Transform BoneWorld( GmcCs c, GmcSkel k, int bone )
	{
		var at = BaseOf( c );
		if ( c.Inst is not null )
		{
			var go = LookOf( c )?.VmObject;
			var r = go is not null && go.IsValid() ? go.Components.Get<SkinnedModelRenderer>() : null;
			if ( r is not null && r.Model == k.Model && r.TryGetBoneTransform( k.Names[bone], out Transform now ) ) return at.ToWorld( GmcCalls.Within( PosedAt( r ), now ) );
			return at.ToWorld( BoneAt( k, c.Inst.SeqName, GmcSwep.Cycle( c.Inst ), bone ) );
		}
		var local = BoneAt( k, c.Clip, c.Cycle, bone );
		local.Position = local.Position * ( c.Scale * c.MatrixScale );
		return at.ToWorld( local );
	}

	static object[] Bounds( GmcSkel k ) => k is null ? new object[] { new LuaVec( 0, 0, 0 ), new LuaVec( 0, 0, 0 ) } : new object[] { V( k.Model.Bounds.Mins ), V( k.Model.Bounds.Maxs ) };

	static string SeqClip( object[] a, int i ) => LuaOps.At( a, i ) is string s ? s : GmcWeapons.SeqName( (int)N( a, i ) );

	/// <summary>Functions that are the same for every model; null when the name isn't one of them.</summary>
	static object[] Shared( string fn, GmcCs c, object[] a, LuaEntity e )
	{
		var k = Skel( c.Path );
		int bone = (int)N( a, 1, -1 );
		bool ok = k is not null && bone >= 0 && bone < k.Names.Length;
		switch ( fn )
		{
			case "LookupBone": { int bi = k is null ? -1 : BoneOf( k, S( a, 1 ) ); return R( bi < 0 ? null : (double)bi ); }
			case "GetBoneCount": return R( k is null ? 0.0 : (double)k.Names.Length );
			case "GetBoneName": return R( ok ? k.Names[bone] : "__INVALIDBONE__" );
			case "GetBoneParent": return R( ok ? (double)k.Parents[bone] : -1.0 );
			case "GetChildBones":
			{
				var t = new LuaTable();
				double n = 0;
				for ( int i = 0; k is not null && i < k.Parents.Length; i++ ) if ( k.Parents[i] == bone ) t.RawSet( ++n, (double)i );
				return R( t );
			}
			case "BoneLength":
			{
				for ( int i = 0; ok && i < k.Parents.Length; i++ ) if ( k.Parents[i] == bone ) return R( (double)( k.Bind[i].Position - k.Bind[bone].Position ).Length );
				return R( 0.0 );
			}
			case "GetBoneMatrix":
			{
				if ( !ok ) return R( null );
				var tx = e is not null && c.Inst is null && e.Cs is null ? EntBone( e, k, bone ) : BoneWorld( c, k, bone );
				return R( GmcRender.Of( tx.Position, tx.Rotation, Vector3.One ) );
			}
			case "GetBonePosition":
			{
				var tx = ok ? BoneWorld( c, k, bone ) : BaseOf( c );
				return new object[] { V( tx.Position ), A( tx.Rotation ) };
			}
			case "GetMaterials":
			{
				var t = new LuaTable();
				for ( int i = 0; k is not null && i < k.Materials.Length; i++ ) t.RawSet( i + 1.0, k.Materials[i] );
				return R( t );
			}
			case "SetSubMaterial":
			{
				if ( LuaOps.At( a, 1 ) is null ) { if ( c.SubMats.Count > 0 ) { c.SubMats.Clear(); c.Rev++; } return LuaOps.Empty; }
				var name = S( a, 2 );
				c.SubMats.TryGetValue( bone, out var was );
				if ( ( was ?? "" ) == name ) return LuaOps.Empty;
				if ( name == "" ) c.SubMats.Remove( bone ); else c.SubMats[bone] = name;
				c.Rev++;
				return LuaOps.Empty;
			}
			case "GetSubMaterial": return R( c.SubMats.TryGetValue( bone, out var sub ) ? sub : "" );
			case "SetMaterial": { var name = S( a, 1 ); if ( c.Mat != name ) { c.Mat = name; c.Rev++; } return LuaOps.Empty; }
			case "GetMaterial": return R( c.Mat );
			case "GetNumBodyGroups": return R( k is null ? 0.0 : (double)k.Model.BodyGroupCount );
			case "GetBodygroupCount": return R( k is null || bone < 0 || bone >= k.Model.BodyGroupCount ? 0.0 : (double)Choices( k.Model, bone ) );
			case "GetModelBounds": case "GetModelRenderBounds": case "GetRenderBounds": return Bounds( k );
			case "OBBMins": return R( Bounds( k )[0] );
			case "OBBMaxs": return R( Bounds( k )[1] );
			case "LookupSequence":
			{
				var name = S( a, 1 );
				if ( k is null || !k.Clips.ContainsKey( name.ToLowerInvariant() ) ) return new object[] { -1.0, 0.0 };
				return new object[] { GmcWeapons.SeqId( name ), Length( k, name ) };
			}
			case "SequenceDuration": return R( Length( k, LuaOps.At( a, 1 ) is null ? c.Clip : SeqClip( a, 1 ) ) );
			case "GetSequenceName": return R( SeqClip( a, 1 ) ?? "Unknown" );
			case "GetSequenceCount": return R( k is null ? 0.0 : (double)k.Clips.Count );
			case "GetSequenceList":
			{
				var t = new LuaTable();
				if ( k is not null ) foreach ( var n in k.Clips.Values ) t.RawSet( GmcWeapons.SeqId( n ), n );
				return R( t );
			}
			case "LookupAttachment": return R( AttachmentIndex( k, S( a, 1 ) ) );
			case "GetAttachmentCount": return R( k is null ? 0.0 : (double)k.Model.AttachmentCount );
			case "GetAttachments":
			{
				var t = new LuaTable();
				for ( int i = 0; k is not null && i < k.Model.AttachmentCount; i++ )
				{
					var at = new LuaTable();
					at.RawSet( "id", i + 1.0 ); at.RawSet( "name", k.Model.GetAttachmentName( i ) );
					t.RawSet( i + 1.0, at );
				}
				return R( t );
			}
			case "GetNumPoseParameters": case "GetPoseParameter": return R( 0.0 );
			case "LookupPoseParameter": return R( -1.0 );
			case "GetPoseParameterName": return R( "" );
			case "GetPoseParameterRange": return new object[] { 0.0, 1.0 };
			case "GetRenderOrigin": case "GetRenderAngles": return R( null );
			case "GetNoDraw": return R( LuaOps.Bool( c.NoDraw ) );
			case "IsEffectActive": return R( LuaOps.False );
		}
		return null;
	}

	/// <summary>A bone of something the engine animates (a player, a prop).</summary>
	static Transform EntBone( LuaEntity e, GmcSkel k, int bone )
	{
		var r = e.Alive ? e.Go.Components.Get<SkinnedModelRenderer>( GmcK.Everything ) : null;
		if ( r is not null && r.TryGetBoneTransform( k.Names[bone], out Transform now ) ) return now;
		return e.Alive ? GmcCalls.Join( e.Go.WorldTransform, k.Bind[bone] ) : k.Bind[bone];
	}

	public static double Length( GmcSkel k, string clip ) => ClipOf( k, clip ) is { } c ? (double)c.Duration : 0.0;

	static double AttachmentIndex( GmcSkel k, string name )
	{
		for ( int i = 0; k is not null && i < k.Model.AttachmentCount; i++ )
			if ( string.Equals( k.Model.GetAttachmentName( i ), name, GmcK.NoCase ) ) return i + 1.0;
		return 0.0;
	}

	/// <summary>An attachment as a table of Pos and Ang, carried along by the bone it hangs on.</summary>
	public static LuaTable AttachmentAt( GmcCs c, int index )
	{
		var k = Skel( c.Path );
		if ( k is null || index < 1 || index > k.Model.AttachmentCount ) return null;
		Transform tx;
		var go = c.Inst is null ? null : LookOf( c )?.VmObject;
		var r = go is not null && go.IsValid() ? go.Components.Get<SkinnedModelRenderer>() : null;
		var name = k.Model.GetAttachmentName( index - 1 );
		if ( r is not null && r.Model == k.Model && r.GetAttachment( name ) is { } moving ) tx = GmcCalls.Join( BaseOf( c ), GmcCalls.Within( PosedAt( r ), moving ) );
		else
		{
			var local = k.Model.GetAttachment( index - 1 ) ?? Transform.Zero;
			local.Position = local.Position * ( c.Scale * c.MatrixScale );
			tx = GmcCalls.Join( BaseOf( c ), local );
		}
		var t = new LuaTable();
		t.RawSet( "Pos", V( tx.Position ) ); t.RawSet( "Ang", A( tx.Rotation ) ); t.RawSet( "Bone", 0.0 );
		return t;
	}

	static int Choices( Model m, int group )
	{
		int i = 0;
		foreach ( var part in m.BodyParts ) if ( i++ == group ) return part.Choices.Count;
		return 0;
	}

	public static int Digit( char ch ) => ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'a' && ch <= 'z' ? ch - 'a' + 10 : ch >= 'A' && ch <= 'Z' ? ch - 'A' + 10 : 0;

	/// <summary>Everything Lua can do to a ClientsideModel; null for what works as on any entity (fields, comparing, names).</summary>
	public static object[] Entity( GmcNative f, LuaEntity e, object[] a )
	{
		var c = e.Cs;
		var fn = f.FnName;
		switch ( fn )
		{
			case "__index": case "__newindex": case "__eq": case "__tostring": case "IsValid": case "EntIndex": case "GetClass": case "GetTable": case "SetVar": case "GetVar":
			case "IsPlayer": case "IsNPC": case "IsWeapon": case "IsVehicle": case "GetCreationTime": case "Alive": case "GetOwner": return null;
			case "SetOwner": e.Fields.RawSet( "_owner", LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case "SetPos": case "SetRenderOrigin": case "SetLocalPos": if ( LuaOps.At( a, 1 ) is LuaVec to ) c.Pos = V3( to ); return LuaOps.Empty;
			case "SetAngles": case "SetRenderAngles": case "SetLocalAngles": if ( LuaOps.At( a, 1 ) is LuaAng turn ) c.Rot = Rot( turn ); return LuaOps.Empty;
			case "GetPos": case "GetRenderOrigin": case "GetLocalPos": case "WorldSpaceCenter": return R( V( c.Pos ) );
			case "GetAngles": case "GetRenderAngles": case "GetLocalAngles": return R( A( c.Rot ) );
			case "GetForward": return R( V( c.Rot.Forward ) );
			case "GetRight": return R( V( c.Rot.Right ) );
			case "GetUp": return R( V( c.Rot.Up ) );
			case "LocalToWorld": return R( V( GmcCalls.ToWorld( new Transform( c.Pos, c.Rot ), V3( GmcMath.Vec( a, 1 ) ) ) ) );
			case "WorldToLocal": return R( V( GmcCalls.ToLocal( new Transform( c.Pos, c.Rot ), V3( GmcMath.Vec( a, 1 ) ) ) ) );
			case "WorldToLocalAngles": return R( A( c.Rot.Inverse * Rot( GmcMath.Ang( a, 1 ) ) ) );
			case "LocalToWorldAngles": return R( A( c.Rot * Rot( GmcMath.Ang( a, 1 ) ) ) );
			case "SetModel": c.Path = S( a, 1 ); c.Rev++; return LuaOps.Empty;
			case "GetModel": return R( c.Path );
			case "SetNoDraw": c.NoDraw = LuaOps.Truthy( LuaOps.At( a, 1 ) ); return LuaOps.Empty;
			case "DrawModel": Draw( c ); return LuaOps.Empty;
			case "Remove": Drop( e ); return LuaOps.Empty;
			case "SetSkin": if ( c.Skin != (int)N( a, 1 ) ) { c.Skin = (int)N( a, 1 ); c.Rev++; } return LuaOps.Empty;
			case "GetSkin": return R( (double)c.Skin );
			case "SetBodygroup": SetGroup( c, (int)N( a, 1 ), (int)N( a, 2 ) ); return LuaOps.Empty;
			case "SetBodyGroups": { var s = S( a, 1 ); for ( int i = 0; i < s.Length; i++ ) SetGroup( c, i, Digit( s[i] ) ); return LuaOps.Empty; }
			case "GetBodygroup": return R( c.Body.TryGetValue( (int)N( a, 1 ), out var bv ) ? (double)bv : 0.0 );
			case "SetColor":
			{
				var col = GmcDraw.ColorOf( a, 1, Color.White );
				if ( col != c.Color ) { c.Color = col; c.Rev++; }
				return LuaOps.Empty;
			}
			case "SetModelScale": c.Scale = Vector3.One * (float)N( a, 1, 1 ); return LuaOps.Empty;
			case "GetModelScale": return R( (double)c.Scale.x );
			case "EnableMatrix":
				if ( LuaOps.At( a, 2 ) is LuaMatrix m ) { c.MatrixAt = m.T; c.MatrixRot = GmcRender.Turned( m ); c.MatrixScale = new Vector3( m.F.Length, m.L.Length, m.U.Length ); }
				return LuaOps.Empty;
			case "DisableMatrix": c.MatrixAt = Vector3.Zero; c.MatrixRot = Rotation.Identity; c.MatrixScale = Vector3.One; return LuaOps.Empty;
			case "SetParent": c.Parent = LuaOps.At( a, 1 ) as LuaEntity; return LuaOps.Empty;
			case "GetParent": return R( c.Parent ?? GmcWorld.State.Null );
			case "AddEffects": if ( ( (int)N( a, 1 ) & 1 ) != 0 ) c.Merge = true; return LuaOps.Empty;       // EF_BONEMERGE
			case "RemoveEffects": if ( ( (int)N( a, 1 ) & 1 ) != 0 ) c.Merge = false; return LuaOps.Empty;
			case "SetSequence": case "ResetSequence":
			{
				var clip = SeqClip( a, 1 );
				if ( clip is null ) return LuaOps.Empty;
				if ( fn == "ResetSequence" || clip != c.Clip ) c.Cycle = 0;
				c.Clip = clip;
				return LuaOps.Empty;
			}
			case "GetSequence": return R( c.Clip is null ? 0.0 : GmcWeapons.SeqId( c.Clip ) );
			case "SetCycle": c.Cycle = N( a, 1 ); return LuaOps.Empty;
			case "GetCycle": return R( c.Cycle );
			case "SetPlaybackRate": c.Rate = N( a, 1, 1 ); return LuaOps.Empty;
			case "GetPlaybackRate": return R( c.Rate );
			case "FrameAdvance":
			{
				double len = Length( Skel( c.Path ), c.Clip );
				if ( len > 0 ) c.Cycle = Math.Clamp( c.Cycle + GmcApi.State.Delta * c.Rate / len, 0, 1 );
				return R( 0.0 );
			}
			case "GetAttachment": return R( AttachmentAt( c, (int)N( a, 1 ) ) );
			case "ManipulateBoneScale": c.BoneScale[(int)N( a, 1 )] = V3( GmcMath.Vec( a, 2 ) ); return LuaOps.Empty;
		}
		if ( fn.StartsWith( "GetNW" ) || fn.StartsWith( "SetNW" ) || fn.StartsWith( "GetNetworked" ) || fn.StartsWith( "SetNetworked" ) ) return null;
		return Shared( fn, c, a, e ) ?? LuaOps.Empty;      // physics, sounds, damage...: nothing for a picture
	}

	static void SetGroup( GmcCs c, int group, int value )
	{
		if ( c.Body.TryGetValue( group, out var was ) && was == value ) return;
		c.Body[group] = value;
		c.Rev++;
	}

	/// <summary>What Lua set on a weapon's view model; its path follows the weapon's.</summary>
	public static GmcCs ViewOf( GmcSwepInst s )
	{
		if ( s.View is null ) s.View = new GmcCs { Inst = s };
		s.View.Path = GmcSwep.VmKey( s );
		return s.View;
	}

	static object[] ViewFn( GmcNative f, object[] a )
	{
		var s = GmcWeapons.VmInst( a );
		if ( s?.Ent is null && f.FnName == "GetManipulateBoneScale" ) return R( new LuaVec( 1, 1, 1 ) );
		if ( s?.Ent is null ) return f.FnName.StartsWith( "Get" ) || f.FnName.StartsWith( "Lookup" ) ? Shared( f.FnName, new GmcCs(), a, null ) ?? R( 0.0 ) : LuaOps.Empty;
		var c = ViewOf( s );
		switch ( f.FnName )
		{
			case "SetPlaybackRate": GmcSwep.SetRate( s, N( a, 1, 1 ) ); return LuaOps.Empty;
			case "GetPlaybackRate": return R( s.SeqRate );
			case "SetCycle": GmcSwep.SetCycle( s, N( a, 1 ) ); return LuaOps.Empty;
			case "GetCycle": return R( GmcSwep.Cycle( s ) );
			case "ManipulateBoneScale":
			{
				int b = (int)N( a, 1, -1 );
				var by = V3( GmcMath.Vec( a, 2 ) );
				if ( by == Vector3.One ) c.BoneScale.Remove( b ); else c.BoneScale[b] = by;
				return LuaOps.Empty;
			}
			case "GetManipulateBoneScale": return R( V( c.BoneScale.TryGetValue( (int)N( a, 1, -1 ), out var bs ) ? bs : Vector3.One ) );
			case "SetBodyGroups": { var t = S( a, 1 ); for ( int i = 0; i < t.Length; i++ ) GmcWeapons.SetVmGroup( s, i, Digit( t[i] ) ); return LuaOps.Empty; }
		}
		return Shared( f.FnName, c, a, null ) ?? LuaOps.Empty;
	}

	// ---- drawing -----------------------------------------------------------------------------

	/// <summary>model:DrawModel(): inside the view model's hooks it shows there for this frame.</summary>
	public static void Draw( GmcCs c )
	{
		var r = GmcRender.State;
		if ( !State.Drawing || r.Targets.Count > 0 ) return;      // into a render target: masks and the like, nothing to see
		if ( r.Blend < 0.01 )
		{
			// Invisible, for the stencil: what is drawn next shows only where this model is.
			if ( r.Stencil && r.Compare != 3 ) { r.StencilModel = c; c.Lens.Reset(); c.LensDrawn = State.Frame; }
			return;
		}
		if ( r.Override is not null ) return;                     // a second pass over the same model
		c.Drawn = State.Frame;
	}

	/// <summary>cam.Start3D( pos, ang, fov ) before the view model is drawn and still in force: the field of view it is drawn with.</summary>
	public static void CamStarted( GmcCam c )
	{
		if ( State.Before && GmcRender.State.Targets.Count == 0 ) State.ViewFov = c.Fov;
	}

	/// <summary>Runs every hook of one name in the client state, each on its own: one that fails five times is left out.</summary>
	static void Hooks( GmcSwepInst s, string name )
	{
		var env = GmcState.Box.ClientEnv;
		var get = ( env?.GetGlobal( "hook" ) as LuaTable )?.RawGetStr( "GetTable" );
		if ( get is null || ( LuaOps.Call0( get ) as LuaTable )?.RawGetStr( name ) is not LuaTable list ) return;
		var fns = new List<object>(); var keys = new List<string>();
		for ( int pos = list.NextPosition( -1 ); pos >= 0; pos = list.NextPosition( pos ) ) { keys.Add( name + "." + LuaOps.ToStringRaw( list.KeyAt( pos ) ) ); fns.Add( list.ValueAt( pos ) ); }
		for ( int i = 0; i < fns.Count; i++ ) RunHook( s, keys[i], fns[i] );
	}

	static void RunHook( GmcSwepInst s, string key, object fn )
	{
		State.HookErrors.TryGetValue( key, out var bad );
		if ( bad >= 5 ) return;
		GmcWeapons.State.Client = true;
		GmcDraw.State.W = s.ClientW; GmcDraw.State.H = s.ClientH;
		try { LuaOps.Call0( fn ); }
		catch ( LuaError err )
		{
			State.HookErrors[key] = bad + 1;
			if ( bad == 0 ) { GmcState.Box.Errors.Add( "hook " + key + ": " + err.Traceback() ); Log.Warning( "[gmodcompat] hook " + key + ": " + err.Traceback() ); }
		}
		finally { GmcWeapons.State.Client = false; GmcDraw.State.W = 0; GmcDraw.State.H = 0; }
	}

	/// <summary>
	/// The frame's view-model drawing, as GMod's hooks run it, just before the engine renders. For a weapon in a guest's hands
	/// (shown is false) it only settles what the guest is sent: body groups and the field of view.
	/// </summary>
	public static void Frame( LuaSwep w, GmcSwepInst s, bool shown )
	{
		var player = w.Owner;
		if ( s?.Client is null || player is null || !player.IsValid() ) return;
		var look = GmcLooks.Of( w );
		var camera = w.Scene.Camera;
		State.Frame++;
		GmcRender.BeginFrame();
		var eye = GmcRender.State.Eye;
		eye.Aspect = s.ClientW / Math.Max( 1, s.ClientH );
		if ( shown && camera is not null )
		{
			eye.Pos = camera.WorldPosition; eye.Rot = camera.WorldRotation;
			double half = Math.Tan( camera.FieldOfView * GmcK.Pi / 360 );
			eye.Fov = Math.Atan( camera.FovAxis == GmcK.Vertical ? half * eye.Aspect : half ) * 360 / GmcK.Pi;
		}
		else { eye.Pos = player.EyeTransform.Position; eye.Rot = player.EyeTransform.Rotation; eye.Fov = 90; }
		State.View = new Transform( eye.Pos + eye.Rot * w.LookSightPos, eye.Rot * w.LookSightRot );
		State.ViewFov = 0;
		State.Drawing = true;
		State.PosedOf = null;
		var holder = GmcWorld.Wrap( player.GameObject );
		var vm = GmcWeapons.ViewModelOf( GmcState.Box.ClientEnv, holder, 0 );
		bool hide = false;
		try
		{
			if ( shown ) { Hooks( s, "PreRender" ); Hooks( s, "PreDrawViewModels" ); }
			State.Before = true;
			GmcRender.State.Cams.Add( new GmcCam { Pos = eye.Pos, Rot = eye.Rot, Fov = GmcLooks.Fov( w.LookFov ) } );
			hide = LuaOps.At( GmcClient.Call( s, "PreDrawViewModel", new object[] { s.Client, vm, s.Client, holder, 1.0 } ), 0 ) is bool b && b;
			State.Before = false;
			if ( shown ) Dress( ViewOf( s ), look, GmcRender.State.Blend );
			GmcClient.Call( s, "ViewModelDrawn", new object[] { s.Client, vm, 1.0 } );
			GmcClient.Call( s, "PostDrawViewModel", new object[] { s.Client, vm, s.Client, holder, 1.0 } );
			if ( shown ) Hooks( s, "RenderScreenspaceEffects" );
		}
		finally { State.Drawing = false; State.Before = false; }
		float fov = State.ViewFov <= 0 ? 0f : (float)( Math.Atan( Math.Tan( Math.Clamp( State.ViewFov, 1, 170 ) * GmcK.Pi / 360 ) / eye.Aspect * 16 / 9 ) * 360 / GmcK.Pi );
		if ( MathF.Abs( w.LookViewFov - fov ) > 0.01f ) w.LookViewFov = fov;
		if ( hide != s.HideDrawn ) s.HideDrawn = hide;
		if ( !shown ) return;
		for ( int i = 0; i < State.All.Count; i++ ) Show( State.All[i].Cs, look );
		ScopeCamera( camera, look );
		GmcRender.EndFrame();
	}

	/// <summary>The weapon was put away: nothing of it stays on the screen.</summary>
	public static void Hide()
	{
		State.Frame++;
		for ( int i = 0; i < State.All.Count; i++ ) if ( State.All[i].Cs.Drawn >= 0 ) Off( State.All[i].Cs );
		if ( State.CamGo is not null && State.CamGo.IsValid() ) State.CamGo.Enabled = false;
	}

	static void Off( GmcCs c )
	{
		if ( c.Go is not null && c.Go.IsValid() && c.Go.Enabled ) c.Go.Enabled = false;
	}

	static void Drop( LuaEntity e )
	{
		e.Removed = true;
		if ( e.Cs?.Go is not null && e.Cs.Go.IsValid() ) e.Cs.Go.Destroy();
	}

	/// <summary>Every frame: models Lua left standing in the world, and those it removed.</summary>
	public static void World()
	{
		for ( int i = State.Later.Count - 1; i >= 0; i-- )
		{
			var l = State.Later[i];
			if ( GmcApi.State.Now < l.At ) continue;
			State.Later.RemoveAt( i );
			GmcWeapons.State.Client = l.Client;
			if ( l.Ent.Alive ) Remove( l.Ent );
			GmcWeapons.State.Client = false;
		}
		int kept = 0;
		for ( int i = 0; i < State.All.Count; i++ )
		{
			var e = State.All[i];
			if ( e.Removed ) continue;
			State.All[kept++] = e;
			if ( !e.Cs.NoDraw ) Stand( e.Cs );
		}
		if ( kept < State.All.Count ) State.All.RemoveRange( kept, State.All.Count - kept );
	}

	static void Stand( GmcCs c )
	{
		if ( c.Drawn >= State.Frame - 1 && c.Drawn >= 0 || !Ready( c, null ) ) return;
		c.Go.WorldPosition = c.Pos + c.Rot * c.MatrixAt;
		c.Go.WorldRotation = c.Rot * c.MatrixRot;
		c.Go.WorldScale = c.Scale * c.MatrixScale;
		if ( !c.Go.Enabled ) c.Go.Enabled = true;
	}

	/// <summary>Makes the engine object of a model under the given parent and brings it up to date; false while the model isn't there.</summary>
	static bool Ready( GmcCs c, GameObject parent )
	{
		var k = Skel( c.Path );
		if ( k is null ) return false;
		if ( c.Go is null || !c.Go.IsValid() )
		{
			c.Go = new GameObject( true, "gmod_model" );
			c.Go.NetworkMode = GmcK.NoNet;
			c.Go.Flags |= GmcK.NotSaved;
			c.R = c.Go.Components.Create<SkinnedModelRenderer>();
			c.R.CreateAttachments = false;
			c.LensGo = null; c.LensR = null; c.Applied = 0; c.ShownClip = null;
		}
		if ( c.Go.Parent != parent && ( parent is not null || c.Go.Parent != c.Go.Scene ) ) c.Go.SetParent( parent, false );
		if ( c.Applied != c.Rev )
		{
			c.Applied = c.Rev;
			if ( c.R.Model != k.Model ) { c.R.Model = k.Model; c.Covered = false; c.ShownClip = null; }
			GmcWeapons.ApplySkin( c.R, c.Skin );
			Groups( c, c.R );
			if ( c.R.Tint != c.Color ) c.R.Tint = c.Color;
			Materials( c, c.R, k );
		}
		if ( c.Clip is not null ) Pose( c, k );
		return true;
	}

	static void Groups( GmcCs c, ModelRenderer r )
	{
		foreach ( var g in c.Body )
			if ( g.Key >= 0 && g.Key < r.Model.BodyGroupCount && g.Value < Choices( r.Model, g.Key ) ) r.SetBodyGroup( g.Key, g.Value );
	}

	static void Pose( GmcCs c, GmcSkel k )
	{
		if ( c.ShownClip != c.Clip )
		{
			var g = GraphOf( k, c.Clip );
			c.ShownClip = c.Clip;
			if ( g is null ) return;
			c.R.UseAnimGraph = true;
			c.R.Animation.Graph = g;
		}
		c.R.Animation.Parameters.Set( "time", (float)Math.Clamp( c.Cycle, 0, 1 ) );
	}

	/// <summary>A material for a sub-material's name; null when the mount hasn't got it.</summary>
	static Material Load( string name )
	{
		name = name.Replace( '\\', '/' ).ToLowerInvariant();
		if ( name.EndsWith( ".vmt" ) ) name = name.Substring( 0, name.Length - 4 );
		if ( State.Mats.TryGetValue( name, out var m ) ) return m;
		m = Material.Load( "mount://gmod/materials/" + name + ".vmt.vmat" );
		if ( m is not null && m.IsError ) m = null;
		State.Mats[name] = m;
		return m;
	}

	static Material LensMaterial()
	{
		if ( !State.Mats.TryGetValue( " lens", out var m ) ) { m = Material.Create( "gmc_lens", "gmodcompat/shaders/gmc_lens.shader" ); State.Mats[" lens"] = m; }
		return m;
	}

	/// <summary>
	/// Puts Lua's materials on a renderer. One that shows a render target becomes a lens. Scripts can't use
	/// ModelRenderer.Materials (its type is unavailable), but the component's saved form carries the same list.
	/// </summary>
	static void Materials( GmcCs c, ModelRenderer r, GmcSkel k )
	{
		c.LensIndex = -1; c.LensTex = null;
		var list = new System.Text.Json.Nodes.JsonObject();
		for ( int i = 0; i < k.Materials.Length; i++ )
		{
			var path = MaterialAt( c, k, i );
			if ( path is not null ) list[i.ToString()] = path;
		}
		if ( list.Count == 0 && !c.Covered ) return;
		c.Covered = list.Count > 0;
		var mats = new System.Text.Json.Nodes.JsonObject(); mats["indexed"] = list;
		var all = new System.Text.Json.Nodes.JsonObject(); all["Materials"] = mats;
		r.DeserializeImmediately( all );
	}

	/// <summary>The material that covers a model's own at this place; null for none.</summary>
	static string MaterialAt( GmcCs c, GmcSkel k, int i )
	{
		var name = c.SubMats.TryGetValue( i, out var sub ) ? sub : c.Mat;
		// The model's own material can be one Lua draws into, too.
		if ( GmcDraw.State.Mats.TryGetValue( name == "" ? k.Materials[i] : name.Replace( '\\', '/' ).ToLowerInvariant(), out var lua ) && lua.Tex.StartsWith( "rt:" ) )
		{
			c.LensIndex = i; c.LensTex = lua.Tex;
			return "gmodcompat/shaders/gmc_lens.vmat";
		}
		if ( name != "" ) return Load( name ) is null ? null : "mount://gmod/materials/" + name.Replace( '\\', '/' ).ToLowerInvariant().Replace( ".vmt", "" ) + ".vmt.vmat";
		return lua is not null && Clear( lua ) ? "gmodcompat/shaders/gmc_lens.vmat" : null;      // with nothing to show, the lens is clear
	}

	/// <summary>A see-through material the mount draws solid, and which hardly shows in GMod: the glass of a sight.</summary>
	static bool Clear( GmcMat m )
	{
		if ( !m.Glass ) return false;
		if ( m.Alpha < 0 ) m.Alpha = AlphaOf( m.Tex );
		return m.Alpha < 80;
	}

	/// <summary>How solid a texture is on average, 0 to 255; 255 when it can't be read.</summary>
	static double AlphaOf( string tex )
	{
		var t = GmcDraw.Load( tex );
		if ( t is null || t.Mips < 1 ) return 255;
		var pixels = t.GetPixels( 0 );
		double sum = 0;
		int n = 0;
		for ( int i = 0; i < pixels.Length; i += 997 ) { sum += AlphaAt( pixels, i ); n++; }
		return n == 0 ? 255 : sum / n;
	}

	static double AlphaAt( Color32[] pixels, int i ) { var c = pixels[i]; return c.a; }

	/// <summary>The view model itself: materials, hidden bones.</summary>
	static void Dress( GmcCs c, GmcLook look, double blend )
	{
		var r = look.VmObject is not null && look.VmObject.IsValid() ? look.VmObject.Components.Get<SkinnedModelRenderer>() : null;
		var k = Skel( c.Path );
		if ( r is null || k is null || r.Model != k.Model ) return;
		if ( look.Dressed != r || c.Applied != c.Rev )
		{
			if ( look.Dressed != r ) { c.Covered = false; look.DressedAs = null; }
			look.Dressed = r;
			c.Applied = c.Rev;
			var sig = c.Mat + "|" + string.Join( ",", c.SubMats.Select( x => x.Key + "=" + x.Value ) );
			if ( sig != look.DressedAs ) { look.DressedAs = sig; Materials( c, r, k ); }
		}
		var tint = GmcCalls.Faded( Color.White, (float)Math.Clamp( blend, 0, 1 ) );
		if ( r.Tint != tint ) r.Tint = tint;
		foreach ( var b in c.BoneScale ) if ( b.Key >= 0 && b.Key < k.Names.Length ) ScaleBone( r, k.Names[b.Key], b.Value );
		c.R = r;
		if ( c.LensTex is not null ) Fill( r, GmcRender.PicOf( c.LensTex ), true );
	}

	static void ScaleBone( SkinnedModelRenderer r, string bone, Vector3 scale )
	{
		if ( r.TryGetBoneTransformAnimation( bone, out Transform tx ) ) r.SetBoneTransform( bone, tx.WithScale( scale ) );
	}

	/// <summary>Shows a model Lua drew this frame on the view model, and hides one it didn't.</summary>
	static void Show( GmcCs c, GmcLook look )
	{
		if ( c.Drawn != State.Frame ) { if ( c.NoDraw ) Off( c ); return; }
		if ( look.ViewGo is null || !look.ViewGo.IsValid() || !Ready( c, look.ViewGo ) ) { Off( c ); return; }
		if ( !c.Go.Enabled ) c.Go.Enabled = true;
		var eye = GmcRender.State.Eye;
		var back = eye.Rot.Inverse;
		var pos = c.Pos + c.Rot * c.MatrixAt;
		GmcLooks.PlaceInView( look, c.Go, back * ( pos - eye.Pos ), back * ( c.Rot * c.MatrixRot ), c.Scale * c.MatrixScale );
		if ( look.VmObject is not null && look.VmObject.IsValid() && look.VmObject.Components.Get<SkinnedModelRenderer>() is { } main )
		{
			if ( c.R.RenderType != main.RenderType ) c.R.RenderType = main.RenderType;
			c.R.RenderOptions.Overlay = main.RenderOptions.Overlay;
			c.R.RenderOptions.Game = main.RenderOptions.Game;
		}
		if ( c.LensTex is not null ) Fill( c.R, GmcRender.PicOf( c.LensTex ), true );
		Reticle( c );
	}

	/// <summary>What shows only through this model: a copy of it with nothing on it but the drawings.</summary>
	static void Reticle( GmcCs c )
	{
		bool on = c.LensDrawn == State.Frame && c.Lens.Quads.Count > 0;
		if ( !on ) { if ( c.LensGo is not null && c.LensGo.IsValid() ) c.LensGo.Enabled = false; return; }
		if ( c.LensGo is null || !c.LensGo.IsValid() )
		{
			c.LensGo = new GameObject( c.Go, true, "gmod_lens" );
			c.LensGo.NetworkMode = GmcK.NoNet;
			c.LensR = c.LensGo.Components.Create<SkinnedModelRenderer>();
			c.LensR.CreateAttachments = false;
		}
		if ( c.LensR.Model != c.R.Model ) c.LensR.Model = c.R.Model;
		if ( c.LensR.MaterialOverride is null ) c.LensR.MaterialOverride = LensMaterial();
		if ( c.LensR.BodyGroups != c.R.BodyGroups ) c.LensR.BodyGroups = c.R.BodyGroups;
		c.LensR.RenderOptions.Overlay = c.R.RenderOptions.Overlay;
		c.LensR.RenderOptions.Game = c.R.RenderOptions.Game;
		c.LensR.RenderType = ModelRenderer.ShadowRenderType.Off;
		if ( !c.LensGo.Enabled ) c.LensGo.Enabled = true;
		Fill( c.LensR, c.Lens, false );
	}

	static readonly string[] QuadTex = { "Quad0Tex", "Quad1Tex", "Quad2Tex", "Quad3Tex", "Quad4Tex", "Quad5Tex" };
	static readonly string[] QuadAt = { "Quad0At", "Quad1At", "Quad2At", "Quad3At", "Quad4At", "Quad5At" };
	static readonly string[] QuadTurn = { "Quad0Turn", "Quad1Turn", "Quad2Turn", "Quad3Turn", "Quad4Turn", "Quad5Turn" };
	static readonly string[] QuadColor = { "Quad0Color", "Quad1Color", "Quad2Color", "Quad3Color", "Quad4Color", "Quad5Color" };

	/// <summary>Hands a picture to the lens shader of one renderer. A lens (as opposed to a reticle on clear glass) is black where there is no picture.</summary>
	static void Fill( ModelRenderer r, GmcPic pic, bool lens )
	{
		var so = r.SceneObject;
		if ( so is null || !so.IsValid() ) return;
		var to = so.Attributes;
		bool view = lens && pic is not null && pic.View;
		if ( view )
		{
			State.CamUsed = State.Frame; State.CamFov = pic.Fov;
			if ( State.Target is null ) State.Target = Texture.CreateRenderTarget( "gmc_scope", ImageFormat.RGBA8888, new Vector2( 1024, 1024 ) );
			to.Set( "LensPicture", State.Target );
		}
		to.Set( "LensShape", new Vector4( (float)GmcRender.State.Eye.Aspect, view ? 1f : lens ? 2f : 0f, pic is null ? 1f : (float)pic.Dark, 0f ) );
		int n = 0;
		if ( pic is not null ) foreach ( var q in pic.Quads ) if ( n < 6 && SetQuad( to, n, q ) ) n++;
		for ( ; n < 6; n++ ) to.Set( QuadAt[n], new Vector4( 0f, 0f, 0f, 0f ) );
	}

	static bool SetQuad( RenderAttributes to, int n, GmcQuad q )
	{
		var tex = q.Tex == "" ? Texture.White : GmcDraw.Load( q.Tex );
		if ( tex is null ) return false;
		double det = q.Ax * q.By - q.Ay * q.Bx;
		to.Set( QuadTex[n], tex );
		to.Set( QuadAt[n], new Vector4( (float)q.X, (float)q.Y, q.Edge ? 2f : 1f, q.Add ? 1f : 0f ) );
		to.Set( QuadTurn[n], new Vector4( (float)( q.By / det ), (float)( -q.Bx / det ), (float)( -q.Ay / det ), (float)( q.Ax / det ) ) );
		to.Set( QuadColor[n], new Vector4( q.Color.r, q.Color.g, q.Color.b, q.Color.a ) );
		return true;
	}

	/// <summary>The camera behind the scopes: the player's view, narrower, without the gun.</summary>
	static void ScopeCamera( CameraComponent main, GmcLook look )
	{
		bool on = State.CamUsed == State.Frame && main is not null && State.Target is not null;
		if ( !on ) { if ( State.CamGo is not null && State.CamGo.IsValid() && State.CamGo.Enabled ) State.CamGo.Enabled = false; return; }
		if ( State.CamGo is null || !State.CamGo.IsValid() )
		{
			State.CamGo = new GameObject( true, "gmod_scope_camera" );
			State.CamGo.NetworkMode = GmcK.NoNet;
			State.CamGo.Flags |= GmcK.NotSaved;
			State.Cam = State.CamGo.Components.Create<CameraComponent>();
			State.Cam.IsMainCamera = false;
			State.Cam.EnablePostProcessing = false;
			State.Cam.Priority = main.Priority - 10;
		}
		if ( !State.CamGo.Enabled ) State.CamGo.Enabled = true;
		var c = State.Cam;
		if ( c.RenderTarget != State.Target ) c.RenderTarget = State.Target;
		State.CamGo.WorldPosition = main.WorldPosition; State.CamGo.WorldRotation = main.WorldRotation;
		c.FieldOfView = (float)Math.Clamp( State.CamFov, 0.5, 150 );
		c.ZNear = main.ZNear; c.ZFar = main.ZFar;
		c.BackgroundColor = main.BackgroundColor;
		foreach ( var t in main.RenderExcludeTags.TryGetAll() ) if ( !c.RenderExcludeTags.Has( t ) ) c.RenderExcludeTags.Add( t );
		if ( look.ViewGo is not null && look.ViewGo.IsValid() )
			foreach ( var t in look.ViewGo.Tags.TryGetAll() ) if ( !c.RenderExcludeTags.Has( t ) ) c.RenderExcludeTags.Add( t );
	}
}
