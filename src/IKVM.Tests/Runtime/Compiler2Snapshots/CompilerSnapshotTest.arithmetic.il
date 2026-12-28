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
IL_000a: bne.un IL_0016
IL_000f: pop
IL_0010: neg
IL_0011: br IL_0017
IL_0016: div
IL_0017: ldc.i4.7
IL_0018: rem
IL_0019: ldc.i4.2
IL_001a: shl
IL_001b: ldc.i4.1
IL_001c: shr
IL_001d: ldc.i4.1
IL_001e: shr.un
IL_001f: ldarg.0
IL_0020: xor
IL_0021: ldarg.1
IL_0022: ldarg.0
IL_0023: ldc.i4.m1
IL_0024: xor
IL_0025: and
IL_0026: or
IL_0027: ret
