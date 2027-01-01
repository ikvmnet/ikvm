.method System.Int32 $this::ternaryInCall(System.Boolean, System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
IL_0000: ldarg.0
IL_0001: stloc.0
// line 82
IL_0002: ldloc.0
IL_0003: brfalse.s IL_0008
IL_0005: ldarg.1
IL_0006: br.s IL_000a
IL_0008: ldarg.1
IL_0009: neg
IL_000a: call System.Int32 $this::g(System.Int32)
IL_000f: ldarg.1
IL_0010: call System.Int32 $this::g(System.Int32)
IL_0015: add
IL_0016: ret
