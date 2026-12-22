//
// Phase 0 probe: engine and Sandbox-gamemode APIs the compatibility layer needs.
//

/// <summary>Can an addon subclass the Sandbox gamemode's weapon base?</summary>
public sealed class ProbeSwep : BaseSandboxWeapon
{
}

/// <summary>Can an addon subclass the toolgun mode base?</summary>
public sealed class ProbeToolMode : ToolMode
{
}

public static class ProbeEngine
{
	public static void Run()
	{
		GmcProbe.Check( "subclass BaseSandboxWeapon", () => "compiled" );
		GmcProbe.Check( "subclass ToolMode", () => "compiled" );

		GmcProbe.Check( "FileSystem.Data write/read", () =>
		{
			FileSystem.Data.CreateDirectory( "gmodcompat_probe" );
			FileSystem.Data.WriteAllText( "gmodcompat_probe/hello.txt", "print('hi')" );
			return FileSystem.Data.ReadAllText( "gmodcompat_probe/hello.txt" );
		} );

		GmcProbe.Check( "FileSystem.Data physical path", () => FileSystem.Data.GetFullPath( "gmodcompat_probe" ) );

		GmcProbe.Check( "FileSystem.Data FindFile", () =>
			string.Join( ",", FileSystem.Data.FindFile( "gmodcompat_probe", "*.txt", true ) ) );

		GmcProbe.Check( "FileSystem.Mounted sees a GMod model", () =>
			FileSystem.Mounted.FileExists( "models/weapons/w_pistol.mdl" ).ToString() );

		GmcProbe.Check( "Game.Scripting exists", () => (Game.Scripting is null ? "null" : "present") );

		GmcProbe.Check( "runtime C# script compile+run", () =>
		{
			var script = Game.Scripting.CreateScript( "return 6 * 7;" );
			return script.RunAndReturn<int>().ToString();
		} );

		GmcProbe.Check( "Scene.Trace available", () => Game.ActiveScene is null ? "no scene" : "scene present" );
		GmcProbe.Check( "Networking.IsHost", () => Networking.IsHost.ToString() );
	}
}
