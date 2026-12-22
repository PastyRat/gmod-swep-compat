print( util.TableToJSON( { 1, 2.5, "x", true } ) )
print( util.TableToJSON( {} ) )
print( util.TableToJSON( { a = { b = "q\"\\\n" } } ) )
print( util.TableToJSON( { v = Vector( 1, 2, 3 ) } ), util.TableToJSON( { Angle( 4, 5, 6 ) } ) )
print( util.TableToJSON( { f = print } ) )
print( util.TableToJSON( { [2] = "two" } ) )
print( util.TableToJSON( { x = 1 }, true ) )

local t = util.JSONToTable( [[ { "name": "Bob", "n": -1.5e2, "ok": true, "no": false, "nil": null, "list": [1, [2, 3], {}], "5": "five", "05": "zero" } ]] )
print( t.name, t.n, t.ok, t.no, t["nil"], #t.list, t.list[2][1], next( t.list[3] ) )
print( t[5], t["5"], t["05"] )
local v = util.JSONToTable( '{"v":"[1 2 3]","a":"{4 5 6}","s":"[not a vector]"}' )
print( type( v.v ), v.v, type( v.a ), v.a.p, v.a.y, v.a.r, v.s )
local raw = util.JSONToTable( '{"5":"[1 2 3]"}', false, true )
print( raw["5"], raw[5] )
print( util.JSONToTable( '["\\u0041\\u00e9\\n"]' )[1] == "A\195\169\n" )
print( #util.JSONToTable( '["\\ud83d\\ude00"]' )[1] )
for _, bad in ipairs( { "", "{", "[1,]", "{\"a\":}", "nope", "[1] x", "\"text\"", "{a:1}" } ) do io_bad = util.JSONToTable( bad ) if io_bad ~= nil then print( "accepted", bad ) end end

local back = util.JSONToTable( util.TableToJSON( { list = { 1, 2, 3 }, deep = { a = { b = Vector( 7, 8, 9 ) } }, s = "caf\195\169" } ) )
print( back.list[3], back.deep.a.b, back.s == "caf\195\169" )
local loop = {} loop.me = loop
print( ( pcall( util.TableToJSON, loop ) ) )
print( pcall( util.TableToJSON, 5 ) )
-- deeper than the script engine allows calls to nest
local deep = {} local d = deep for i = 1, 300 do d.x = {} d = d.x end d.x = "end"
local r, n = util.JSONToTable( util.TableToJSON( deep ) ), 0 while istable( r ) do r = r.x n = n + 1 end
print( r, n )
