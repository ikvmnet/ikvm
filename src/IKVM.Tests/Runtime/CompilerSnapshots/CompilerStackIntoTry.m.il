.method System.Int32 $this::m(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0002 to IL_0015 catch System.Exception handler IL_0015 to IL_0026
IL_0000: ldc.i4.5
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: call System.Void $this::f()
IL_0008: ldarg.0
IL_0009: add
IL_000a: br.s IL_000d
IL_000c: ldloc.0
IL_000d: stloc.0
IL_000e: leave.s IL_0028
IL_0010: leave IL_0026
IL_0015: ldc.i4.2
IL_0016: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_001b: brtrue.s IL_001f
IL_001d: rethrow
IL_001f: leave.s IL_002b
IL_0021: leave IL_0026
IL_0026: br.s IL_0026
IL_0028: ldloc.0
IL_0029: br.s IL_002e
IL_002b: ldnull
IL_002c: br.s IL_002f
IL_002e: ret
IL_002f: pop
IL_0030: ldc.i4.m1
IL_0031: ret
