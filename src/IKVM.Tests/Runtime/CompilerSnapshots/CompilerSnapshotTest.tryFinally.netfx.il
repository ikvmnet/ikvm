.method System.Int32 $this::tryFinally(System.Int32)
.maxstack 5
.initlocals true
.local [0] System.Int32
.try IL_0000 to IL_0010 finally handler IL_0010 to IL_0022
// line 45
IL_0000: call System.Void $this::f()
IL_0005: ldarg.0
IL_0006: stloc.0
IL_0007: br.s IL_0009
IL_0009: leave.s IL_0024
IL_000b: leave IL_0022
IL_0010: ldsfld System.Int32 $this::counter
IL_0015: ldc.i4 1
IL_001a: add
IL_001b: stsfld System.Int32 $this::counter
IL_0020: endfinally
IL_0021: endfinally
IL_0022: br.s IL_0022
IL_0024: br.s IL_0026
IL_0026: br.s IL_0028
IL_0028: ldloc.0
IL_0029: ret
