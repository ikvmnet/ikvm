.method System.Int32 $this::compares(System.Int64, System.Int64, System.Double, System.Double, System.Single, System.Single)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldarg.0
IL_0003: ldarg.1
IL_0004: bge IL_000d
IL_0009: ldloc.0
IL_000a: ldc.i4.1
IL_000b: add
IL_000c: stloc.0
IL_000d: ldarg.2
IL_000e: ldarg.3
IL_000f: ble.un IL_0018
IL_0014: ldloc.0
IL_0015: ldc.i4.2
IL_0016: add
IL_0017: stloc.0
IL_0018: ldarg.2
IL_0019: ldarg.3
IL_001a: bgt.un IL_0023
IL_001f: ldloc.0
IL_0020: ldc.i4.4
IL_0021: add
IL_0022: stloc.0
IL_0023: ldarg.s 4
IL_0025: ldarg.s 5
IL_0027: bge.un IL_0030
IL_002c: ldloc.0
IL_002d: ldc.i4.8
IL_002e: add
IL_002f: stloc.0
IL_0030: ldarg.s 4
IL_0032: ldarg.s 5
IL_0034: blt.un IL_003e
IL_0039: ldloc.0
IL_003a: ldc.i4.s 16
IL_003c: add
IL_003d: stloc.0
IL_003e: ldloc.0
IL_003f: ret
