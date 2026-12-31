.method System.Int32 $this::m(System.Int32)
.maxstack 8
.initlocals true
.local [0] System.Int32
.try IL_0006 to IL_0019 catch System.Exception handler IL_0019 to IL_002e
IL_0000: ldc.i4 5
IL_0005: stloc.0
IL_0006: ldloc.0
IL_0007: call System.Void $this::f()
IL_000c: ldarg.0
IL_000d: add
IL_000e: br.s IL_0011
IL_0010: ldloc.0
IL_0011: stloc.0
IL_0012: leave.s IL_0030
IL_0014: leave IL_002e
IL_0019: ldc.i4 2
IL_001e: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0023: brtrue.s IL_0027
IL_0025: rethrow
IL_0027: leave.s IL_0033
IL_0029: leave IL_002e
IL_002e: br.s IL_002e
IL_0030: ldloc.0
IL_0031: br.s IL_0036
IL_0033: ldnull
IL_0034: br.s IL_0037
IL_0036: ret
IL_0037: pop
IL_0038: ldc.i4 -1
IL_003d: ret
