.method System.Int32 $this::m(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0002 to IL_0015 catch System.Exception handler IL_0015 to IL_002e
IL_0000: ldc.i4.5
IL_0001: pop
IL_0002: ldc.i4.5
IL_0003: call System.Void $this::f()
IL_0008: ldarg.0
IL_0009: add
IL_000a: stloc.0
IL_000b: leave IL_002e
IL_0010: leave IL_002e
IL_0015: ldc.i4.2
IL_0016: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_001b: dup
IL_001c: brtrue IL_0023
IL_0021: rethrow
IL_0023: pop
IL_0024: leave IL_0030
IL_0029: leave IL_002e
IL_002e: ldloc.0
IL_002f: ret
IL_0030: ldc.i4.m1
IL_0031: ret
