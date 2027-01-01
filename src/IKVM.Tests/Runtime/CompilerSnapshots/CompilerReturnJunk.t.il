.method System.Int32 $this::t()
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_000f catch System.Exception handler IL_000f to IL_0020
IL_0000: ldc.i4.5
IL_0001: call System.Void $this::f()
IL_0006: ldc.i4.1
IL_0007: stloc.0
IL_0008: leave.s IL_0022
IL_000a: leave IL_0020
IL_000f: ldc.i4.2
IL_0010: call java.lang.Exception IKVM.Runtime.ByteCodeHelper::MapException<java.lang.Exception>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0015: brtrue.s IL_0019
IL_0017: rethrow
IL_0019: leave.s IL_0024
IL_001b: leave IL_0020
IL_0020: br.s IL_0020
IL_0022: ldloc.0
IL_0023: ret
IL_0024: ldnull
IL_0025: br.s IL_0027
IL_0027: pop
IL_0028: ldc.i4.m1
IL_0029: ret
