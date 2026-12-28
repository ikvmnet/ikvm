.method System.Int32 $this::nestedTry(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_000f fault handler IL_000f to IL_001d
.try IL_0000 to IL_0033 catch System.Exception handler IL_0033 to IL_004c
.try IL_0000 to IL_0051 fault handler IL_0051 to IL_005f
.try IL_0070 to IL_007c fault handler IL_007c to IL_008a
// line 49
IL_0000: call System.Void $this::f()
IL_0005: leave IL_001d
IL_000a: leave IL_001d
IL_000f: ldsfld System.Int32 $this::counter
IL_0014: ldc.i4.1
IL_0015: add
IL_0016: stsfld System.Int32 $this::counter
IL_001b: endfinally
IL_001c: endfinally
IL_001d: ldsfld System.Int32 $this::counter
IL_0022: ldc.i4.1
IL_0023: add
IL_0024: stsfld System.Int32 $this::counter
IL_0029: leave IL_005f
IL_002e: leave IL_004c
IL_0033: ldc.i4.2
IL_0034: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0039: dup
IL_003a: brtrue IL_0041
IL_003f: rethrow
IL_0041: pop
IL_0042: leave IL_0070
IL_0047: leave IL_004c
IL_004c: leave IL_005f
IL_0051: ldsfld System.Int32 $this::counter
IL_0056: ldc.i4.1
IL_0057: sub
IL_0058: stsfld System.Int32 $this::counter
IL_005d: endfinally
IL_005e: endfinally
IL_005f: ldsfld System.Int32 $this::counter
IL_0064: ldc.i4.1
IL_0065: sub
IL_0066: stsfld System.Int32 $this::counter
IL_006b: br IL_0098
IL_0070: ldc.i4.m1
IL_0071: stloc.0
IL_0072: leave IL_008a
IL_0077: leave IL_008a
IL_007c: ldsfld System.Int32 $this::counter
IL_0081: ldc.i4.1
IL_0082: sub
IL_0083: stsfld System.Int32 $this::counter
IL_0088: endfinally
IL_0089: endfinally
IL_008a: ldsfld System.Int32 $this::counter
IL_008f: ldc.i4.1
IL_0090: sub
IL_0091: stsfld System.Int32 $this::counter
IL_0096: ldloc.0
IL_0097: ret
IL_0098: ldarg.0
IL_0099: ret
