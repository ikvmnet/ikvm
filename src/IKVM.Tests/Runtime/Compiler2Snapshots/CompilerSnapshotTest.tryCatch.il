.method System.Int32 $this::tryCatch(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] java.lang.RuntimeException
.local [2] java.lang.RuntimeException
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_002a
// line 39
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: leave IL_002a
IL_000c: leave IL_002a
IL_0011: ldc.i4.0
IL_0012: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0017: dup
IL_0018: brtrue IL_001f
IL_001d: rethrow
IL_001f: stloc.1
IL_0020: leave IL_002c
IL_0025: leave IL_002a
IL_002a: ldloc.0
IL_002b: ret
IL_002c: ldloc.1
IL_002d: stloc.2
IL_002e: ldloc.2
IL_002f: call System.Void $this::h(System.Exception)
IL_0034: ldc.i4.m1
IL_0035: ret
