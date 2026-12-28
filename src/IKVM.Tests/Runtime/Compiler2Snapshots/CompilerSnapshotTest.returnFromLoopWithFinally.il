.method System.Int32 $this::returnFromLoopWithFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
.try IL_0009 to IL_0021 fault handler IL_0021 to IL_002f
// line 96
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldarg.0
IL_0004: bge IL_0052
IL_0009: ldloc.0
IL_000a: ldc.i4.3
IL_000b: beq IL_0015
IL_0010: leave IL_003d
IL_0015: ldloc.0
IL_0016: stloc.1
IL_0017: leave IL_002f
IL_001c: leave IL_002f
IL_0021: ldsfld System.Int32 $this::counter
IL_0026: ldc.i4.1
IL_0027: add
IL_0028: stsfld System.Int32 $this::counter
IL_002d: endfinally
IL_002e: endfinally
IL_002f: ldsfld System.Int32 $this::counter
IL_0034: ldc.i4.1
IL_0035: add
IL_0036: stsfld System.Int32 $this::counter
IL_003b: ldloc.1
IL_003c: ret
IL_003d: ldsfld System.Int32 $this::counter
IL_0042: ldc.i4.1
IL_0043: add
IL_0044: stsfld System.Int32 $this::counter
IL_0049: ldloc.0
IL_004a: ldc.i4.1
IL_004b: add
IL_004c: stloc.0
IL_004d: br IL_0002
IL_0052: ldc.i4.m1
IL_0053: ret
