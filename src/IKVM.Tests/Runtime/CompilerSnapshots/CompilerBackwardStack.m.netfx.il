.method System.Int32 $this::m(System.Int32)
.maxstack 5
.initlocals true
.local [0] System.Int32
IL_0000: ldc.i4 0
IL_0005: br.s IL_0013
IL_0007: ldloc.0
IL_0008: ldarg.0
IL_0009: add
IL_000a: ldarg.0
IL_000b: ldc.i4 -1
IL_0010: add
IL_0011: starg.s 0
IL_0013: ldarg.0
IL_0014: brtrue.s IL_0018
IL_0016: ret
IL_0017: ldloc.0
IL_0018: stloc.0
IL_0019: br.s IL_0007
