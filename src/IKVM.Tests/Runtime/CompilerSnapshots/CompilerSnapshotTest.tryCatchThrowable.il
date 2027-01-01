.method System.Int32 $this::tryCatchThrowable(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_001e
// line 43
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: br.s IL_0009
IL_0008: ldloc.0
IL_0009: stloc.0
IL_000a: leave.s IL_0020
IL_000c: leave IL_001e
IL_0011: ldc.i4.2
IL_0012: call System.Exception IKVM.Runtime.ByteCodeHelper::MapException<System.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0017: leave.s IL_0023
IL_0019: leave IL_001e
IL_001e: br.s IL_001e
IL_0020: ldloc.0
IL_0021: br.s IL_0026
IL_0023: ldnull
IL_0024: br.s IL_0027
IL_0026: ret
IL_0027: pop
IL_0028: ldc.i4.m1
IL_0029: ret
