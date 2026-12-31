.method System.Int32 $this::m(System.Int32, System.Int32)
.maxstack 8
.initlocals true
.try IL_0003 to IL_0016 catch java.lang.IllegalStateException handler IL_0016 to IL_001d
.try IL_0024 to IL_0033 catch java.lang.IllegalStateException handler IL_0033 to IL_003a
IL_0000: ldarg.0
IL_0001: brfalse.s IL_0024
IL_0003: ldc.i4 0
IL_0008: call System.Void $this::thrower(System.Int32)
IL_000d: br.s IL_000f
IL_000f: leave.s IL_001f
IL_0011: leave IL_001d
IL_0016: leave.s IL_0021
IL_0018: leave IL_001d
IL_001d: br.s IL_001d
IL_001f: br.s IL_0024
IL_0021: ldnull
IL_0022: br.s IL_0047
IL_0024: ldarg.1
IL_0025: call System.Void $this::thrower(System.Int32)
IL_002a: br.s IL_002c
IL_002c: leave.s IL_003c
IL_002e: leave IL_003a
IL_0033: leave.s IL_003e
IL_0035: leave IL_003a
IL_003a: br.s IL_003a
IL_003c: br.s IL_0041
IL_003e: ldnull
IL_003f: br.s IL_0047
IL_0041: ldc.i4 1
IL_0046: ret
IL_0047: pop
IL_0048: ldc.i4 -1
IL_004d: ret
