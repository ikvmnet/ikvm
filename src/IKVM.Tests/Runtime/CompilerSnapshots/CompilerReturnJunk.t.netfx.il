.method System.Int32 $this::t()
.maxstack 7
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0017 catch System.Exception handler IL_0017 to IL_002c
IL_0000: ldc.i4 5
IL_0005: call System.Void $this::f()
IL_000a: ldc.i4 1
IL_000f: stloc.0
IL_0010: leave.s IL_002e
IL_0012: leave IL_002c
IL_0017: ldc.i4 2
IL_001c: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0021: brtrue.s IL_0025
IL_0023: rethrow
IL_0025: leave.s IL_0030
IL_0027: leave IL_002c
IL_002c: br.s IL_002c
IL_002e: ldloc.0
IL_002f: ret
IL_0030: ldnull
IL_0031: br.s IL_0033
IL_0033: pop
IL_0034: ldc.i4 -1
IL_0039: ret
