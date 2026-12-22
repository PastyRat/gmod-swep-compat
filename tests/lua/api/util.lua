local kv = util.KeyValuesToTable( [["Root" // a comment
{
	"Name" "Some Gun"
	Damage 25 [$WIN32]
	"sub" { "Key" "a\b" "7" "seven" }
}]] )
print( kv.name, kv.Name, kv.damage, type( kv.damage ), kv.sub.key, kv.sub[7] )
print( util.KeyValuesToTable( [["r" { "Key" "a\\b" }]], true, true ).Key )
print( util.KeyValuesToTable( "\"r\" { \"a\"" ), util.KeyValuesToTable( "" ) )

local d, near, along = util.DistanceToLine( Vector( 0, 0, 0 ), Vector( 10, 0, 0 ), Vector( 4, 3, 0 ) )
print( d, near, along )
print( ( util.DistanceToLine( Vector( 0, 0, 0 ), Vector( 10, 0, 0 ), Vector( 13, 4, 0 ) ) ) )
print( util.IntersectRayWithPlane( Vector( 0, 0, 10 ), Vector( 0, 0, -1 ), Vector( 0, 0, 2 ), Vector( 0, 0, 1 ) ) )
print( util.IntersectRayWithPlane( Vector( 0, 0, 10 ), Vector( 0, 0, 1 ), Vector( 0, 0, 2 ), Vector( 0, 0, 1 ) ) )
print( util.IntersectRayWithPlane( Vector( 0, 0, 10 ), Vector( 1, 0, 0 ), Vector( 0, 0, 2 ), Vector( 0, 0, 1 ) ) )
local hit, normal, frac = util.IntersectRayWithOBB( Vector( -10, 0, 0 ), Vector( 20, 0, 0 ), Vector(), Angle(), Vector( -5, -1, -1 ), Vector( 5, 1, 1 ) )
print( hit, normal, frac )
print( util.IntersectRayWithOBB( Vector( -10, 3, 0 ), Vector( 20, 0, 0 ), Vector(), Angle(), Vector( -5, -1, -1 ), Vector( 5, 1, 1 ) ) == nil )
-- turned a quarter, the long side now covers y = 3
print( util.IntersectRayWithOBB( Vector( -10, 3, 0 ), Vector( 20, 0, 0 ), Vector(), Angle( 0, 90, 0 ), Vector( -5, -1, -1 ), Vector( 5, 1, 1 ) ) ~= nil )

local r = util.SharedRandom( "spread", 2, 5, 1 )
print( r >= 2 and r <= 5, r == util.SharedRandom( "spread", 2, 5, 1 ), r == util.SharedRandom( "spread", 2, 5, 2 ), r == util.SharedRandom( "other", 2, 5, 1 ) )
local seen, low, high = 0, 1, 0
for i = 1, 400 do local x = util.SharedRandom( "s", 0, 1, i ) seen = seen + x low = math.min( low, x ) high = math.max( high, x ) end
print( seen / 400 > 0.4 and seen / 400 < 0.6, low < 0.05, high > 0.95 )

print( util.Decompress( util.Compress( "some data" ) ), util.Decompress( "junk" ) )
print( util.GetSurfacePropName( util.GetSurfaceIndex( "Metal" ) ), util.GetSurfacePropName( 0 ) )
print( game.GetAmmoID( "TestAmmo" ), game.GetAmmoID( "pistol" ), game.GetAmmoName( 3 ) )
game.AddAmmoType( { name = "TestAmmo" } )
print( game.GetAmmoName( game.GetAmmoID( "TestAmmo" ) ), game.GetAmmoID( "testammo" ) == game.GetAmmoID( "TestAmmo" ), game.GetAmmoName( 99999 ) )
print( util.IsValidModel( "" ), util.IsValidProp( "" ), util.IsValidRagdoll( "" ) )
