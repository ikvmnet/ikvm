.method System.Int32 $this::returnFromLoopWithFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
.try IL_0009 to IL_0028 fault handler IL_0028 to IL_0036
// line 96
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldarg.0
IL_0004: bge IL_006a
IL_0009: ldloc.0
IL_000a: ldc.i4.3
IL_000b: ceq
IL_000d: brfalse IL_0019
IL_0012: ldloc.0
IL_0013: stloc.1
IL_0014: br IL_001e
IL_0019: leave IL_0038
IL_001e: leave IL_003d
IL_0023: leave IL_0036
IL_0028: ldsfld System.Int32 $this::counter
IL_002d: ldc.i4.1
IL_002e: add
IL_002f: stsfld System.Int32 $this::counter
IL_0034: endfinally
IL_0035: endfinally
IL_0036: br.s IL_0036
IL_0038: br IL_0050
IL_003d: br IL_0042
IL_0042: ldsfld System.Int32 $this::counter
IL_0047: ldc.i4.1
IL_0048: add
IL_0049: stsfld System.Int32 $this::counter
IL_004e: ldloc.1
IL_004f: ret
IL_0050: ldsfld System.Int32 $this::counter
IL_0055: ldc.i4.1
IL_0056: add
IL_0057: stsfld System.Int32 $this::counter
IL_005c: br IL_0061
IL_0061: ldloc.0
IL_0062: ldc.i4.1
IL_0063: add
IL_0064: stloc.0
IL_0065: br IL_0002
IL_006a: ldc.i4.m1
IL_006b: ret
