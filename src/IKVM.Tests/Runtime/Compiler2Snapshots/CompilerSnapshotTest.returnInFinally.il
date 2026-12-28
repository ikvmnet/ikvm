.method System.Int32 $this::returnInFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] System.Exception
.local [2] System.Exception
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_0022
// line 54
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: leave IL_0022
IL_000c: leave IL_0022
IL_0011: ldc.i4.0
IL_0012: call System.Exception IKVM.Runtime.ByteCodeHelper::MapException<System.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0017: stloc.1
IL_0018: leave IL_002e
IL_001d: leave IL_0022
IL_0022: ldarg.0
IL_0023: ldc.i4.0
IL_0024: ble IL_002c
IL_0029: ldarg.0
IL_002a: neg
IL_002b: ret
IL_002c: ldloc.0
IL_002d: ret
IL_002e: ldloc.1
IL_002f: stloc.2
IL_0030: ldarg.0
IL_0031: ldc.i4.0
IL_0032: ble IL_003a
IL_0037: ldarg.0
IL_0038: neg
IL_0039: ret
IL_003a: ldloc.2
IL_003b: call System.Exception java.lang.Throwable::__<unmap>(System.Exception)
IL_0040: throw
