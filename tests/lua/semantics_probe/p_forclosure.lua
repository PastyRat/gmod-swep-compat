local fns = {}
for i = 1, 2 do fns[i] = function() return i end end
print(fns[2]())
