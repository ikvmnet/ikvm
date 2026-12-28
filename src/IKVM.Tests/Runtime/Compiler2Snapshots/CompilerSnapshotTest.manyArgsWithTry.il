.method System.Int32 $this::manyArgsWithTry(System.Int32, System.Int32, System.Int32, System.Int32, System.Int32)
.maxstack 2
.initlocals true
.try IL_0000 to IL_0019 catch System.Exception handler IL_0019 to IL_0032
// line 98
IL_0000: ldarg.s 4
IL_0002: ldc.i4.1
IL_0003: add
IL_0004: starg.s 4
IL_0006: ldarg.s 4
IL_0008: call System.Int32 $this::g(System.Int32)
IL_000d: starg.s 3
IL_000f: leave IL_0032
IL_0014: leave IL_0032
IL_0019: ldc.i4.2
IL_001a: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_001f: dup
IL_0020: brtrue IL_0027
IL_0025: rethrow
IL_0027: pop
IL_0028: leave IL_0037
IL_002d: leave IL_0032
IL_0032: br IL_003a
IL_0037: ldc.i4.m1
IL_0038: starg.s 0
IL_003a: ldarg.0
IL_003b: ldarg.1
IL_003c: add
IL_003d: ldarg.2
IL_003e: add
IL_003f: ldarg.3
IL_0040: add
IL_0041: ldarg.s 4
IL_0043: add
IL_0044: ret
