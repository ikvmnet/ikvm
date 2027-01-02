.method System.Int32 $this::tryCatch(System.Int32)
.maxstack 7
.initlocals true
.local [0] System.Int32
.local [1] java.lang.RuntimeException
.local [2] java.lang.RuntimeException
.try IL_0000 to IL_0011 catch System.Exception handler IL_0011 to IL_0028
// line 39
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: br.s IL_0009
IL_0008: ldloc.0
IL_0009: stloc.0
IL_000a: leave.s IL_002a
IL_000c: leave IL_0028
IL_0011: ldc.i4 0
IL_0016: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_001b: dup
IL_001c: brtrue.s IL_0020
IL_001e: rethrow
IL_0020: stloc.1
IL_0021: leave.s IL_002d
IL_0023: leave IL_0028
IL_0028: br.s IL_0028
IL_002a: ldloc.0
IL_002b: br.s IL_0030
IL_002d: ldloc.1
IL_002e: br.s IL_0031
IL_0030: ret
IL_0031: stloc.2
IL_0032: ldloc.2
IL_0033: call System.Void $this::h(System.Exception)
IL_0038: ldc.i4 -1
IL_003d: ret
