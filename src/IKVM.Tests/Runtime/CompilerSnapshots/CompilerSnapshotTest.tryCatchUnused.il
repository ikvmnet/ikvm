.method System.Int32 $this::tryCatchUnused(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_0022
// line 41
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: br.s IL_0009
IL_0008: ldloc.0
IL_0009: stloc.0
IL_000a: leave.s IL_0024
IL_000c: leave IL_0022
IL_0011: ldc.i4.2
IL_0012: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0017: brtrue.s IL_001b
IL_0019: rethrow
IL_001b: leave.s IL_0027
IL_001d: leave IL_0022
IL_0022: br.s IL_0022
IL_0024: ldloc.0
IL_0025: br.s IL_002a
IL_0027: ldnull
IL_0028: br.s IL_002b
IL_002a: ret
IL_002b: pop
IL_002c: ldc.i4.m1
IL_002d: ret
