.method System.Int32 $this::manyArgsWithTry(System.Int32, System.Int32, System.Int32, System.Int32, System.Int32)
.maxstack 2
.initlocals true
.try IL_0006 to IL_001e catch System.Exception handler IL_001e to IL_002f
IL_0000: ldarga.s 3
IL_0002: pop
IL_0003: ldarga.s 4
IL_0005: pop
// line 98
IL_0006: ldarg.s 4
IL_0008: ldc.i4.1
IL_0009: add
IL_000a: starg.s 4
IL_000c: ldarg.s 4
IL_000e: call System.Int32 $this::g(System.Int32)
IL_0013: starg.s 3
IL_0015: br.s IL_0017
IL_0017: leave.s IL_0031
IL_0019: leave IL_002f
IL_001e: ldc.i4.2
IL_001f: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_0024: brtrue.s IL_0028
IL_0026: rethrow
IL_0028: leave.s IL_0033
IL_002a: leave IL_002f
IL_002f: br.s IL_002f
IL_0031: br.s IL_0036
IL_0033: ldnull
IL_0034: br.s IL_0038
IL_0036: br.s IL_003c
IL_0038: pop
IL_0039: ldc.i4.m1
IL_003a: starg.s 0
IL_003c: ldarg.0
IL_003d: ldarg.1
IL_003e: add
IL_003f: ldarg.2
IL_0040: add
IL_0041: ldarg.3
IL_0042: add
IL_0043: ldarg.s 4
IL_0045: add
IL_0046: ret
