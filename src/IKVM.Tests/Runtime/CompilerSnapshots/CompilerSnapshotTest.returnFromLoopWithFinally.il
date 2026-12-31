.method System.Int32 $this::returnFromLoopWithFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
.try IL_0006 to IL_0019 fault handler IL_0019 to IL_0027
// line 96
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldarg.0
IL_0004: bge.s IL_004f
IL_0006: ldloc.0
IL_0007: ldc.i4.3
IL_0008: ceq
IL_000a: brfalse.s IL_0010
IL_000c: ldloc.0
IL_000d: stloc.1
IL_000e: br.s IL_0012
IL_0010: leave.s IL_0029
IL_0012: leave.s IL_002b
IL_0014: leave IL_0027
IL_0019: ldsfld System.Int32 $this::counter
IL_001e: ldc.i4.1
IL_001f: add
IL_0020: stsfld System.Int32 $this::counter
IL_0025: endfinally
IL_0026: endfinally
IL_0027: br.s IL_0027
IL_0029: br.s IL_003b
IL_002b: br.s IL_002d
IL_002d: ldsfld System.Int32 $this::counter
IL_0032: ldc.i4.1
IL_0033: add
IL_0034: stsfld System.Int32 $this::counter
IL_0039: ldloc.1
IL_003a: ret
IL_003b: ldsfld System.Int32 $this::counter
IL_0040: ldc.i4.1
IL_0041: add
IL_0042: stsfld System.Int32 $this::counter
IL_0047: br.s IL_0049
IL_0049: ldloc.0
IL_004a: ldc.i4.1
IL_004b: add
IL_004c: stloc.0
IL_004d: br.s IL_0002
IL_004f: ldc.i4.m1
IL_0050: ret
