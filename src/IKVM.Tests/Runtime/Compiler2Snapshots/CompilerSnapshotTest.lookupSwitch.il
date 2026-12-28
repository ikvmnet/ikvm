.method System.Int32 $this::lookupSwitch(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldarg.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldc.i4.s -5
IL_0005: beq IL_0025
IL_000a: ldloc.0
IL_000b: ldc.i4.1
IL_000c: beq IL_0021
IL_0011: ldloc.0
IL_0012: ldc.i4 1000
IL_0017: beq IL_0023
IL_001c: br IL_0027
IL_0021: ldc.i4.1
IL_0022: ret
IL_0023: ldc.i4.2
IL_0024: ret
IL_0025: ldc.i4.3
IL_0026: ret
IL_0027: ldc.i4.0
IL_0028: ret
