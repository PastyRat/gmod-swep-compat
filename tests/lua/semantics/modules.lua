module("mymod", package.seeall)
Counter = 0
function Inc() Counter = Counter + 1 return Counter end
print(_NAME, Inc(), Inc())
x = 5
print(x, mymod.x, _G.x, rawget(_G, "x"))
print(package.loaded.mymod == mymod, mymod.Counter)
