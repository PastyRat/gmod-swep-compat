--@require gmod:lua/includes/modules/hook.lua
hook.Add( "Single", "a", function( x ) print( "a", x ) return x * 2 end )
print( ( hook.Run( "Single", 21 ) ) )
hook.Remove( "Single", "a" )
print( ( hook.Run( "Single", 21 ) ) )
hook.Add( "Quiet", "q", function() end )
print( ( hook.Run( "Quiet" ) ) )
hook.Add( "Args", "x", function( a, b, c ) print( a, b, c ) end )
hook.Run( "Args", 1, "two", true )
print( hook.GetTable().Args ~= nil, hook.GetTable().Nope )

-- the clock moves in exact binary steps, so timers fire on exact steps
local T = 0
local function step() T = T + 0.125 advance( 0.125 ) end
local function steps( n ) for i = 1, n do step() end end
timer.Simple( 0.875, function() print( "simple", T ) end )
timer.Create( "rep", 0.5, 3, function() print( "rep", T ) end )
print( timer.Exists( "rep" ), timer.Exists( "nope" ) )
steps( 20 )
print( timer.Exists( "rep" ) )

timer.Create( "forever", 1, 0, function() print( "tick", T ) end )
steps( 17 )
timer.Remove( "forever" )
steps( 24 )
print( timer.Exists( "forever" ) )

timer.Create( "paused", 1, 1, function() print( "paused fired" ) end )
timer.Pause( "paused" )
steps( 40 )
print( "after pause" )
timer.UnPause( "paused" )
steps( 9 )
