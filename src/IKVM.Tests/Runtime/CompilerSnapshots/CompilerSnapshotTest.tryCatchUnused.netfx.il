.method System.Int32 $this::tryCatchUnused(System.Int32)
.maxstack 7
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_0026
// line 41
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: br.s IL_0009
IL_0008: ldloc.0
IL_0009: stloc.0
IL_000a: leave.s IL_0028
IL_000c: leave IL_0026
IL_0011: ldc.i4 2
IL_0016: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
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
IL_0030: ldc.i4 -1
IL_0035: ret
