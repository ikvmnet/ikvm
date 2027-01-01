.method System.Int32 $this::loop(System.Int32)
.maxstack 3
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
IL_0000: ldc.i4 0
IL_0005: stloc.0
IL_0006: ldc.i4 0
IL_000b: stloc.1
IL_000c: ldloc.1
IL_000d: ldarg.0
IL_000e: bge.s IL_001e
IL_0010: ldloc.0
IL_0011: ldloc.1
IL_0012: add
IL_0013: stloc.0
IL_0014: ldloc.1
IL_0015: ldc.i4 1
IL_001a: add
IL_001b: stloc.1
IL_001c: br.s IL_000c
IL_001e: ldloc.0
IL_001f: ret
