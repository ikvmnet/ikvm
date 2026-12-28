.method instance System.Int64 $this::dupLongField()
.maxstack 4
.initlocals true
.local [0] System.Int64
IL_0000: ldarg.0
IL_0001: dup
IL_0002: ldfld System.Int64 $this::longField
IL_0007: stloc.0
IL_0008: pop
IL_0009: ldloc.0
IL_000a: ldarg.0
IL_000b: ldloc.0
IL_000c: ldc.i4.1
IL_000d: conv.i8
IL_000e: add
IL_000f: stfld System.Int64 $this::longField
IL_0014: ret
