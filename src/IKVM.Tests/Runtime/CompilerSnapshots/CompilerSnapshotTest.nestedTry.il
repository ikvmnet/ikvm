.method System.Int32 $this::nestedTry(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Exception
.local [1] System.Exception
.local [2] System.Exception
.local [3] java.lang.Exception
.local [4] System.Int32
.try IL_0000 to IL_000e catch System.Exception handler IL_000e to IL_001c
.try IL_0000 to IL_0023 catch System.Exception handler IL_0023 to IL_0034
.try IL_0000 to IL_003b fault handler IL_003b to IL_0049
.try IL_0056 to IL_006b catch System.Exception handler IL_006b to IL_007c
.try IL_0056 to IL_0083 fault handler IL_0083 to IL_0091
.try IL_009b to IL_00b5 catch System.Exception handler IL_00b5 to IL_00c6
.try IL_0099 to IL_00cd fault handler IL_00cd to IL_00db
.try IL_00ef to IL_00fd finally handler IL_00fd to IL_010b
// line 49
IL_0000: call System.Void $this::f()
IL_0005: br.s IL_0007
IL_0007: leave.s IL_004b
IL_0009: leave IL_001c
IL_000e: ldc.i4.0
IL_000f: call System.Exception IKVM.Runtime.ByteCodeHelper::MapException<System.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0014: stloc.0
IL_0015: leave.s IL_004d
IL_0017: leave IL_001c
IL_001c: br.s IL_001c
IL_001e: leave IL_0034
IL_0023: ldc.i4.2
IL_0024: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0029: brtrue.s IL_002d
IL_002b: rethrow
IL_002d: leave.s IL_0050
IL_002f: leave IL_0034
IL_0034: br.s IL_0034
IL_0036: leave IL_0049
IL_003b: ldsfld System.Int32 $this::counter
IL_0040: ldc.i4.1
IL_0041: sub
IL_0042: stsfld System.Int32 $this::counter
IL_0047: endfinally
IL_0048: endfinally
IL_0049: br.s IL_0049
IL_004b: br.s IL_0056
IL_004d: ldloc.0
IL_004e: br.s IL_0098
IL_0050: ldnull
IL_0051: br IL_00ee
IL_0056: ldsfld System.Int32 $this::counter
IL_005b: ldc.i4.1
IL_005c: add
IL_005d: stsfld System.Int32 $this::counter
IL_0062: br.s IL_0064
IL_0064: leave.s IL_0093
IL_0066: leave IL_007c
IL_006b: ldc.i4.2
IL_006c: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0071: brtrue.s IL_0075
IL_0073: rethrow
IL_0075: leave.s IL_0095
IL_0077: leave IL_007c
IL_007c: br.s IL_007c
IL_007e: leave IL_0091
IL_0083: ldsfld System.Int32 $this::counter
IL_0088: ldc.i4.1
IL_0089: sub
IL_008a: stsfld System.Int32 $this::counter
IL_008f: endfinally
IL_0090: endfinally
IL_0091: br.s IL_0091
IL_0093: br.s IL_00e0
IL_0095: ldnull
IL_0096: br.s IL_00ee
IL_0098: stloc.1
IL_0099: ldloc.1
IL_009a: stloc.1
IL_009b: ldloc.1
IL_009c: stloc.2
IL_009d: ldsfld System.Int32 $this::counter
IL_00a2: ldc.i4.1
IL_00a3: add
IL_00a4: stsfld System.Int32 $this::counter
IL_00a9: ldloc.2
IL_00aa: call System.Exception java.lang.Throwable::__<unmap>(System.Exception)
IL_00af: throw
IL_00b0: leave IL_00c6
IL_00b5: ldc.i4.2
IL_00b6: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_00bb: brtrue.s IL_00bf
IL_00bd: rethrow
IL_00bf: leave.s IL_00dd
IL_00c1: leave IL_00c6
IL_00c6: br.s IL_00c6
IL_00c8: leave IL_00db
IL_00cd: ldsfld System.Int32 $this::counter
IL_00d2: ldc.i4.1
IL_00d3: sub
IL_00d4: stsfld System.Int32 $this::counter
IL_00d9: endfinally
IL_00da: endfinally
IL_00db: br.s IL_00db
IL_00dd: ldnull
IL_00de: br.s IL_00ee
IL_00e0: ldsfld System.Int32 $this::counter
IL_00e5: ldc.i4.1
IL_00e6: sub
IL_00e7: stsfld System.Int32 $this::counter
IL_00ec: br.s IL_0114
IL_00ee: stloc.3
IL_00ef: ldloc.3
IL_00f0: pop
IL_00f1: ldc.i4.m1
IL_00f2: stloc.s 4
IL_00f4: br.s IL_00f6
IL_00f6: leave.s IL_010d
IL_00f8: leave IL_010b
IL_00fd: ldsfld System.Int32 $this::counter
IL_0102: ldc.i4.1
IL_0103: sub
IL_0104: stsfld System.Int32 $this::counter
IL_0109: endfinally
IL_010a: endfinally
IL_010b: br.s IL_010b
IL_010d: br.s IL_010f
IL_010f: br.s IL_0111
IL_0111: ldloc.s 4
IL_0113: ret
IL_0114: ldarg.0
IL_0115: ret
