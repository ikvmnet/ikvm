.method System.Int32 $this::tryCatchFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_000f catch java.lang.IllegalStateException handler IL_000f to IL_001a
.try IL_0000 to IL_001f catch System.Exception handler IL_001f to IL_0038
.try IL_0000 to IL_003d fault handler IL_003d to IL_004b
.try IL_005c to IL_0068 fault handler IL_0068 to IL_0076
.try IL_0084 to IL_0090 fault handler IL_0090 to IL_009e
// line 47
IL_0000: call System.Void $this::f()
IL_0005: leave IL_004b
IL_000a: leave IL_001a
IL_000f: pop
IL_0010: leave IL_005c
IL_0015: leave IL_001a
IL_001a: leave IL_0038
IL_001f: ldc.i4.2
IL_0020: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0025: dup
IL_0026: brtrue IL_002d
IL_002b: rethrow
IL_002d: pop
IL_002e: leave IL_0084
IL_0033: leave IL_0038
IL_0038: leave IL_004b
IL_003d: ldsfld System.Int32 $this::counter
IL_0042: ldc.i4.1
IL_0043: add
IL_0044: stsfld System.Int32 $this::counter
IL_0049: endfinally
IL_004a: endfinally
IL_004b: ldsfld System.Int32 $this::counter
IL_0050: ldc.i4.1
IL_0051: add
IL_0052: stsfld System.Int32 $this::counter
IL_0057: br IL_00ac
IL_005c: ldc.i4.1
IL_005d: stloc.0
IL_005e: leave IL_0076
IL_0063: leave IL_0076
IL_0068: ldsfld System.Int32 $this::counter
IL_006d: ldc.i4.1
IL_006e: add
IL_006f: stsfld System.Int32 $this::counter
IL_0074: endfinally
IL_0075: endfinally
IL_0076: ldsfld System.Int32 $this::counter
IL_007b: ldc.i4.1
IL_007c: add
IL_007d: stsfld System.Int32 $this::counter
IL_0082: ldloc.0
IL_0083: ret
IL_0084: ldc.i4.2
IL_0085: stloc.0
IL_0086: leave IL_009e
IL_008b: leave IL_009e
IL_0090: ldsfld System.Int32 $this::counter
IL_0095: ldc.i4.1
IL_0096: add
IL_0097: stsfld System.Int32 $this::counter
IL_009c: endfinally
IL_009d: endfinally
IL_009e: ldsfld System.Int32 $this::counter
IL_00a3: ldc.i4.1
IL_00a4: add
IL_00a5: stsfld System.Int32 $this::counter
IL_00aa: ldloc.0
IL_00ab: ret
IL_00ac: ldarg.0
IL_00ad: ret
