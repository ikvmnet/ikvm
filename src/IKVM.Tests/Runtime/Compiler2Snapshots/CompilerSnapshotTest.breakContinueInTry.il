.method System.Int32 $this::breakContinueInTry(System.Int32)
.maxstack 3
.initlocals true
.local [0] System.Int32
.try IL_0002 to IL_001c catch System.Exception handler IL_001c to IL_0035
.try IL_0002 to IL_003a fault handler IL_003a to IL_0048
.try IL_0059 to IL_006f catch System.Exception handler IL_006f to IL_0088
.try IL_0059 to IL_008d fault handler IL_008d to IL_009b
.try IL_00ac to IL_00bb catch System.Exception handler IL_00bb to IL_00d4
.try IL_00ac to IL_00d9 fault handler IL_00d9 to IL_00e7
// line 51
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldloc.0
IL_0004: ldc.i4.1
IL_0005: add
IL_0006: stloc.0
IL_0007: ldarg.0
IL_0008: bgt IL_0012
IL_000d: leave IL_0059
IL_0012: leave IL_0048
IL_0017: leave IL_0035
IL_001c: ldc.i4.2
IL_001d: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0022: dup
IL_0023: brtrue IL_002a
IL_0028: rethrow
IL_002a: pop
IL_002b: leave IL_00f8
IL_0030: leave IL_0035
IL_0035: leave IL_0048
IL_003a: ldsfld System.Int32 $this::counter
IL_003f: ldc.i4.1
IL_0040: add
IL_0041: stsfld System.Int32 $this::counter
IL_0046: endfinally
IL_0047: endfinally
IL_0048: ldsfld System.Int32 $this::counter
IL_004d: ldc.i4.1
IL_004e: add
IL_004f: stsfld System.Int32 $this::counter
IL_0054: br IL_010e
IL_0059: ldloc.0
IL_005a: ldc.i4.2
IL_005b: beq IL_0065
IL_0060: leave IL_00ac
IL_0065: leave IL_009b
IL_006a: leave IL_0088
IL_006f: ldc.i4.2
IL_0070: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0075: dup
IL_0076: brtrue IL_007d
IL_007b: rethrow
IL_007d: pop
IL_007e: leave IL_00f8
IL_0083: leave IL_0088
IL_0088: leave IL_009b
IL_008d: ldsfld System.Int32 $this::counter
IL_0092: ldc.i4.1
IL_0093: add
IL_0094: stsfld System.Int32 $this::counter
IL_0099: endfinally
IL_009a: endfinally
IL_009b: ldsfld System.Int32 $this::counter
IL_00a0: ldc.i4.1
IL_00a1: add
IL_00a2: stsfld System.Int32 $this::counter
IL_00a7: br IL_0002
IL_00ac: call System.Void $this::f()
IL_00b1: leave IL_00e7
IL_00b6: leave IL_00d4
IL_00bb: ldc.i4.2
IL_00bc: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_00c1: dup
IL_00c2: brtrue IL_00c9
IL_00c7: rethrow
IL_00c9: pop
IL_00ca: leave IL_00f8
IL_00cf: leave IL_00d4
IL_00d4: leave IL_00e7
IL_00d9: ldsfld System.Int32 $this::counter
IL_00de: ldc.i4.1
IL_00df: add
IL_00e0: stsfld System.Int32 $this::counter
IL_00e5: endfinally
IL_00e6: endfinally
IL_00e7: ldsfld System.Int32 $this::counter
IL_00ec: ldc.i4.1
IL_00ed: add
IL_00ee: stsfld System.Int32 $this::counter
IL_00f3: br IL_0109
IL_00f8: ldsfld System.Int32 $this::counter
IL_00fd: ldc.i4.1
IL_00fe: add
IL_00ff: stsfld System.Int32 $this::counter
IL_0104: br IL_0002
IL_0109: br IL_0002
IL_010e: ldloc.0
IL_010f: ret
