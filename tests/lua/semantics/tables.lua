local t = {10, 20, 30}
table.insert(t, 40)
table.insert(t, 1, 5)
print(#t, table.concat(t, " "))
print(table.remove(t), table.remove(t, 1), #t, table.concat(t, ","))
local s = {5, 2, 8, 1, 9, 3}
table.sort(s)
print(table.concat(s, " "))
table.sort(s, function(a, b) return a > b end)
print(table.concat(s, " "))
local names = {"bob", "Alice", "carol"}
table.sort(names)
print(table.concat(names, " "))
local keys = {}
for k in pairs({x = 1, y = 2, z = 3, 1, 2}) do keys[#keys + 1] = tostring(k) end
table.sort(keys)
print(table.concat(keys, " "))
local sum = 0
for i, v in ipairs({1, 2, 3, nil, 5}) do sum = sum + v end
print(sum)
local h = {}
h[1] = "a" h[2] = "b" h[4] = "d"
print(#h == 2 or #h == 4, h[3], h[4])
h[3] = "c"
print(#h, table.concat(h))
local n = {}
n[1.0] = "one" n[2] = "two"
print(n[1], #n, n["1"])
print(next({}), type(next({a = 1})), rawget({a = 1}, "a"), rawequal(t, t), unpack({1, 2, 3}))
print(table.maxn({1, 2, [10] = 3}), #{n = 1}, select("#", unpack({1, nil, 3}, 1, 3)))
local d = {a = 1}
d.a = nil
print(next(d))
local big = {}
for i = 1, 100 do big[i] = i end
for i = 1, 100 do if i % 2 == 0 then big[i] = nil end end
local c = 0 for _ in pairs(big) do c = c + 1 end
print(c, big[99], big[100])
local nested = {a = {b = {c = "deep"}}}
print(nested.a.b.c, nested["a"]["b"].c)
