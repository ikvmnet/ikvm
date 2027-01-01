.method System.Object $this::newWithBranch(System.Boolean)
.maxstack 3
.initlocals true
.local [0] System.Int32
IL_0000: ldarg.0
IL_0001: stloc.0
// line 64
IL_0002: ldloc.0
IL_0003: brfalse.s IL_000c
IL_0005: ldstr "a"
IL_000a: br.s IL_0011
IL_000c: ldstr "b"
IL_0011: newobj instance void java.lang.StringBuilder::.ctor(System.String)
IL_0016: ldnull
IL_0017: pop
IL_0018: ret
