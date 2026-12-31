.method System.Int32 $this::syncReturn(System.Object, System.Int32)
.maxstack 2
.initlocals true
.local [0] System.Object
.local [1] System.Int32
.try IL_0008 to IL_002a fault handler IL_002a to IL_0032
// line 58
IL_0000: ldarg.0
IL_0001: dup
IL_0002: stloc.0
IL_0003: call System.Void System.Threading.Monitor::Enter(System.Object)
IL_0008: ldarg.1
IL_0009: ldc.i4.0
IL_000a: ble.s IL_0016
IL_000c: ldarg.1
IL_000d: ldloc.0
IL_000e: call System.Void System.Threading.Monitor::Exit(System.Object)
IL_0013: stloc.1
IL_0014: leave.s IL_0034
IL_0016: call System.Void $this::f()
IL_001b: ldloc.0
IL_001c: call System.Void System.Threading.Monitor::Exit(System.Object)
IL_0021: br.s IL_0023
IL_0023: leave.s IL_0036
IL_0025: leave IL_0032
IL_002a: ldloc.0
IL_002b: call System.Void System.Threading.Monitor::Exit(System.Object)
IL_0030: endfinally
IL_0031: endfinally
IL_0032: br.s IL_0032
IL_0034: ldloc.1
IL_0035: ret
IL_0036: br.s IL_0038
IL_0038: br.s IL_003a
IL_003a: ldc.i4.0
IL_003b: ret
