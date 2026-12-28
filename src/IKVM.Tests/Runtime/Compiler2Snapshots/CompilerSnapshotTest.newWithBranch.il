.method System.Object $this::newWithBranch(System.Boolean)
.maxstack 2
.initlocals true
// line 64
IL_0000: ldarg.0
IL_0001: brfalse IL_0010
IL_0006: ldstr "a"
IL_000b: br IL_0015
IL_0010: ldstr "b"
IL_0015: newobj instance void java.lang.StringBuilder::.ctor(System.String)
IL_001a: ret
