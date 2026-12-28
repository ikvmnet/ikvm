.method System.Int32 $this::ternaryInCall(System.Boolean, System.Int32)
.maxstack 2
.initlocals true
// line 82
IL_0000: ldarg.0
IL_0001: brfalse IL_000c
IL_0006: ldarg.1
IL_0007: br IL_000e
IL_000c: ldarg.1
IL_000d: neg
IL_000e: call System.Int32 $this::g(System.Int32)
IL_0013: ldarg.1
IL_0014: call System.Int32 $this::g(System.Int32)
IL_0019: add
IL_001a: ret
