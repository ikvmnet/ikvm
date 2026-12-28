.method System.Int64 $this::wideLocals(System.Int64, System.Double)
.initlocals true
.local [0] System.Int64
.local [1] System.Double
IL_0000: ldarg.0
IL_0001: stloc.0
IL_0002: ldarg.1
IL_0003: stloc.1
IL_0004: ldloc.0
IL_0005: ldc.i4.1
IL_0006: conv.i8
IL_0007: add
IL_0008: stloc.0
IL_0009: ldloc.1
IL_000a: ldc.r8 2
IL_0013: mul
IL_0014: conv.r8
IL_0015: stloc.1
IL_0016: ldloc.0
IL_0017: ldloc.1
IL_0018: call System.Int64 IKVM.Runtime.ByteCodeHelper::d2l(System.Double)
IL_001d: add
IL_001e: ret
