.method System.Int32 $this::tableSwitch(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldarg.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldc.i4.0
IL_0004: beq IL_001c
IL_0009: ldloc.0
IL_000a: ldc.i4.1
IL_000b: beq IL_001f
IL_0010: ldloc.0
IL_0011: ldc.i4.2
IL_0012: beq IL_0022
IL_0017: br IL_0025
IL_001c: ldc.i4.s 10
IL_001e: ret
IL_001f: ldc.i4.s 11
IL_0021: ret
IL_0022: ldc.i4.s 12
IL_0024: ret
IL_0025: ldc.i4.m1
IL_0026: ret
