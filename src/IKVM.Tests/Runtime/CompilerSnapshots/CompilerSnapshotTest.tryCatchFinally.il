.method System.Int32 $this::tryCatchFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] java.lang.IllegalStateException
.local [1] System.Int32
.local [2] java.lang.RuntimeException
.try IL_0000 to IL_000e catch java.lang.IllegalStateException handler IL_000e to IL_0015
.try IL_0000 to IL_001c catch System.Exception handler IL_001c to IL_002d
.try IL_0000 to IL_0034 fault handler IL_0034 to IL_0042
.try IL_005b to IL_0068 fault handler IL_0068 to IL_0076
.try IL_0089 to IL_0096 finally handler IL_0096 to IL_00a4
// line 47
IL_0000: call System.Void $this::f()
IL_0005: br.s IL_0007
IL_0007: leave.s IL_0044
IL_0009: leave IL_0015
IL_000e: leave.s IL_0046
IL_0010: leave IL_0015
IL_0015: br.s IL_0015
IL_0017: leave IL_002d
IL_001c: ldc.i4.2
IL_001d: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0022: brtrue.s IL_0026
IL_0024: rethrow
IL_0026: leave.s IL_0049
IL_0028: leave IL_002d
IL_002d: br.s IL_002d
IL_002f: leave IL_0042
IL_0034: ldsfld System.Int32 $this::counter
IL_0039: ldc.i4.1
IL_003a: add
IL_003b: stsfld System.Int32 $this::counter
IL_0040: endfinally
IL_0041: endfinally
IL_0042: br.s IL_0042
IL_0044: br.s IL_004c
IL_0046: ldnull
IL_0047: br.s IL_005a
IL_0049: ldnull
IL_004a: br.s IL_0088
IL_004c: ldsfld System.Int32 $this::counter
IL_0051: ldc.i4.1
IL_0052: add
IL_0053: stsfld System.Int32 $this::counter
IL_0058: br.s IL_00ac
IL_005a: stloc.0
IL_005b: ldloc.0
IL_005c: pop
IL_005d: ldc.i4.1
IL_005e: stloc.1
IL_005f: br.s IL_0061
IL_0061: leave.s IL_0078
IL_0063: leave IL_0076
IL_0068: ldsfld System.Int32 $this::counter
IL_006d: ldc.i4.1
IL_006e: add
IL_006f: stsfld System.Int32 $this::counter
IL_0074: endfinally
IL_0075: endfinally
IL_0076: br.s IL_0076
IL_0078: br.s IL_007a
IL_007a: ldsfld System.Int32 $this::counter
IL_007f: ldc.i4.1
IL_0080: add
IL_0081: stsfld System.Int32 $this::counter
IL_0086: ldloc.1
IL_0087: ret
IL_0088: stloc.2
IL_0089: ldloc.2
IL_008a: pop
IL_008b: ldc.i4.2
IL_008c: stloc.1
IL_008d: br.s IL_008f
IL_008f: leave.s IL_00a6
IL_0091: leave IL_00a4
IL_0096: ldsfld System.Int32 $this::counter
IL_009b: ldc.i4.1
IL_009c: add
IL_009d: stsfld System.Int32 $this::counter
IL_00a2: endfinally
IL_00a3: endfinally
IL_00a4: br.s IL_00a4
IL_00a6: br.s IL_00a8
IL_00a8: br.s IL_00aa
IL_00aa: ldloc.1
IL_00ab: ret
IL_00ac: ldarg.0
IL_00ad: ret
