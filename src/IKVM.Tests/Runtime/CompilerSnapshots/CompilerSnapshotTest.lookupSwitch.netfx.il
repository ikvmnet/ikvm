.method System.Int32 $this::lookupSwitch(System.Int32)
.maxstack 11
.initlocals true
IL_0000: ldarg.0
IL_0001: dup
IL_0002: ldc.i4 -5
IL_0007: ceq
IL_0009: brfalse.s IL_0011
IL_000b: pop
IL_000c: br IL_0043
IL_0011: dup
IL_0012: ldc.i4 1
IL_0017: ceq
IL_0019: brfalse.s IL_0021
IL_001b: pop
IL_001c: br IL_0037
IL_0021: dup
IL_0022: ldc.i4 1000
IL_0027: ceq
IL_0029: brfalse.s IL_0031
IL_002b: pop
IL_002c: br IL_003d
IL_0031: pop
IL_0032: br IL_0049
IL_0037: ldc.i4 1
IL_003c: ret
IL_003d: ldc.i4 2
IL_0042: ret
IL_0043: ldc.i4 3
IL_0048: ret
IL_0049: ldc.i4 0
IL_004e: ret
