.method System.Int32 $this::conversions(System.Double, System.Int64, System.Single, System.Int32)
.maxstack 2
.initlocals true
IL_0000: ldarg.0
IL_0001: call System.Int32 IKVM.Runtime.ByteCodeHelper::d2i(System.Double)
IL_0006: ldarg.1
IL_0007: conv.i4
IL_0008: add
IL_0009: ldarg.2
IL_000a: call System.Int32 IKVM.Runtime.ByteCodeHelper::f2i(System.Single)
IL_000f: add
IL_0010: ldarg.3
IL_0011: conv.i1
IL_0012: add
IL_0013: ldarg.3
IL_0014: conv.u2
IL_0015: add
IL_0016: ldarg.3
IL_0017: conv.i2
IL_0018: add
IL_0019: ldarg.0
IL_001a: call System.Int64 IKVM.Runtime.ByteCodeHelper::d2l(System.Double)
IL_001f: conv.i4
IL_0020: add
IL_0021: ldarg.1
IL_0022: call System.Single IKVM.Runtime.ByteCodeHelper::l2f(System.Int64)
IL_0027: call System.Int32 IKVM.Runtime.ByteCodeHelper::f2i(System.Single)
IL_002c: add
IL_002d: ldarg.2
IL_002e: conv.r8
IL_002f: call System.Int32 IKVM.Runtime.ByteCodeHelper::d2i(System.Double)
IL_0034: add
IL_0035: ret
