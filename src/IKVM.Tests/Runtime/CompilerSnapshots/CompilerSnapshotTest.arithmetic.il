.method System.Int32 $this::arithmetic(System.Int32, System.Int32)
.maxstack 4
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
IL_0011: ldc.i4.7
IL_0012: dup
IL_0013: ldc.i4.m1
IL_0014: bne.un.s IL_001b
IL_0016: pop
IL_0017: pop
IL_0018: ldc.i4.0
IL_0019: br.s IL_001c
IL_001b: rem
IL_001c: ldc.i4.2
IL_001d: shl
IL_001e: ldc.i4.1
IL_001f: shr
IL_0020: ldc.i4.1
IL_0021: shr.un
IL_0022: ldarg.0
IL_0023: xor
IL_0024: ldarg.1
IL_0025: ldarg.0
IL_0026: ldc.i4.m1
IL_0027: xor
IL_0028: and
IL_0029: or
IL_002a: ret
