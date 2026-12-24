-- matrices
local m = Matrix()
print( m:IsIdentity(), m:GetTranslation(), m:GetAngles(), m:GetScale() )
m:SetTranslation( Vector( 1, 2, 3 ) )
m:Rotate( Angle( 0, 90, 0 ) )
print( m * Vector( 10, 0, 0 ) )
m:Translate( Vector( 5, 0, 0 ) )
print( m:GetTranslation(), m:GetForward() )
local inv = m:GetInverse()
print( inv * ( m * Vector( 4, 5, 6 ) ) )
print( m:GetField( 1, 4 ), m:GetField( 4, 4 ) )

-- places and turns
local pos, ang = LocalToWorld( Vector( 10, 0, 0 ), Angle( 0, 45, 0 ), Vector( 1, 1, 1 ), Angle( 0, 90, 0 ) )
print( pos, ang )
local lp, la = WorldToLocal( pos, ang, Vector( 1, 1, 1 ), Angle( 0, 90, 0 ) )
print( lp, la )

-- vectors and angles by index, copies stay apart
local v = Vector( 1, 2, 3 )
print( v[1], v[2], v[3], Vector( v ) == v, v:Dot( v ) )
local a = Angle( 10, 20, 30 )
local b = Angle( a )
b.p = 0
print( a, b )

-- numbers that mean true and false, and missing values
print( CreateConVar( "test_CaseBlind", "3" ):GetInt(), GetConVar( "TEST_caseblind" ):GetFloat(), GetConVar( "test_not_there" ) )
print( physenv.GetPerformanceSettings().MaxVelocity )
physenv.SetPerformanceSettings( { MaxVelocity = 9000 } )
print( physenv.GetPerformanceSettings().MaxVelocity )
physenv.SetPerformanceSettings( { MaxVelocity = 4000 } )

-- a trace that hits nothing far above everything, written into a table given for it
local out = {}
local ret = util.TraceLine( { start = Vector( 0, 0, 90000 ), endpos = Vector( 0, 0, 90100 ), output = out } )
print( out.Hit, out.Fraction, out.HitPos, out.StartPos )

print( util.Base64Encode( "gun" ), util.Base64Decode( "Z3Vu" ) )
print( #ents.GetAll() == ents.GetCount(), STENCIL_EQUAL, STENCIL_KEEP )
print( sound.EmitHint( 1, Vector(), 10, 1 ), util.GetSurfaceData( 0 ), chat.AddText( "x" ) )
