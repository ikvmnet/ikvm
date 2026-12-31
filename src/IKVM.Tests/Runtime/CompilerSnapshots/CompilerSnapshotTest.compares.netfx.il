.method System.Int32 $this::compares(System.Int64, System.Int64, System.Double, System.Double, System.Single, System.Single)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldc.i4 0
IL_0005: stloc.0
IL_0006: ldarg.0
IL_0007: ldarg.1
IL_0008: bge.s IL_0012
IL_000a: ldloc.0
IL_000b: ldc.i4 1
IL_0010: add
IL_0011: stloc.0
IL_0012: ldarg.2
IL_0013: conv.r8
IL_0014: ldarg.3
IL_0015: conv.r8
IL_0016: ble.un.s IL_0020
IL_0018: ldloc.0
IL_0019: ldc.i4 2
IL_001e: add
IL_001f: stloc.0
IL_0020: ldarg.2
IL_0021: conv.r8
IL_0022: ldarg.3
IL_0023: conv.r8
IL_0024: bgt.un.s IL_002e
IL_0026: ldloc.0
IL_0027: ldc.i4 4
IL_002c: add
IL_002d: stloc.0
IL_002e: ldarg.s 4
IL_0030: conv.r4
IL_0031: ldarg.s 5
IL_0033: conv.r4
IL_0034: bge.un.s IL_003e
IL_0036: ldloc.0
IL_0037: ldc.i4 8
IL_003c: add
IL_003d: stloc.0
IL_003e: ldarg.s 4
IL_0040: conv.r4
IL_0041: ldarg.s 5
IL_0043: conv.r4
IL_0044: blt.un.s IL_004e
IL_0046: ldloc.0
IL_0047: ldc.i4 16
IL_004c: add
IL_004d: stloc.0
IL_004e: ldloc.0
IL_004f: ret
