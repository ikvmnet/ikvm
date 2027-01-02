.method System.Void $this::sync(System.Object)
.maxstack 4
.initlocals true
.local [0] System.Object
.try IL_0008 to IL_0016 finally handler IL_0016 to IL_001e
// line 56
IL_0000: ldarg.0
IL_0001: dup
IL_0002: stloc.0
IL_0003: call System.Void System.Threading.Monitor::Enter(System.Object)
IL_0008: call System.Void $this::f()
IL_000d: br.s IL_000f
IL_000f: leave.s IL_0020
IL_0011: leave IL_001e
IL_0016: ldloc.0
IL_0017: call System.Void System.Threading.Monitor::Exit(System.Object)
IL_001c: endfinally
IL_001d: endfinally
IL_001e: br.s IL_001e
IL_0020: br.s IL_0022
IL_0022: br.s IL_0024
IL_0024: ret
