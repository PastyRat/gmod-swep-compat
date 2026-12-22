local r = {}
local j = 0
repeat local k = j j = j + 1 r[#r+1] = k until k >= 2
print(#r)
