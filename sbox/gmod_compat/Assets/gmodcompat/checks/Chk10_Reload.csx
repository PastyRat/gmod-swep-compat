//
// For weapon_check.py's reload part: Spend() takes two rounds out of the magazine of the Lua weapon in hand and sees to it
// that there is ammo to reload with; Now() is what is in the magazine. The key itself is pressed with GmcSightTester.Hold.
//

public static class GmcReloadCheck
{
	static GmcSwepInst Held()
	{
		var me = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => !p.IsProxy );
		var w = GmcWeapons.HeldIn( me?.GetComponent<PlayerInventory>() );
		return w is null ? null : GmcSwep.Inst( w );
	}

	/// <summary>"magazine size", or "none" for a weapon that has no magazine to reload.</summary>
	public static string Spend()
	{
		var s = Held();
		if ( s?.Ent.Fields.RawGetStr( "Primary" ) is not LuaTable p ) return "none";
		double size = p.RawGetStr( "ClipSize" ) is double n ? n : -1;
		int ammo = GmcWeapons.AmmoId( LuaOps.ToStringRaw( p.RawGetStr( "Ammo" ) ) );
		if ( size < 1 || ammo < 0 || GmcWeapons.OwnerGo( s ) is not { } owner ) return "none";
		s.Clip1 = Math.Max( 0, size - 2 );
		GmcWeapons.SetReserve( owner, ammo, 100 );
		return s.Clip1 + " " + size;
	}

	public static string Now() => Held() is { } s ? s.Clip1.ToString() : "none";
}
