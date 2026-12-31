.method System.Int32 $this::returnInFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] System.Exception
.local [2] System.Exception
.try IL_0000 to IL_0010 catch System.Exception handler IL_0010 to IL_001e
// line 54
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: br.s IL_0009
IL_0009: leave.s IL_0020
IL_000b: leave IL_001e
IL_0010: ldc.i4.0
IL_0011: call System.Exception IKVM.Runtime.ByteCodeHelper::MapException<System.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0016: stloc.1
IL_0017: leave.s IL_0022
IL_0019: leave IL_001e
IL_001e: br.s IL_001e
IL_0020: br.s IL_0025
IL_0022: ldloc.1
IL_0023: br.s IL_002e
IL_0025: ldarg.0
IL_0026: ldc.i4.0
IL_0027: ble.s IL_002c
IL_0029: ldarg.0
IL_002a: neg
IL_002b: ret
IL_002c: ldloc.0
IL_002d: ret
IL_002e: stloc.2
IL_002f: ldarg.0
IL_0030: ldc.i4.0
IL_0031: ble.s IL_0036
IL_0033: ldarg.0
IL_0034: neg
IL_0035: ret
IL_0036: ldloc.2
IL_0037: call System.Exception java.lang.Throwable::__<unmap>(System.Exception)
IL_003c: throw
