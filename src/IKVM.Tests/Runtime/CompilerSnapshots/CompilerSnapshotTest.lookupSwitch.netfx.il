.method System.Int32 $this::lookupSwitch(System.Int32)
.maxstack 11
.initlocals true
IL_0000: ldarg.0
IL_0001: dup
IL_0002: ldc.i4 -5
IL_0007: ceq
IL_0009: brfalse.s IL_000e
IL_000b: pop
IL_000c: br.s IL_0037
IL_000e: dup
IL_000f: ldc.i4 1
IL_0014: ceq
IL_0016: brfalse.s IL_001b
IL_0018: pop
IL_0019: br.s IL_002b
IL_001b: dup
IL_001c: ldc.i4 1000
IL_0021: ceq
IL_0023: brfalse.s IL_0028
IL_0025: pop
IL_0026: br.s IL_0031
IL_0028: pop
IL_0029: br.s IL_003d
IL_002b: ldc.i4 1
IL_0030: ret
IL_0031: ldc.i4 2
IL_0036: ret
IL_0037: ldc.i4 3
IL_003c: ret
IL_003d: ldc.i4 0
IL_0042: ret
