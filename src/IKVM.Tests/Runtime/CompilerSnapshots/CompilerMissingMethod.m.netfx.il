.method System.Int32 $this::m(System.Int32)
.maxstack 3
.initlocals true
IL_0000: ldarg.0
IL_0001: brtrue.s IL_0009
IL_0003: ldc.i4 1
IL_0008: ret
IL_0009: ldstr "CompilerMissingMethod.missing()V"
IL_000e: newobj instance void java.lang.NoSuchMethodError::.ctor(System.String)
IL_0013: throw
