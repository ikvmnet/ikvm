.method System.Void $this::sync(System.Object)
.maxstack 2
.initlocals true
.local [0] System.Object
.try IL_0008 to IL_0017 finally handler IL_0017 to IL_001f
// line 56
IL_0000: ldarg.0
IL_0001: dup
IL_0002: stloc.0
IL_0003: call System.Void System.Threading.Monitor::Enter(System.Object)
IL_0008: call System.Void $this::f()
IL_000d: leave IL_001f
IL_0012: leave IL_001f
IL_0017: ldloc.0
IL_0018: call System.Void System.Threading.Monitor::Exit(System.Object)
IL_001d: endfinally
IL_001e: endfinally
IL_001f: ret
