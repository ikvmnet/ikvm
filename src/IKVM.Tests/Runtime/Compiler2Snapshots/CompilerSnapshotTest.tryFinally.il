.method System.Int32 $this::tryFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0011 fault handler IL_0011 to IL_001f
// line 45
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: leave IL_001f
IL_000c: leave IL_001f
IL_0011: ldsfld System.Int32 $this::counter
IL_0016: ldc.i4.1
IL_0017: add
IL_0018: stsfld System.Int32 $this::counter
IL_001d: endfinally
IL_001e: endfinally
IL_001f: ldsfld System.Int32 $this::counter
IL_0024: ldc.i4.1
IL_0025: add
IL_0026: stsfld System.Int32 $this::counter
IL_002b: ldloc.0
IL_002c: ret
