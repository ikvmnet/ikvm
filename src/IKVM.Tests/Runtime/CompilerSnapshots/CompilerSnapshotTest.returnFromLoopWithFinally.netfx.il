.method System.Int32 $this::returnFromLoopWithFinally(System.Int32)
.maxstack 12
.initlocals true
.local [0] System.Int32
.local [1] System.Int32
.try IL_000a to IL_0021 fault handler IL_0021 to IL_0033
// line 96
IL_0000: ldc.i4 0
IL_0005: stloc.0
IL_0006: ldloc.0
IL_0007: ldarg.0
IL_0008: bge.s IL_0067
IL_000a: ldloc.0
IL_000b: ldc.i4 3
IL_0010: ceq
IL_0012: brfalse.s IL_0018
IL_0014: ldloc.0
IL_0015: stloc.1
IL_0016: br.s IL_001a
IL_0018: leave.s IL_0035
IL_001a: leave.s IL_0037
IL_001c: leave IL_0033
IL_0021: ldsfld System.Int32 $this::counter
IL_0026: ldc.i4 1
IL_002b: add
IL_002c: stsfld System.Int32 $this::counter
IL_0031: endfinally
IL_0032: endfinally
IL_0033: br.s IL_0033
IL_0035: br.s IL_004b
IL_0037: br.s IL_0039
IL_0039: ldsfld System.Int32 $this::counter
IL_003e: ldc.i4 1
IL_0043: add
IL_0044: stsfld System.Int32 $this::counter
IL_0049: ldloc.1
IL_004a: ret
IL_004b: ldsfld System.Int32 $this::counter
IL_0050: ldc.i4 1
IL_0055: add
IL_0056: stsfld System.Int32 $this::counter
IL_005b: br.s IL_005d
IL_005d: ldloc.0
IL_005e: ldc.i4 1
IL_0063: add
IL_0064: stloc.0
IL_0065: br.s IL_0006
IL_0067: ldc.i4 -1
IL_006c: ret
