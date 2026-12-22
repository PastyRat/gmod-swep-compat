--@require tests/lua/gmod/prelude.lua
--@require gmod:lua/includes/extensions/string.lua
--@require gmod:lua/includes/extensions/table.lua
--@require gmod:lua/includes/extensions/math.lua
print(table.concat(string.Explode(",", "a,b,,c"), "|"))
print(string.Trim("  hi  ") .. "|", ("Hello"):StartsWith("He"), ("Hello"):EndsWith("lo"), string.Replace("a.b.c", ".", "-"))
print(string.Comma(1234567), string.FormattedTime(125, "%02i:%02i"), string.NiceSize(2048))
local t = {a = 1, b = {c = 2}}
local copy = table.Copy(t)
copy.b.c = 3
print(t.b.c, copy.b.c, table.Count(t), table.HasValue({1, 2, 3}, 2), table.KeyFromValue({x = 5}, 5))
print(table.concat(table.GetKeys({z = 1}), ","), #table.Add({1, 2}, {3}), table.IsEmpty({}), table.Random({7}))
print(math.Clamp(15, 0, 10), math.Round(2.567, 2), math.Remap(5, 0, 10, 0, 100), math.Approach(0, 10, 3), math.Truncate(-2.7))
print(string.ToTable("abc")[2], string.Split("x y", " ")[2], string.Left("hello", 2), string.Right("hello", 3), ("abc"):upper())
