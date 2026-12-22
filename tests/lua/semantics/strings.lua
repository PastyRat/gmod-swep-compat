local s = "Hello, World"
print(s:len(), s:upper(), s:lower(), s:sub(1, 5), s:sub(-5), s:sub(8, -1), s:sub(0), s:sub(20))
print(s:byte(1), s:byte(-1), string.char(72, 105), s:rep(2, "|"), ("ab"):rep(3), s:reverse())
print(s:find("World"), s:find("o", 6), s:find("l+"), s:find(".", 1, true), s:find("xyz"))
print(s:match("(%a+), (%a+)"), s:match("%d"), ("key=value"):match("(%w+)=(%w+)"))
print(("  trim me  "):match("^%s*(.-)%s*$") .. "|")
print(("hello world"):gsub("o", "0"), ("hello"):gsub("l", "L", 1), ("abc"):gsub("%w", "%0%0"))
print(("hello world"):gsub("(%w+)", "<%1>"), ("x = 1, y = 2"):gsub("(%w+) = (%w+)", "%2 = %1"))
print(("$name is $age"):gsub("%$(%w+)", { name = "Bob", age = 42 }))
print(("abc"):gsub("%w", function(c) return c:upper() .. "." end))
local words = {}
for w in ("one two  three"):gmatch("%a+") do words[#words + 1] = w end
print(#words, table.concat(words, ","))
for k, v in ("a=1, b=2"):gmatch("(%w+)=(%w+)") do print(k, v) end
print(("THE (quick) fox"):find("%((%a+)%)"), ("[[x]]"):match("%b[]"), ("THE (quick) fox"):match("%f[%a]%a+", 5))
print(("f(a(b)c)d"):match("%b()"), ("hello"):find("l", -2), ("aaa"):match("a-b"), ("aaab"):match("a-b"))
print(("%d"):format(3.9), string.format("%5.2f|%-5d|%05d|%x|%X|%o", 3.14159, 42, 42, 255, 255, 8))
print(string.format("%s %s %s", 1, "two", nil), string.format("%q", 'a "quoted"\n line'), string.format("%%"))
print(string.format("%g %g %g %g %g", 100000, 1000000, 0.0001, 0.00001, 1/3))
print(string.format("%e|%.3e|%10.1f|%+d|% d", 12345.678, 0.000123, 2.26, 5, 5))
print(string.format("%c%c%c", 76, 117, 97), string.format("%.3s", "abcdef"), string.format("%5s|%-5s|", "ab", "cd"))
print(tostring(1e308 * 10), #("\0abc"), ("\65\066\x43"):byte(1, 3))
