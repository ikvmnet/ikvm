.method System.Int32 $this::m(System.Int32)
.maxstack 2
.initlocals true
IL_0000: ldarg.0
IL_0001: brtrue.s IL_0005
IL_0003: ldc.i4.1
IL_0004: ret
IL_0005: ldstr "CompilerMissingMethod.missing()V"
IL_000a: newobj instance void java.lang.NoSuchMethodError::.ctor(System.String)
IL_000f: throw
