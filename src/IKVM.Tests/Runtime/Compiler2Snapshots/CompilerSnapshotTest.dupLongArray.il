.method System.Int64 $this::dupLongArray(System.Int64[], System.Int32)
.maxstack 5
.initlocals true
.local [0] System.Int32
.local [1] System.Int64[]
.local [2] System.Int64
.local [3] System.Int32
.local [4] System.Int64[]
.local [5] System.Int64
// line 86
IL_0000: ldarg.0
IL_0001: ldarg.1
IL_0002: stloc.0
IL_0003: stloc.1
IL_0004: ldloc.1
IL_0005: ldloc.0
IL_0006: ldloc.1
IL_0007: ldloc.0
IL_0008: ldelem.i8
IL_0009: stloc.2
IL_000a: stloc.0
IL_000b: stloc.1
IL_000c: ldloc.2
IL_000d: ldloc.1
IL_000e: ldloc.0
IL_000f: ldloc.2
IL_0010: ldc.i4.1
IL_0011: conv.i8
IL_0012: add
IL_0013: stelem.i8
IL_0014: ldarg.0
IL_0015: ldarg.1
IL_0016: stloc.3
IL_0017: stloc.s 4
IL_0019: ldloc.s 4
IL_001b: ldloc.3
IL_001c: ldloc.s 4
IL_001e: ldloc.3
IL_001f: ldelem.i8
IL_0020: ldc.i4.1
IL_0021: conv.i8
IL_0022: sub
IL_0023: stloc.s 5
IL_0025: stloc.3
IL_0026: stloc.s 4
IL_0028: ldloc.s 5
IL_002a: ldloc.s 4
IL_002c: ldloc.3
IL_002d: ldloc.s 5
IL_002f: stelem.i8
IL_0030: add
IL_0031: ret
