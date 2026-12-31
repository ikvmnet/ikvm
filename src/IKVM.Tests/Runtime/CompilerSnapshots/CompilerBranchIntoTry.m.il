.method System.Int32 $this::m(System.Int32, System.Int32)
.maxstack 2
.initlocals true
.try IL_0003 to IL_0012 catch java.lang.IllegalStateException handler IL_0012 to IL_0019
.try IL_0020 to IL_002f catch java.lang.IllegalStateException handler IL_002f to IL_0036
IL_0000: ldarg.0
IL_0001: brfalse.s IL_0020
IL_0003: ldc.i4.0
IL_0004: call System.Void $this::thrower(System.Int32)
IL_0009: br.s IL_000b
IL_000b: leave.s IL_001b
IL_000d: leave IL_0019
IL_0012: leave.s IL_001d
IL_0014: leave IL_0019
IL_0019: br.s IL_0019
IL_001b: br.s IL_0020
IL_001d: ldnull
IL_001e: br.s IL_003f
IL_0020: ldarg.1
IL_0021: call System.Void $this::thrower(System.Int32)
IL_0026: br.s IL_0028
IL_0028: leave.s IL_0038
IL_002a: leave IL_0036
IL_002f: leave.s IL_003a
IL_0031: leave IL_0036
IL_0036: br.s IL_0036
IL_0038: br.s IL_003d
IL_003a: ldnull
IL_003b: br.s IL_003f
IL_003d: ldc.i4.1
IL_003e: ret
IL_003f: pop
IL_0040: ldc.i4.m1
IL_0041: ret
