.method System.Int32 $this::returnInFinally(System.Int32)
.maxstack 10
.initlocals true
.local [0] System.Int32
.local [1] System.Exception
.local [2] System.Exception
.try IL_0000 to IL_0010 catch System.Exception handler IL_0010 to IL_0022
// line 54
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: br.s IL_0009
IL_0009: leave.s IL_0024
IL_000b: leave IL_0022
IL_0010: ldc.i4 0
IL_0015: call System.Exception IKVM.Runtime.ByteCodeHelper::MapException<System.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_001a: stloc.1
IL_001b: leave.s IL_0026
IL_001d: leave IL_0022
IL_0022: br.s IL_0022
IL_0024: br.s IL_0029
IL_0026: ldloc.1
IL_0027: br.s IL_0032
IL_0029: ldarg.0
IL_002a: ldc.i4.0
IL_002b: ble.s IL_0030
IL_002d: ldarg.0
IL_002e: neg
IL_002f: ret
IL_0030: ldloc.0
IL_0031: ret
IL_0032: stloc.2
IL_0033: ldarg.0
IL_0034: ldc.i4.0
IL_0035: ble.s IL_003a
IL_0037: ldarg.0
IL_0038: neg
IL_0039: ret
IL_003a: ldloc.2
IL_003b: call System.Exception java.lang.Throwable::__<unmap>(System.Exception)
IL_0040: throw
