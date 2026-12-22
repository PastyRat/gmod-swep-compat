local a, b = 1, 2
if a != b && !(a > b) || false then print("glua ops") end
// line comment
/* block
comment */
local t = {}
for i = 1, 5 do
  if i % 2 == 0 then continue end
  t[#t + 1] = i
end
print(table.concat(t, ","))
local s = "esc: \x41\65\u{48}\z
           end"
print(s)
print(0x1F, 1e2, .5)
