-- Run in play by tests/compat_check.py, in the server's Lua state: the general behaviour addons rely on.
-- Returns one line per check; a line that starts with FAIL is a failure.
local out = {}
local function check( name, ok, ... )
	local more = {}
	for i = 1, select( "#", ... ) do more[i] = tostring( ( select( i, ... ) ) ) end
	out[#out + 1] = ( ok and "ok   " or "FAIL " ) .. name .. ( #more > 0 and ": " .. table.concat( more, ", " ) or "" )
end
local function try( name, f )
	local ok, err = pcall( f )
	if not ok then check( name, false, err ) end
end

local ply = player.GetAll()[1]
local wep = ply:GetActiveWeapon()

try( "player health", function()
	local m, ar = ply:GetMaxHealth(), ply:Armor()
	ply:SetMaxHealth( 100 )
	ply:SetHealth( 40 )
	check( "a hurt player", ply:Health() == 40 and ply:GetMaxHealth() == 100, ply:Health(), ply:GetMaxHealth() )
	ply:SetHealth( math.min( ply:GetMaxHealth(), ply:Health() + 25 ) )
	check( "a medkit heals", ply:Health() == 65, ply:Health() )
	ply:SetArmor( 30 )
	check( "armor", ply:Armor() == 30, ply:Armor() )
	ply:SetArmor( ar ) ply:SetMaxHealth( m )
	ply:SetHealth( 100000 )      -- the npc shoots back at whoever shot it
end )

local npc
try( "finding", function()
	local found = ents.FindByClass( "npc_*" )
	npc = found[1]
	check( "FindByClass npc_*", #found >= 1 and IsValid( npc ) and npc:IsNPC(), #found, npc and npc:GetClass() )
	check( "FindByClass with a star inside", #ents.FindByClass( "n*c_*i*" ) >= 1 )
	check( "FindByClass, no such class", #ents.FindByClass( "npc" ) == 0 )
	local seen, twice, weapon = {}, 0, false
	for _, e in ipairs( ents.GetAll() ) do
		if seen[e] then twice = twice + 1 end
		seen[e] = true
	end
	check( "GetAll has the npc and player once", seen[npc] and seen[ply] and twice == 0, #ents.GetAll(), twice )
	if IsValid( wep ) then check( "GetAll has the weapon", seen[wep] and #ents.FindByClass( wep:GetClass() ) >= 1 ) end
	local near = false
	for _, e in ipairs( ents.FindInSphere( npc:GetPos(), 20 ) ) do near = near or e == npc end
	check( "FindInSphere finds the npc", near )
	near = false
	for _, e in ipairs( ents.FindInBox( npc:GetPos() - Vector( 20, 20, 20 ), npc:GetPos() + Vector( 20, 20, 80 ) ) ) do near = near or e == npc end
	check( "FindInBox finds the npc", near )
end )

try( "npc health", function()
	npc:SetMaxHealth( 200 )
	npc:SetHealth( 150 )
	check( "npc health", npc:Health() == 150 and npc:GetMaxHealth() == 200, npc:Health(), npc:GetMaxHealth() )
end )

try( "entity health", function()
	local e = ents.Create( "base_anim" )
	e:SetPos( ply:GetPos() + Vector( 0, 0, 200 ) )
	check( "no health to begin with", e:Health() == 0, e:Health() )
	e:SetMaxHealth( 80 ) e:SetHealth( 55 )
	check( "scripted entity health", e:Health() == 55 and e:GetMaxHealth() == 80, e:Health(), e:GetMaxHealth() )
	e:Remove()
end )

try( "pellets", function()
	local seen, src = {}, ply:GetShootPos()
	local before = npc:Health()
	ply:FireBullets( { Num = 8, Src = src, Dir = ( npc:GetPos() + Vector( 0, 0, 45 ) - src ):GetNormalized(), Spread = Vector( 0, 0, 0 ), Damage = 16, Tracer = 0, Attacker = ply,
		Callback = function( att, tr, dmg ) seen[#seen + 1] = dmg:GetDamage() dmg:ScaleDamage( 0.5 ) seen.hit = tr.Entity seen.surf = util.GetSurfacePropName( tr.SurfaceProps ) seen.mat = tr.MatType end } )
	local same = #seen == 8
	for _, d in ipairs( seen ) do same = same and d == 16 end
	check( "each pellet starts at full damage", same, table.concat( seen, " " ) )
	check( "8 pellets of 16 halved do 64", seen.hit == npc and before - npc:Health() == 64, seen.hit, before - npc:Health() )
	check( "surface of an npc", seen.surf == "flesh" and seen.mat == MAT_FLESH, seen.surf, seen.mat )
	local down = util.TraceLine( { start = src, endpos = src - Vector( 0, 0, 500 ), filter = ply } )
	check( "surface of the ground", down.Hit and util.GetSurfacePropName( down.SurfaceProps ) ~= "" and down.MatType > 0, util.GetSurfacePropName( down.SurfaceProps ), down.MatType )
	local hull = util.TraceEntity( { start = src, endpos = src - Vector( 0, 0, 500 ), filter = ply }, ply )
	check( "TraceEntity", hull.Hit and hull.HitPos.z > down.HitPos.z - 1, hull.HitPos, down.HitPos )
end )

try( "bullets fired by bullets", function()
	local count, src = 0, ply:GetShootPos()
	local b = { Num = 1, Src = src, Dir = Vector( 0, 0, -1 ), Spread = Vector( 0, 0, 0 ), Damage = 0, Tracer = 0, Attacker = ply }
	b.Callback = function() count = count + 1 if count < 40 then ply:FireBullets( b ) end end
	ply:FireBullets( b )
	check( "40 bullets, each fired by the last", count == 40, count )
end )

try( "an entity's bullets", function()
	local mine, sum = ply:Health(), 0
	for _, x in ipairs( ents.FindInSphere( ply:GetPos(), 60 ) ) do if x ~= ply and x ~= npc then sum = sum + 1 x:TakeDamage( 5, npc, npc ) end end
	check( "damage to things around the player isn't the player's", ply:Health() == mine, sum, mine - ply:Health() )
	local ok = pcall( function() NULL:SetNWInt( "x", 1 ) end )
	check( "NULL:SetNWInt is an error", not ok )
	local e = ents.Create( "base_anim" )
	local before, to = npc:Health(), npc:GetPos() + Vector( 0, 0, 45 )
	e:SetPos( to + ( ply:GetShootPos() - to ):GetNormalized() * 60 )
	e:Spawn()
	e:FireBullets( { Num = 1, Src = e:GetPos(), Dir = ( to - e:GetPos() ):GetNormalized(), Damage = 7, Attacker = ply } )
	check( "a turret's bullet does its damage", before - npc:Health() == 7, before - npc:Health() )
	e:Remove()
end )

try( "IsValid", function()
	check( "nil, false, a table and NULL aren't valid", not IsValid( nil ) and not IsValid( false ) and not IsValid( {} ) and not IsValid( NULL ) )
	check( "an entity and the player are", IsValid( ply ) and IsValid( npc ) )
	check( "an object's own answer is given back", IsValid( { IsValid = function( t ) return t.answer end, answer = 5 } ) == 5 )
	check( "IsValid = false is not valid", IsValid( { IsValid = false } ) == false )
	check( "a number is an error, as in GMod", not pcall( IsValid, 5 ) )
end )

try( "class fields of a weapon nobody has touched yet", function()
	-- A new weapon reads its class's functions through its bases until something needs them all: both lookups must see them.
	local base, child = { "first", Base = "weapon_base", GmcBaseOnly = function() return "base" end }, { Base = "gmc_test_base" }
	weapons.Register( base, "gmc_test_base" )
	weapons.Register( child, "gmc_test_child" )
	for _, cls in ipairs( { "gmc_test_base", "gmc_test_child" } ) do
		local made = weapons.Get( cls )
		check( cls .. " finds its base's function", made.GmcBaseOnly ~= nil and made:GmcBaseOnly() == "base" )
		check( cls .. " finds its base's positional entry", weapons.Get( cls )[1] == "first", weapons.Get( cls )[1] )
	end
	local w = ply:GetActiveWeapon()
	if IsValid( w ) and w.Base then
		local seen, missing = 0, ""
		for k, v in pairs( weapons.GetStored( w:GetClass() ) or {} ) do
			if isfunction( v ) then seen = seen + 1 if w[k] == nil then missing = missing .. " " .. k end end
		end
		check( "the weapon in hand has all of its class's functions", missing == "", seen, missing )
		-- What isn't there is remembered too: that must not hide a field set later, here or on another weapon.
		check( "a field that isn't there", w.GmcLater == nil and w.GmcLater == nil )
		w.GmcLater = 5
		check( "is seen once it is set", w.GmcLater == 5, w.GmcLater )
		w.GmcLater = nil
		check( "and gone again", w.GmcLater == nil )
	end
end )

try( "the two states' own fields on a player", function()
	-- Shared weapon code keeps cooldowns on its owner, and runs once in each state: neither may see the other's as its own.
	ply.GmcCooldown = 1
	check( "the server's field", ply.GmcCooldown == 1 )
	ply.GmcCooldown = nil
	check( "cleared", ply.GmcCooldown == nil )
end )

try( "a table changed while it is walked", function()
	local t, seen = {}, 0
	for i = 1, 20 do t["k" .. i] = i end
	for k, v in pairs( t ) do seen = seen + 1 t[k] = nil end
	check( "removing fields in pairs", seen == 20 and next( t ) == nil, seen )
	local vm = ply:GetViewModel()
	if IsValid( vm ) and vm:GetBoneCount() > 3 then
		for i = 1, 3 do vm:ManipulateBoneScale( 2, Vector( 0, 0, 0 ) ) end
		local hidden = vm:GetManipulateBoneScale( 2 )
		for i = 1, 3 do vm:ManipulateBoneScale( 2, Vector( 1, 1, 1 ) ) end
		check( "a bone scale set again and again", hidden == Vector( 0, 0, 0 ) and vm:GetManipulateBoneScale( 2 ) == Vector( 1, 1, 1 ), hidden )
		local was = vm:GetBodygroup( 1 )
		vm:SetBodygroup( 1, 1 ) vm:SetBodygroup( 1, 1 )
		check( "a body group set twice", vm:GetBodygroup( 1 ) == 1, vm:GetBodygroup( 1 ) )
		vm:SetBodygroup( 1, was )
	end
end )

try( "view model", function()
	local vm = ply:GetViewModel()
	local showing = vm:IsValid()
	check( "the same view model every time", vm == ply:GetViewModel() and vm == ply:GetViewModel( 0 ) and vm ~= ply:GetViewModel( 1 ), "showing " .. tostring( showing ) )
	check( "no second view model", not IsValid( ply:GetViewModel( 1 ) ) )
	check( "GetPos and GetAngles", isvector( vm:GetPos() ) and isangle( vm:GetAngles() ) and vm:GetPos():Distance( ply:EyePos() ) < 60, vm:GetPos(), ply:EyePos() )
	check( "GetClass", vm:GetClass() == "viewmodel", vm:GetClass() )
	local at = vm:GetAttachment( vm:LookupAttachment( "muzzle" ) ) or vm:GetAttachment( 1 )
	check( "GetAttachment", showing == false or ( istable( at ) and isvector( at.Pos ) and at.Pos:Distance( ply:EyePos() ) < 200 ), at and at.Pos )
	local bones, named, back = vm:GetBoneCount(), 0, 0
	for i = 0, bones - 1 do
		local n = vm:GetBoneName( i )
		if isstring( n ) and n ~= "__INVALIDBONE__" then named = named + 1 end
		if vm:LookupBone( string.upper( n ) ) == i then back = back + 1 end
	end
	check( "bones", named == bones and back == bones and ( bones > 0 ) == showing, bones, named, back )
	check( "bone that isn't there", vm:LookupBone( "no such bone" ) == nil and vm:GetBoneName( 999 ) == "__INVALIDBONE__" and vm:GetBoneParent( 999 ) == -1 )
	local far = 0
	for i = 0, bones - 1 do
		local p = vm:GetBonePosition( i )
		far = math.max( far, p:Distance( vm:GetPos() ) )
	end
	check( "bone positions", far < 300, far )
	vm:ManipulateBonePosition( 0, Vector( 1, 2, 3 ) ) vm:ManipulateBoneAngles( 0, Angle( 1, 2, 3 ) )
	check( "ManipulateBone* is kept", vm:GetManipulateBonePosition( 0 ) == Vector( 1, 2, 3 ) and vm:GetManipulateBoneAngles( 0 ) == Angle( 1, 2, 3 ) and vm:GetManipulateBoneScale( 5 ) == Vector( 1, 1, 1 ) )
	vm:ManipulateBonePosition( 0, Vector() ) vm:ManipulateBoneAngles( 0, Angle() )
	vm:SetNWInt( "x", 3 )
	vm:GetTable().mine = 1
	check( "its own table", vm.mine == 1 and ply.mine == nil )
	check( "networked values", vm:GetNWInt( "x" ) == 3 )
	-- every other method addons call must at least not fail
	vm:SetPlaybackRate( 1 ) vm:SetNoDraw( false ) vm:SetColor( Color( 255, 255, 255 ) ) vm:SetMaterial( "" ) vm:SetBodygroup( 0, 0 ) vm:SetSubMaterial( 0, "" ) vm:SetPoseParameter( "x", 1 )
	vm:GetCycle() vm:GetSkin() vm:GetModel() vm:GetSequence() vm:SequenceDuration() vm:GetForward() vm:EntIndex() vm:GetAttachments() vm:GetParent() vm:GetOwner() vm:Remove()
	check( "still there after Remove", vm:IsValid() == showing and ply:Alive() )
	if showing then check( "sequence that isn't there", vm:LookupSequence( "no_such_clip" ) == -1, vm:LookupSequence( "no_such_clip" ) ) end
end )

if IsValid( wep ) and wep.Primary and ( wep.Primary.ClipSize or 0 ) > 0 then
	try( "reload", function()
		ply:GiveAmmo( 200, wep.Primary.Ammo )
		wep:SetClip1( 0 )
		wep.ReloadTime = 77
		local ok = wep:DefaultReload( ACT_VM_RELOAD )
		wep.ReloadTime = nil
		out[#out + 1] = "RELOAD\t" .. wep:GetClass() .. "\t" .. tostring( wep.ViewModel ) .. "\t" .. tostring( ok ) .. "\t" .. ( wep:GetNextPrimaryFire() - CurTime() ) .. "\t" .. ply:GetViewModel():SequenceDuration()
	end )
end

try( "console commands", function()
	COMPAT_RAN = nil
	concommand.Add( "gmc_compat_test", function( p, c, a ) COMPAT_RAN = tostring( p == ply ) .. " " .. table.concat( a, "|" ) end )
	ply:ConCommand( "gmc_compat_test one \"two three\"" )
	check( "queued, not run at once", COMPAT_RAN == nil )
end )
return table.concat( out, "\n" )
