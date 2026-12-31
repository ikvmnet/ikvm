.method System.Int32 $this::breakContinueInTry(System.Int32)
.maxstack 26
.initlocals true
.local [0] System.Int32
.try IL_0006 to IL_0029 fault handler IL_0029 to IL_003b
.try IL_005c to IL_007a fault handler IL_007a to IL_008c
.try IL_00ad to IL_00c1 catch System.Exception handler IL_00c1 to IL_00dc
.try IL_00ad to IL_00e3 fault handler IL_00e3 to IL_00f5
// line 51
IL_0000: ldc.i4 0
IL_0005: stloc.0
IL_0006: ldloc.0
IL_0007: ldloc.0
IL_0008: ldc.i4 1
IL_000d: add
IL_000e: stloc.0
IL_000f: ldarg.0
IL_0010: ble IL_001a
IL_0015: br IL_001f
IL_001a: leave IL_003d
IL_001f: leave IL_0042
IL_0024: leave IL_003b
IL_0029: ldsfld System.Int32 $this::counter
IL_002e: ldc.i4 1
IL_0033: add
IL_0034: stsfld System.Int32 $this::counter
IL_0039: endfinally
IL_003a: endfinally
IL_003b: br.s IL_003b
IL_003d: br IL_005c
IL_0042: br IL_0047
IL_0047: ldsfld System.Int32 $this::counter
IL_004c: ldc.i4 1
IL_0051: add
IL_0052: stsfld System.Int32 $this::counter
IL_0057: br IL_0132
IL_005c: ldloc.0
IL_005d: ldc.i4 2
IL_0062: ceq
IL_0064: brfalse.s IL_006b
IL_0066: br IL_0070
IL_006b: leave IL_008e
IL_0070: leave IL_0093
IL_0075: leave IL_008c
IL_007a: ldsfld System.Int32 $this::counter
IL_007f: ldc.i4 1
IL_0084: add
IL_0085: stsfld System.Int32 $this::counter
IL_008a: endfinally
IL_008b: endfinally
IL_008c: br.s IL_008c
IL_008e: br IL_00ad
IL_0093: br IL_0098
IL_0098: ldsfld System.Int32 $this::counter
IL_009d: ldc.i4 1
IL_00a2: add
IL_00a3: stsfld System.Int32 $this::counter
IL_00a8: br IL_0006
IL_00ad: call System.Void $this::f()
IL_00b2: br IL_00b7
IL_00b7: leave IL_00f7
IL_00bc: leave IL_00dc
IL_00c1: ldc.i4 2
IL_00c6: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_00cb: brtrue IL_00d2
IL_00d0: rethrow
IL_00d2: leave IL_00fc
IL_00d7: leave IL_00dc
IL_00dc: br.s IL_00dc
IL_00de: leave IL_00f5
IL_00e3: ldsfld System.Int32 $this::counter
IL_00e8: ldc.i4 1
IL_00ed: add
IL_00ee: stsfld System.Int32 $this::counter
IL_00f3: endfinally
IL_00f4: endfinally
IL_00f5: br.s IL_00f5
IL_00f7: br IL_0102
IL_00fc: ldnull
IL_00fd: br IL_0117
IL_0102: ldsfld System.Int32 $this::counter
IL_0107: ldc.i4 1
IL_010c: add
IL_010d: stsfld System.Int32 $this::counter
IL_0112: br IL_012d
IL_0117: pop
IL_0118: ldsfld System.Int32 $this::counter
IL_011d: ldc.i4 1
IL_0122: add
IL_0123: stsfld System.Int32 $this::counter
IL_0128: br IL_0006
IL_012d: br IL_0006
IL_0132: ldloc.0
IL_0133: ret
