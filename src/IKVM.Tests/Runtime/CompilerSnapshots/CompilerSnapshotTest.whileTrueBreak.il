.method System.Int32 $this::whileTrueBreak(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldarg.0
IL_0004: ble.s IL_0008
IL_0006: br.s IL_000e
IL_0008: ldloc.0
IL_0009: ldc.i4.2
IL_000a: add
IL_000b: stloc.0
IL_000c: br.s IL_0002
IL_000e: ldloc.0
IL_000f: ret
