local function va(...) return select("#", ...), ... end
print(va(1, 2))
