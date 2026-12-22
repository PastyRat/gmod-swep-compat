print(bit.band(0xFF, 0x0F), bit.bor(1, 2, 4), bit.bxor(5, 3), bit.bnot(0), bit.lshift(1, 4), bit.rshift(256, 4))
print(bit.rshift(-1, 28), bit.arshift(-256, 4), bit.tohex(255), bit.tohex(-1, -4), bit.tobit(2^32 + 5), bit.rol(1, 33), bit.bswap(0x12345678) == 0x78563412)
print(math.floor(-3.5), math.ceil(-3.5), math.deg(math.pi), math.rad(180) == math.pi, math.log(math.exp(2)), math.log(8, 2), math.log10(1000))
print(math.ldexp(0.5, 4), math.frexp(8))
