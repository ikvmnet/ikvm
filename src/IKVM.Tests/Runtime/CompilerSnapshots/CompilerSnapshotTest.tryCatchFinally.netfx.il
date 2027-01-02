.method System.Int32 $this::tryCatchFinally(System.Int32)
.maxstack 22
.initlocals true
.local [0] java.lang.IllegalStateException
.local [1] System.Int32
.local [2] java.lang.RuntimeException
.try IL_0000 to IL_000e catch java.lang.IllegalStateException handler IL_000e to IL_0015
.try IL_0000 to IL_001c catch System.Exception handler IL_001c to IL_0031
.try IL_0000 to IL_0038 fault handler IL_0038 to IL_004a
.try IL_0067 to IL_0078 fault handler IL_0078 to IL_008a
.try IL_00a1 to IL_00b2 finally handler IL_00b2 to IL_00c4
// line 47
IL_0000: call System.Void $this::f()
IL_0005: br.s IL_0007
IL_0007: leave.s IL_004c
IL_0009: leave IL_0015
IL_000e: leave.s IL_004e
IL_0010: leave IL_0015
IL_0015: br.s IL_0015
IL_0017: leave IL_0031
IL_001c: ldc.i4 2
IL_0021: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0026: brtrue.s IL_002a
IL_0028: rethrow
IL_002a: leave.s IL_0051
IL_002c: leave IL_0031
IL_0031: br.s IL_0031
IL_0033: leave IL_004a
IL_0038: ldsfld System.Int32 $this::counter
IL_003d: ldc.i4 1
IL_0042: add
IL_0043: stsfld System.Int32 $this::counter
IL_0048: endfinally
IL_0049: endfinally
IL_004a: br.s IL_004a
IL_004c: br.s IL_0054
IL_004e: ldnull
IL_004f: br.s IL_0066
IL_0051: ldnull
IL_0052: br.s IL_00a0
IL_0054: ldsfld System.Int32 $this::counter
IL_0059: ldc.i4 1
IL_005e: add
IL_005f: stsfld System.Int32 $this::counter
IL_0064: br.s IL_00cc
IL_0066: stloc.0
IL_0067: ldloc.0
IL_0068: pop
IL_0069: ldc.i4 1
IL_006e: stloc.1
IL_006f: br.s IL_0071
IL_0071: leave.s IL_008c
IL_0073: leave IL_008a
IL_0078: ldsfld System.Int32 $this::counter
IL_007d: ldc.i4 1
IL_0082: add
IL_0083: stsfld System.Int32 $this::counter
IL_0088: endfinally
IL_0089: endfinally
IL_008a: br.s IL_008a
IL_008c: br.s IL_008e
IL_008e: ldsfld System.Int32 $this::counter
IL_0093: ldc.i4 1
IL_0098: add
IL_0099: stsfld System.Int32 $this::counter
IL_009e: ldloc.1
IL_009f: ret
IL_00a0: stloc.2
IL_00a1: ldloc.2
IL_00a2: pop
IL_00a3: ldc.i4 2
IL_00a8: stloc.1
IL_00a9: br.s IL_00ab
IL_00ab: leave.s IL_00c6
IL_00ad: leave IL_00c4
IL_00b2: ldsfld System.Int32 $this::counter
IL_00b7: ldc.i4 1
IL_00bc: add
IL_00bd: stsfld System.Int32 $this::counter
IL_00c2: endfinally
IL_00c3: endfinally
IL_00c4: br.s IL_00c4
IL_00c6: br.s IL_00c8
IL_00c8: br.s IL_00ca
IL_00ca: ldloc.1
IL_00cb: ret
IL_00cc: ldarg.0
IL_00cd: ret
