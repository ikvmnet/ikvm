.method System.Int32 $this::returnFromLoopWithFinally(System.Int32)
.maxstack 12
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
.try IL_000d to IL_002d fault handler IL_002d to IL_003f
// line 96
IL_0000: ldc.i4 0
IL_0005: stloc.0
IL_0006: ldloc.0
IL_0007: ldarg.0
IL_0008: bge IL_007f
IL_000d: ldloc.0
IL_000e: ldc.i4 3
IL_0013: ceq
IL_0015: brfalse.s IL_001e
IL_0017: ldloc.0
IL_0018: stloc.1
IL_0019: br IL_0023
IL_001e: leave IL_0041
IL_0023: leave IL_0046
IL_0028: leave IL_003f
IL_002d: ldsfld System.Int32 $this::counter
IL_0032: ldc.i4 1
IL_0037: add
IL_0038: stsfld System.Int32 $this::counter
IL_003d: endfinally
IL_003e: endfinally
IL_003f: br.s IL_003f
IL_0041: br IL_005d
IL_0046: br IL_004b
IL_004b: ldsfld System.Int32 $this::counter
IL_0050: ldc.i4 1
IL_0055: add
IL_0056: stsfld System.Int32 $this::counter
IL_005b: ldloc.1
IL_005c: ret
IL_005d: ldsfld System.Int32 $this::counter
IL_0062: ldc.i4 1
IL_0067: add
IL_0068: stsfld System.Int32 $this::counter
IL_006d: br IL_0072
IL_0072: ldloc.0
IL_0073: ldc.i4 1
IL_0078: add
IL_0079: stloc.0
IL_007a: br IL_0006
IL_007f: ldc.i4 -1
IL_0084: ret
