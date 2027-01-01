.method System.Int32 $this::staticSync(System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Object
.local [1] System.Int32
.try IL_0011 to IL_001f finally handler IL_001f to IL_0027
IL_0000: ldtoken $this
IL_0005: call java.lang.Class ikvm.runtime.Util::getClassFromTypeHandle(System.RuntimeTypeHandle)
IL_000a: dup
IL_000b: stloc.0
IL_000c: call System.Void System.Threading.Monitor::Enter(System.Object)
// line 60
IL_0011: call System.Void $this::f()
IL_0016: ldarg.0
IL_0017: stloc.1
IL_0018: leave.s IL_0029
IL_001a: leave IL_0027
IL_001f: ldloc.0
IL_0020: call System.Void System.Threading.Monitor::Exit(System.Object)
IL_0025: endfinally
IL_0026: endfinally
IL_0027: br.s IL_0027
IL_0029: ldloc.1
IL_002a: ret
