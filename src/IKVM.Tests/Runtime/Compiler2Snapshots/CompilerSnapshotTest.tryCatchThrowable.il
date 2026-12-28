.method System.Int32 $this::tryCatchThrowable(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_0022
// line 43
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: leave IL_0022
IL_000c: leave IL_0022
IL_0011: ldc.i4.2
IL_0012: call System.Exception IKVM.Runtime.ByteCodeHelper::MapException<System.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0017: pop
IL_0018: leave IL_0024
IL_001d: leave IL_0022
IL_0022: ldloc.0
IL_0023: ret
IL_0024: ldc.i4.m1
IL_0025: ret
