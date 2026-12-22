local fns = {}
for i = 1, 3 do fns[i] = function() return i end end
print(fns[1](), fns[2](), fns[3]())
local function counter()
  local n = 0
  return function() n = n + 1 return n end, function() return n end
end
local inc, get = counter()
inc() inc()
print(get(), inc(), get())
local acc = {}
local i = 10
while i > 0 do
  i = i - 3
  if i == 4 then continue end
  acc[#acc + 1] = i
end
print(table.concat(acc, ","))
local r = {}
local j = 0
repeat local k = j * 2 j = j + 1 r[#r + 1] = k until k >= 6
print(table.concat(r, ","))
local down = {}
for x = 10, 1, -4 do down[#down + 1] = x end
print(table.concat(down, ","))
local fl = {}
for x = 0, 1, 0.25 do fl[#fl + 1] = x end
print(table.concat(fl, " "))
for x = 1, 0 do print("never") end
local function fact(n) if n <= 1 then return 1 end return n * fact(n - 1) end
print(fact(10), fact(20))
local function va(...) local t = {...} return select("#", ...), #t, ... end
print(va(1, nil, 3))
print((va(1, 2)))
local function tail(...) return ... end
print(tail(), tail(nil), tail(1, 2, 3))
local t = {va(4, 5)}
print(#t, t[1], t[3], t[4])
for idx = 1, 3 do
  if idx == 2 then goto skip end
  print("idx", idx)
  ::skip::
end
do
  local x = 1
  local function inner() return x end
  x = 2
  print(inner())
end
local obj = {n = 0}
function obj:add(v) self.n = self.n + v return self end
print(obj:add(1):add(2).n)
