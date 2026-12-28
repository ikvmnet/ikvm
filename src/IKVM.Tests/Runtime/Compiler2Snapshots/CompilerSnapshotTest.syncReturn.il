.method System.Int32 $this::syncReturn(System.Object, System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Object
.local [1] System.Int32
.try IL_0008 to IL_0025 finally handler IL_0025 to IL_002d
// line 58
IL_0000: ldarg.0
IL_0001: dup
IL_0002: stloc.0
IL_0003: call System.Void System.Threading.Monitor::Enter(System.Object)
IL_0008: ldarg.1
IL_0009: ldc.i4.0
IL_000a: ble IL_0016
IL_000f: ldarg.1
IL_0010: stloc.1
IL_0011: leave IL_002f
IL_0016: call System.Void $this::f()
IL_001b: leave IL_002d
IL_0020: leave IL_002d
IL_0025: ldloc.0
IL_0026: call System.Void System.Threading.Monitor::Exit(System.Object)
IL_002b: endfinally
IL_002c: endfinally
IL_002d: ldc.i4.0
IL_002e: ret
IL_002f: ldloc.1
IL_0030: ret
