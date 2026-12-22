-- Speed of translated Lua. Each workload runs 4 rounds (Breen compiles hot code after warm-up).
-- The whole chunk is one call, so the total stays under Breen's 1,000,000-loop-iteration guard.
local function bench(name, ops, f)
	local times = {}
	for r = 1, 4 do
		local t0 = os.clock()
		f()
		local ms = (os.clock() - t0) * 1000
		times[#times + 1] = string.format("%.1fms (%.0f ns/op)", ms, ms * 1e6 / ops)
	end
	print(name, table.concat(times, " / "))
end
bench("arith 50k", 50000, function() local x = 0 for i = 1, 50000 do x = x + i * 2 - 1 end return x end)
bench("calls 20k", 20000, function() local function f(a) return a + 1 end local x = 0 for i = 1, 20000 do x = f(x) end end)
bench("array set+get 20k", 40000, function() local t = {} for i = 1, 20000 do t[i] = i end local s = 0 for i = 1, 20000 do s = s + t[i] end end)
bench("field set+get 20k", 40000, function() local t = {} for i = 1, 20000 do t.a = i t.b = t.a + 1 end end)
bench("method calls 20k", 20000, function() local o = {n = 0} function o:inc() self.n = self.n + 1 end for i = 1, 20000 do o:inc() end end)
bench("global lookups 20k", 20000, function() local x = 0 for i = 1, 20000 do x = x + math.abs(-i) end end)
bench("string concat 5k", 5000, function() local s = "" for i = 1, 5000 do s = s .. "x" end end)
