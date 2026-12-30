.method System.Int32 $this::breakContinueInTry(System.Int32)
.maxstack 3
.initlocals true
.local [0] System.Int32
.try IL_0002 to IL_0021 fault handler IL_0021 to IL_002f
.try IL_004c to IL_0069 fault handler IL_0069 to IL_0077
.try IL_0094 to IL_00a8 catch System.Exception handler IL_00a8 to IL_00bf
.try IL_0094 to IL_00c6 fault handler IL_00c6 to IL_00d4
// line 51
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldloc.0
IL_0004: ldc.i4.1
IL_0005: add
IL_0006: stloc.0
IL_0007: ldarg.0
IL_0008: ble IL_0012
IL_000d: br IL_0017
IL_0012: leave IL_0031
IL_0017: leave IL_0036
IL_001c: leave IL_002f
IL_0021: ldsfld System.Int32 $this::counter
IL_0026: ldc.i4.1
IL_0027: add
IL_0028: stsfld System.Int32 $this::counter
IL_002d: endfinally
IL_002e: endfinally
IL_002f: br.s IL_002f
IL_0031: br IL_004c
IL_0036: br IL_003b
IL_003b: ldsfld System.Int32 $this::counter
IL_0040: ldc.i4.1
IL_0041: add
IL_0042: stsfld System.Int32 $this::counter
IL_0047: br IL_0109
IL_004c: ldloc.0
IL_004d: ldc.i4.2
IL_004e: ceq
IL_0050: brfalse IL_005a
IL_0055: br IL_005f
IL_005a: leave IL_0079
IL_005f: leave IL_007e
IL_0064: leave IL_0077
IL_0069: ldsfld System.Int32 $this::counter
IL_006e: ldc.i4.1
IL_006f: add
IL_0070: stsfld System.Int32 $this::counter
IL_0075: endfinally
IL_0076: endfinally
IL_0077: br.s IL_0077
IL_0079: br IL_0094
IL_007e: br IL_0083
IL_0083: ldsfld System.Int32 $this::counter
IL_0088: ldc.i4.1
IL_0089: add
IL_008a: stsfld System.Int32 $this::counter
IL_008f: br IL_0002
IL_0094: call System.Void $this::f()
IL_0099: br IL_009e
IL_009e: leave IL_00d6
IL_00a3: leave IL_00bf
IL_00a8: ldc.i4.2
IL_00a9: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_00ae: brtrue IL_00b5
IL_00b3: rethrow
IL_00b5: leave IL_00db
IL_00ba: leave IL_00bf
IL_00bf: br.s IL_00bf
IL_00c1: leave IL_00d4
IL_00c6: ldsfld System.Int32 $this::counter
IL_00cb: ldc.i4.1
IL_00cc: add
IL_00cd: stsfld System.Int32 $this::counter
IL_00d2: endfinally
IL_00d3: endfinally
IL_00d4: br.s IL_00d4
IL_00d6: br IL_00e1
IL_00db: ldnull
IL_00dc: br IL_00f2
IL_00e1: ldsfld System.Int32 $this::counter
IL_00e6: ldc.i4.1
IL_00e7: add
IL_00e8: stsfld System.Int32 $this::counter
IL_00ed: br IL_0104
IL_00f2: pop
IL_00f3: ldsfld System.Int32 $this::counter
IL_00f8: ldc.i4.1
IL_00f9: add
IL_00fa: stsfld System.Int32 $this::counter
IL_00ff: br IL_0002
IL_0104: br IL_0002
IL_0109: ldloc.0
IL_010a: ret
