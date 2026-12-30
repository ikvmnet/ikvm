.method System.Int32 $this::lookupSwitch(System.Int32)
.maxstack 3
.initlocals true
IL_0000: ldarg.0
IL_0001: dup
IL_0002: ldc.i4.s -5
IL_0004: ceq
IL_0006: brfalse IL_0011
IL_000b: pop
IL_000c: br IL_003d
IL_0011: dup
IL_0012: ldc.i4.1
IL_0013: ceq
IL_0015: brfalse IL_0020
IL_001a: pop
IL_001b: br IL_0039
IL_0020: dup
IL_0021: ldc.i4 1000
IL_0026: ceq
IL_0028: brfalse IL_0033
IL_002d: pop
IL_002e: br IL_003b
IL_0033: pop
IL_0034: br IL_003f
IL_0039: ldc.i4.1
IL_003a: ret
IL_003b: ldc.i4.2
IL_003c: ret
IL_003d: ldc.i4.3
IL_003e: ret
IL_003f: ldc.i4.0
IL_0040: ret
