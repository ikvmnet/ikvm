.method System.Int32 $this::loop(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldc.i4.0
IL_0003: stloc.1
IL_0004: ldloc.1
IL_0005: ldarg.0
IL_0006: bge.s IL_0012
IL_0008: ldloc.0
IL_0009: ldloc.1
IL_000a: add
IL_000b: stloc.0
IL_000c: ldloc.1
IL_000d: ldc.i4.1
IL_000e: add
IL_000f: stloc.1
IL_0010: br.s IL_0004
IL_0012: ldloc.0
IL_0013: ret
