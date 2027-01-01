.method instance void $this::.ctor(System.Int32)
.maxstack 4
.initlocals true
// line 106
IL_0000: ldarg.0
IL_0001: call instance void java.lang.Object::.ctor()
IL_0006: ldarg.1
IL_0007: ldc.i4.0
IL_0008: ble.s IL_001b
IL_000a: call System.Void java.lang.Throwable::__<suppressFillInStackTrace>()
IL_000f: newobj instance void java.lang.IllegalArgumentException::.ctor()
IL_0014: ldarg.0
IL_0015: call System.Void System.GC::KeepAlive(System.Object)
IL_001a: throw
IL_001b: ldarg.0
IL_001c: call System.Void System.GC::KeepAlive(System.Object)
IL_0021: ret
