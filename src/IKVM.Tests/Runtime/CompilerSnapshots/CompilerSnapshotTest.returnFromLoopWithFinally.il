.method System.Int32 $this::returnFromLoopWithFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
.try IL_0009 to IL_0025 fault handler IL_0025 to IL_0033
// line 96
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldarg.0
IL_0004: bge IL_0067
IL_0009: ldloc.0
IL_000a: ldc.i4.3
IL_000b: ceq
IL_000d: brfalse.s IL_0016
IL_000f: ldloc.0
IL_0010: stloc.1
IL_0011: br IL_001b
IL_0016: leave IL_0035
IL_001b: leave IL_003a
IL_0020: leave IL_0033
IL_0025: ldsfld System.Int32 $this::counter
IL_002a: ldc.i4.1
IL_002b: add
IL_002c: stsfld System.Int32 $this::counter
IL_0031: endfinally
IL_0032: endfinally
IL_0033: br.s IL_0033
IL_0035: br IL_004d
IL_003a: br IL_003f
IL_003f: ldsfld System.Int32 $this::counter
IL_0044: ldc.i4.1
IL_0045: add
IL_0046: stsfld System.Int32 $this::counter
IL_004b: ldloc.1
IL_004c: ret
IL_004d: ldsfld System.Int32 $this::counter
IL_0052: ldc.i4.1
IL_0053: add
IL_0054: stsfld System.Int32 $this::counter
IL_0059: br IL_005e
IL_005e: ldloc.0
IL_005f: ldc.i4.1
IL_0060: add
IL_0061: stloc.0
IL_0062: br IL_0002
IL_0067: ldc.i4.m1
IL_0068: ret
