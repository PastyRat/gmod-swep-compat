-- The shortcuts for calls weapon code makes all the time must behave like the long way round.
local function round( n ) return math.floor( n * 1000 + 0.5 ) / 1000 end
local meta = FindMetaTable( "Entity" )
local e = ents.Create( "prop_physics" )

-- Methods looked up before are remembered: a change to the metatable has to show at once.
print( "late", e.GmcLate == nil, e.GmcLate == nil )
function meta:GmcLate() return "from meta" end
print( e:GmcLate(), e:GmcLate() )
meta.GmcLate = function() return "changed" end
print( e:GmcLate() )
e.GmcLate = function() return "own" end
print( e:GmcLate() )
e.GmcLate = nil
print( e:GmcLate() )
meta.GmcLate = nil
print( e.GmcLate == nil )

-- Vectors, angles: every mix of arguments.
local v, w = Vector( 1, 2, 3 ), Vector( 4, 5, 6 )
print( v + w, w - v )
print( v * 2, 2 * v, v * w )
local copy = Vector( v ) copy.x = 9
print( v.x, copy.x )
v:Add( v ) print( v ) v:Mul( 0.5 ) print( v )
local a = Angle( 10, 20, 30 )
print( a + Angle( 1, 1, 1 ), a - Angle( 1, 1, 1 ), a * 2, a / 2 )
local same = Angle( a ) same.p = 0 print( a.p )
print( ( pcall( function() return v + 1 end ) ), ( pcall( function() return a + v end ) ) )
local turn = Angle( 0, 0, 0 ) turn:RotateAroundAxis( Vector( 0, 0, 1 ), 90 ) print( round( turn.y ), round( turn.p ), round( turn.r ) )

-- Matrices.
local m = Matrix() m:SetTranslation( Vector( 1, 2, 3 ) ) m:Translate( Vector( 1, 0, 0 ) )
print( m:GetTranslation() )
local n = Matrix() n:SetAngles( Angle( 0, 90, 0 ) ) m:Mul( n )
print( round( m:GetAngles().y ), m:Invert(), select( "#", m:SetTranslation( Vector() ) ) )

-- Console variables keep their text; its number is only read once.
local cv = CreateConVar( "gmc_fast_test", "0.5" )
print( cv:GetFloat(), cv:GetInt(), cv:GetBool(), cv:GetString() )
cv:SetString( "abc" ) print( cv:GetFloat(), cv:GetInt(), cv:GetBool(), cv:GetString() )
cv:SetInt( 3 ) print( cv:GetFloat(), cv:GetInt(), cv:GetBool(), cv:GetString() )

-- Bone settings that are zero are not stored, others are, and going back to zero works.
print( e:GetManipulateBonePosition( 1 ), e:GetManipulateBoneAngles( 1 ) )
e:ManipulateBonePosition( 1, Vector( 0, 0, 0 ) ) print( e:GetManipulateBonePosition( 1 ) )
e:ManipulateBonePosition( 1, Vector( 1, 2, 3 ) ) print( e:GetManipulateBonePosition( 1 ) )
e:ManipulateBonePosition( 1, Vector( 0, 0, 0 ) ) print( e:GetManipulateBonePosition( 1 ) )
e:Remove()
