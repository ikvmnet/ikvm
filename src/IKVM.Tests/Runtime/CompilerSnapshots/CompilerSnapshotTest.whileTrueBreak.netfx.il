.method System.Int32 $this::whileTrueBreak(System.Int32)
.maxstack 5
.initlocals true
.local [0] System.Int32
IL_0000: ldc.i4 0
IL_0005: stloc.0
IL_0006: ldloc.0
IL_0007: ldarg.0
IL_0008: ble.s IL_000c
IL_000a: br.s IL_0016
IL_000c: ldloc.0
IL_000d: ldc.i4 2
IL_0012: add
IL_0013: stloc.0
IL_0014: br.s IL_0006
IL_0016: ldloc.0
IL_0017: ret
