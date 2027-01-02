.method System.Int64 $this::longs(System.Int64, System.Int64, System.Int32)
.maxstack 5
.initlocals true
// line 19
IL_0000: ldarg.0
IL_0001: ldarg.1
IL_0002: mul
IL_0003: ldarg.0
IL_0004: ldarg.1
IL_0005: dup
IL_0006: ldc.i4.m1
IL_0007: conv.i8
IL_0008: bne.un.s IL_000e
IL_000a: pop
IL_000b: neg
IL_000c: br.s IL_000f
IL_000e: div
IL_000f: add
IL_0010: ldarg.0
IL_0011: ldarg.1
IL_0012: dup
IL_0013: ldc.i4.m1
IL_0014: conv.i8
IL_0015: bne.un.s IL_001d
IL_0017: pop
IL_0018: pop
IL_0019: ldc.i4.0
IL_001a: conv.i8
IL_001b: br.s IL_001e
IL_001d: rem
IL_001e: sub
IL_001f: ldarg.2
IL_0020: ldc.i4.s 63
IL_0022: and
IL_0023: shl
IL_0024: ldarg.2
IL_0025: ldc.i4.s 63
IL_0027: and
IL_0028: shr
IL_0029: ldarg.2
IL_002a: ldc.i4.s 63
IL_002c: and
IL_002d: shr.un
IL_002e: ldarg.0
IL_002f: ldarg.1
IL_0030: ldarg.0
IL_0031: ldc.i8 -1
IL_003a: xor
IL_003b: and
IL_003c: or
IL_003d: xor
IL_003e: ret
