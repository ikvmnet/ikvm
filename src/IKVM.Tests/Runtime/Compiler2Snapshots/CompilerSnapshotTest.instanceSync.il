.method instance System.Int32 $this::instanceSync()
.maxstack 4
.initlocals true
.local [0] System.Int32
IL_0000: ldarg.0
IL_0001: dup
IL_0002: ldfld System.Int32 $this::field
IL_0007: stloc.0
IL_0008: pop
IL_0009: ldloc.0
IL_000a: ldarg.0
IL_000b: ldloc.0
IL_000c: ldc.i4.1
IL_000d: add
IL_000e: stfld System.Int32 $this::field
IL_0013: ret
