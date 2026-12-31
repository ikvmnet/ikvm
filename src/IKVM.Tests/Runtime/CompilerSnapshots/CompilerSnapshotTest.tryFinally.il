.method System.Int32 $this::tryFinally(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0010 finally handler IL_0010 to IL_001e
// line 45
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: br.s IL_0009
IL_0009: leave.s IL_0020
IL_000b: leave IL_001e
IL_0010: ldsfld System.Int32 $this::counter
IL_0015: ldc.i4.1
IL_0016: add
IL_0017: stsfld System.Int32 $this::counter
IL_001c: endfinally
IL_001d: endfinally
IL_001e: br.s IL_001e
IL_0020: br.s IL_0022
IL_0022: br.s IL_0024
IL_0024: ldloc.0
IL_0025: ret
