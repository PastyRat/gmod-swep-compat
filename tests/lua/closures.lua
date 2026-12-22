local count = 0
local function counter(step)
	local total = 0
	return function(n)
		total = total + (n or step)
		count = count + 1
		return total, count
	end
end
local c = counter(2)
print(c(), c(5))
for i = 1, 3 do
	timer.Simple(i, function() print(i) end)
end
local t = { 10, 20, x = "y", c() }
for k, v in pairs(t) do
	if k == 1 then continue end
	print(k, v and v or "none")
end
local a, b = 1
a, b = b, a
repeat local z = a until z ~= nil
::done::
return t, ...
