.method System.Int32 $this::arithmetic(System.Int32, System.Int32)
.maxstack 10
.initlocals true
// line 17
IL_0000: ldarg.0
IL_0001: ldarg.1
IL_0002: add
IL_0003: ldarg.0
IL_0004: ldarg.1
IL_0005: sub
IL_0006: mul
IL_0007: ldarg.1
IL_0008: dup
IL_0009: ldc.i4.m1
IL_000a: bne.un.s IL_0010
IL_000c: pop
IL_000d: neg
IL_000e: br.s IL_0011
IL_0010: div
IL_0011: ldc.i4 7
IL_0016: dup
IL_0017: ldc.i4.m1
IL_0018: bne.un.s IL_001f
IL_001a: pop
IL_001b: pop
IL_001c: ldc.i4.0
IL_001d: br.s IL_0020
IL_001f: rem
IL_0020: ldc.i4 2
IL_0025: shl
IL_0026: ldc.i4 1
IL_002b: shr
IL_002c: ldc.i4 1
IL_0031: shr.un
IL_0032: ldarg.0
IL_0033: xor
IL_0034: ldarg.1
IL_0035: ldarg.0
IL_0036: ldc.i4 -1
IL_003b: xor
IL_003c: and
IL_003d: or
IL_003e: ret
