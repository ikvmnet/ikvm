.method System.Int32 $this::compares(System.Int64, System.Int64, System.Double, System.Double, System.Single, System.Single)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldarg.0
IL_0003: ldarg.1
IL_0004: bge.s IL_000a
IL_0006: ldloc.0
IL_0007: ldc.i4.1
IL_0008: add
IL_0009: stloc.0
IL_000a: ldarg.2
IL_000b: conv.r8
IL_000c: ldarg.3
IL_000d: conv.r8
IL_000e: ble.un.s IL_0014
IL_0010: ldloc.0
IL_0011: ldc.i4.2
IL_0012: add
IL_0013: stloc.0
IL_0014: ldarg.2
IL_0015: conv.r8
IL_0016: ldarg.3
IL_0017: conv.r8
IL_0018: bgt.un.s IL_001e
IL_001a: ldloc.0
IL_001b: ldc.i4.4
IL_001c: add
IL_001d: stloc.0
IL_001e: ldarg.s 4
IL_0020: conv.r4
IL_0021: ldarg.s 5
IL_0023: conv.r4
IL_0024: bge.un.s IL_002a
IL_0026: ldloc.0
IL_0027: ldc.i4.8
IL_0028: add
IL_0029: stloc.0
IL_002a: ldarg.s 4
IL_002c: conv.r4
IL_002d: ldarg.s 5
IL_002f: conv.r4
IL_0030: blt.un.s IL_0037
IL_0032: ldloc.0
IL_0033: ldc.i4.s 16
IL_0035: add
IL_0036: stloc.0
IL_0037: ldloc.0
IL_0038: ret
