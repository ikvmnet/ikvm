.method System.Int32 $this::tryCatch(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.local [1] java.lang.RuntimeException
.local [2] java.lang.RuntimeException
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_0024
// line 39
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: br.s IL_0009
IL_0008: ldloc.0
IL_0009: stloc.0
IL_000a: leave.s IL_0026
IL_000c: leave IL_0024
IL_0011: ldc.i4.0
IL_0012: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0017: dup
IL_0018: brtrue.s IL_001c
IL_001a: rethrow
IL_001c: stloc.1
IL_001d: leave.s IL_0029
IL_001f: leave IL_0024
IL_0024: br.s IL_0024
IL_0026: ldloc.0
IL_0027: br.s IL_002c
IL_0029: ldloc.1
IL_002a: br.s IL_002d
IL_002c: ret
IL_002d: stloc.2
IL_002e: ldloc.2
IL_002f: call System.Void $this::h(System.Exception)
IL_0034: ldc.i4.m1
IL_0035: ret
