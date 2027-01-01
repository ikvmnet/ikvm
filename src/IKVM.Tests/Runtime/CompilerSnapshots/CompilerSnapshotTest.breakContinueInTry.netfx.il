.method System.Int32 $this::breakContinueInTry(System.Int32)
.maxstack 26
.initlocals true
.local [0] System.Int32
.try IL_0006 to IL_001d fault handler IL_001d to IL_002f
.try IL_004a to IL_005f fault handler IL_005f to IL_0071
.try IL_008c to IL_009a catch System.Exception handler IL_009a to IL_00af
.try IL_008c to IL_00b6 fault handler IL_00b6 to IL_00c8
// line 51
IL_0000: ldc.i4 0
IL_0005: stloc.0
IL_0006: ldloc.0
IL_0007: ldloc.0
IL_0008: ldc.i4 1
IL_000d: add
IL_000e: stloc.0
IL_000f: ldarg.0
IL_0010: ble.s IL_0014
IL_0012: br.s IL_0016
IL_0014: leave.s IL_0031
IL_0016: leave.s IL_0033
IL_0018: leave IL_002f
IL_001d: ldsfld System.Int32 $this::counter
IL_0022: ldc.i4 1
IL_0027: add
IL_0028: stsfld System.Int32 $this::counter
IL_002d: endfinally
IL_002e: endfinally
IL_002f: br.s IL_002f
IL_0031: br.s IL_004a
IL_0033: br.s IL_0035
IL_0035: ldsfld System.Int32 $this::counter
IL_003a: ldc.i4 1
IL_003f: add
IL_0040: stsfld System.Int32 $this::counter
IL_0045: br IL_00fc
IL_004a: ldloc.0
IL_004b: ldc.i4 2
IL_0050: ceq
IL_0052: brfalse.s IL_0056
IL_0054: br.s IL_0058
IL_0056: leave.s IL_0073
IL_0058: leave.s IL_0075
IL_005a: leave IL_0071
IL_005f: ldsfld System.Int32 $this::counter
IL_0064: ldc.i4 1
IL_0069: add
IL_006a: stsfld System.Int32 $this::counter
IL_006f: endfinally
IL_0070: endfinally
IL_0071: br.s IL_0071
IL_0073: br.s IL_008c
IL_0075: br.s IL_0077
IL_0077: ldsfld System.Int32 $this::counter
IL_007c: ldc.i4 1
IL_0081: add
IL_0082: stsfld System.Int32 $this::counter
IL_0087: br IL_0006
IL_008c: call System.Void $this::f()
IL_0091: br.s IL_0093
IL_0093: leave.s IL_00ca
IL_0095: leave IL_00af
IL_009a: ldc.i4 2
IL_009f: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_00a4: brtrue.s IL_00a8
IL_00a6: rethrow
IL_00a8: leave.s IL_00cc
IL_00aa: leave IL_00af
IL_00af: br.s IL_00af
IL_00b1: leave IL_00c8
IL_00b6: ldsfld System.Int32 $this::counter
IL_00bb: ldc.i4 1
IL_00c0: add
IL_00c1: stsfld System.Int32 $this::counter
IL_00c6: endfinally
IL_00c7: endfinally
IL_00c8: br.s IL_00c8
IL_00ca: br.s IL_00cf
IL_00cc: ldnull
IL_00cd: br.s IL_00e1
IL_00cf: ldsfld System.Int32 $this::counter
IL_00d4: ldc.i4 1
IL_00d9: add
IL_00da: stsfld System.Int32 $this::counter
IL_00df: br.s IL_00f7
IL_00e1: pop
IL_00e2: ldsfld System.Int32 $this::counter
IL_00e7: ldc.i4 1
IL_00ec: add
IL_00ed: stsfld System.Int32 $this::counter
IL_00f2: br IL_0006
IL_00f7: br IL_0006
IL_00fc: ldloc.0
IL_00fd: ret
