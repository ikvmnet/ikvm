.method System.Int32 $this::manyArgsWithTry(System.Int32, System.Int32, System.Int32, System.Int32, System.Int32)
.maxstack 7
.initlocals true
.try IL_0006 to IL_0022 catch System.Exception handler IL_0022 to IL_0037
IL_0000: ldarga.s 3
IL_0002: pop
IL_0003: ldarga.s 4
IL_0005: pop
// line 98
IL_0006: ldarg.s 4
IL_0008: ldc.i4 1
IL_000d: add
IL_000e: starg.s 4
IL_0010: ldarg.s 4
IL_0012: call System.Int32 $this::g(System.Int32)
IL_0017: starg.s 3
IL_0019: br.s IL_001b
IL_001b: leave.s IL_0039
IL_001d: leave IL_0037
IL_0022: ldc.i4 2
IL_0027: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_002c: brtrue.s IL_0030
IL_002e: rethrow
IL_0030: leave.s IL_003b
IL_0032: leave IL_0037
IL_0037: br.s IL_0037
IL_0039: br.s IL_003e
IL_003b: ldnull
IL_003c: br.s IL_0040
IL_003e: br.s IL_0048
IL_0040: pop
IL_0041: ldc.i4 -1
IL_0046: starg.s 0
IL_0048: ldarg.0
IL_0049: ldarg.1
IL_004a: add
IL_004b: ldarg.2
IL_004c: add
IL_004d: ldarg.3
IL_004e: add
IL_004f: ldarg.s 4
IL_0051: add
IL_0052: ret
