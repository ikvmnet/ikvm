.method System.Int32 $this::nestedTry(System.Int32)
.maxstack 33
.initlocals true
.local [0] System.Exception
.local [1] System.Exception
.local [2] System.Exception
.local [3] java.lang.Exception
.local [4] System.Int32
.try IL_0000 to IL_000e catch System.Exception handler IL_000e to IL_0020
.try IL_0000 to IL_0027 catch System.Exception handler IL_0027 to IL_003c
.try IL_0000 to IL_0043 fault handler IL_0043 to IL_0055
.try IL_0062 to IL_007b catch System.Exception handler IL_007b to IL_0090
.try IL_0062 to IL_0097 fault handler IL_0097 to IL_00a9
.try IL_00b3 to IL_00d1 catch System.Exception handler IL_00d1 to IL_00e6
.try IL_00b1 to IL_00ed fault handler IL_00ed to IL_00ff
.try IL_0117 to IL_0129 finally handler IL_0129 to IL_013b
// line 49
IL_0000: call System.Void $this::f()
IL_0005: br.s IL_0007
IL_0007: leave.s IL_0057
IL_0009: leave IL_0020
IL_000e: ldc.i4 0
IL_0013: call System.Exception IKVM.Runtime.ByteCodeHelper::MapException<System.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0018: stloc.0
IL_0019: leave.s IL_0059
IL_001b: leave IL_0020
IL_0020: br.s IL_0020
IL_0022: leave IL_003c
IL_0027: ldc.i4 2
IL_002c: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0031: brtrue.s IL_0035
IL_0033: rethrow
IL_0035: leave.s IL_005c
IL_0037: leave IL_003c
IL_003c: br.s IL_003c
IL_003e: leave IL_0055
IL_0043: ldsfld System.Int32 $this::counter
IL_0048: ldc.i4 1
IL_004d: sub
IL_004e: stsfld System.Int32 $this::counter
IL_0053: endfinally
IL_0054: endfinally
IL_0055: br.s IL_0055
IL_0057: br.s IL_0062
IL_0059: ldloc.0
IL_005a: br.s IL_00b0
IL_005c: ldnull
IL_005d: br IL_0116
IL_0062: ldsfld System.Int32 $this::counter
IL_0067: ldc.i4 1
IL_006c: add
IL_006d: stsfld System.Int32 $this::counter
IL_0072: br.s IL_0074
IL_0074: leave.s IL_00ab
IL_0076: leave IL_0090
IL_007b: ldc.i4 2
IL_0080: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0085: brtrue.s IL_0089
IL_0087: rethrow
IL_0089: leave.s IL_00ad
IL_008b: leave IL_0090
IL_0090: br.s IL_0090
IL_0092: leave IL_00a9
IL_0097: ldsfld System.Int32 $this::counter
IL_009c: ldc.i4 1
IL_00a1: sub
IL_00a2: stsfld System.Int32 $this::counter
IL_00a7: endfinally
IL_00a8: endfinally
IL_00a9: br.s IL_00a9
IL_00ab: br.s IL_0104
IL_00ad: ldnull
IL_00ae: br.s IL_0116
IL_00b0: stloc.1
IL_00b1: ldloc.1
IL_00b2: stloc.1
IL_00b3: ldloc.1
IL_00b4: stloc.2
IL_00b5: ldsfld System.Int32 $this::counter
IL_00ba: ldc.i4 1
IL_00bf: add
IL_00c0: stsfld System.Int32 $this::counter
IL_00c5: ldloc.2
IL_00c6: call System.Exception java.lang.Throwable::__<unmap>(System.Exception)
IL_00cb: throw
IL_00cc: leave IL_00e6
IL_00d1: ldc.i4 2
IL_00d6: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_00db: brtrue.s IL_00df
IL_00dd: rethrow
IL_00df: leave.s IL_0101
IL_00e1: leave IL_00e6
IL_00e6: br.s IL_00e6
IL_00e8: leave IL_00ff
IL_00ed: ldsfld System.Int32 $this::counter
IL_00f2: ldc.i4 1
IL_00f7: sub
IL_00f8: stsfld System.Int32 $this::counter
IL_00fd: endfinally
IL_00fe: endfinally
IL_00ff: br.s IL_00ff
IL_0101: ldnull
IL_0102: br.s IL_0116
IL_0104: ldsfld System.Int32 $this::counter
IL_0109: ldc.i4 1
IL_010e: sub
IL_010f: stsfld System.Int32 $this::counter
IL_0114: br.s IL_0144
IL_0116: stloc.3
IL_0117: ldloc.3
IL_0118: pop
IL_0119: ldc.i4 -1
IL_011e: stloc.s 4
IL_0120: br.s IL_0122
IL_0122: leave.s IL_013d
IL_0124: leave IL_013b
IL_0129: ldsfld System.Int32 $this::counter
IL_012e: ldc.i4 1
IL_0133: sub
IL_0134: stsfld System.Int32 $this::counter
IL_0139: endfinally
IL_013a: endfinally
IL_013b: br.s IL_013b
IL_013d: br.s IL_013f
IL_013f: br.s IL_0141
IL_0141: ldloc.s 4
IL_0143: ret
IL_0144: ldarg.0
IL_0145: ret
