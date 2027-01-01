.method System.Int32 $this::breakContinueInTry(System.Int32)
.maxstack 3
.initlocals true
.local [0] System.Int32
.try IL_0002 to IL_0015 fault handler IL_0015 to IL_0023
.try IL_003a to IL_004b fault handler IL_004b to IL_0059
.try IL_0070 to IL_007e catch System.Exception handler IL_007e to IL_008f
.try IL_0070 to IL_0096 fault handler IL_0096 to IL_00a4
// line 51
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldloc.0
IL_0004: ldc.i4.1
IL_0005: add
IL_0006: stloc.0
IL_0007: ldarg.0
IL_0008: ble.s IL_000c
IL_000a: br.s IL_000e
IL_000c: leave.s IL_0025
IL_000e: leave.s IL_0027
IL_0010: leave IL_0023
IL_0015: ldsfld System.Int32 $this::counter
IL_001a: ldc.i4.1
IL_001b: add
IL_001c: stsfld System.Int32 $this::counter
IL_0021: endfinally
IL_0022: endfinally
IL_0023: br.s IL_0023
IL_0025: br.s IL_003a
IL_0027: br.s IL_0029
IL_0029: ldsfld System.Int32 $this::counter
IL_002e: ldc.i4.1
IL_002f: add
IL_0030: stsfld System.Int32 $this::counter
IL_0035: br IL_00d0
IL_003a: ldloc.0
IL_003b: ldc.i4.2
IL_003c: ceq
IL_003e: brfalse.s IL_0042
IL_0040: br.s IL_0044
IL_0042: leave.s IL_005b
IL_0044: leave.s IL_005d
IL_0046: leave IL_0059
IL_004b: ldsfld System.Int32 $this::counter
IL_0050: ldc.i4.1
IL_0051: add
IL_0052: stsfld System.Int32 $this::counter
IL_0057: endfinally
IL_0058: endfinally
IL_0059: br.s IL_0059
IL_005b: br.s IL_0070
IL_005d: br.s IL_005f
IL_005f: ldsfld System.Int32 $this::counter
IL_0064: ldc.i4.1
IL_0065: add
IL_0066: stsfld System.Int32 $this::counter
IL_006b: br IL_0002
IL_0070: call System.Void $this::f()
IL_0075: br.s IL_0077
IL_0077: leave.s IL_00a6
IL_0079: leave IL_008f
IL_007e: ldc.i4.2
IL_007f: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0084: brtrue.s IL_0088
IL_0086: rethrow
IL_0088: leave.s IL_00a8
IL_008a: leave IL_008f
IL_008f: br.s IL_008f
IL_0091: leave IL_00a4
IL_0096: ldsfld System.Int32 $this::counter
IL_009b: ldc.i4.1
IL_009c: add
IL_009d: stsfld System.Int32 $this::counter
IL_00a2: endfinally
IL_00a3: endfinally
IL_00a4: br.s IL_00a4
IL_00a6: br.s IL_00ab
IL_00a8: ldnull
IL_00a9: br.s IL_00b9
IL_00ab: ldsfld System.Int32 $this::counter
IL_00b0: ldc.i4.1
IL_00b1: add
IL_00b2: stsfld System.Int32 $this::counter
IL_00b7: br.s IL_00cb
IL_00b9: pop
IL_00ba: ldsfld System.Int32 $this::counter
IL_00bf: ldc.i4.1
IL_00c0: add
IL_00c1: stsfld System.Int32 $this::counter
IL_00c6: br IL_0002
IL_00cb: br IL_0002
IL_00d0: ldloc.0
IL_00d1: ret
