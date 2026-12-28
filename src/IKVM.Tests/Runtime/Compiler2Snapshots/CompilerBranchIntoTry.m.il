.method System.Int32 $this::m(System.Int32, System.Int32)
.maxstack 1
.initlocals true
.try IL_0006 to IL_0016 catch java.lang.IllegalStateException handler IL_0016 to IL_0021
.try IL_0021 to IL_0031 catch java.lang.IllegalStateException handler IL_0031 to IL_003c
IL_0000: ldarg.0
IL_0001: brfalse IL_0021
IL_0006: ldc.i4.0
IL_0007: call System.Void $this::thrower(System.Int32)
IL_000c: leave IL_0021
IL_0011: leave IL_0021
IL_0016: pop
IL_0017: leave IL_003e
IL_001c: leave IL_0021
IL_0021: ldarg.1
IL_0022: call System.Void $this::thrower(System.Int32)
IL_0027: leave IL_003c
IL_002c: leave IL_003c
IL_0031: pop
IL_0032: leave IL_003e
IL_0037: leave IL_003c
IL_003c: ldc.i4.1
IL_003d: ret
IL_003e: ldc.i4.m1
IL_003f: ret
