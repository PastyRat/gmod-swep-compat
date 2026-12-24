local print, G = print, _G
outer = { kept = 1 }
module("outer.inner", package.seeall)
function Hi() return "hi" end
print(_NAME, _PACKAGE, G.outer.inner == _M, G.outer.inner.Hi(), G.outer.kept, rawget(G, "outer.inner"))
