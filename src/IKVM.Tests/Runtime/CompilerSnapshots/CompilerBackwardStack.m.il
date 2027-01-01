.method System.Int32 $this::m(System.Int32)
.maxstack 3
.initlocals true
.local [0] System.Int32
IL_0000: ldc.i4.0
IL_0001: br.s IL_000b
IL_0003: ldloc.0
IL_0004: ldarg.0
IL_0005: add
IL_0006: ldarg.0
IL_0007: ldc.i4.m1
IL_0008: add
IL_0009: starg.s 0
IL_000b: ldarg.0
IL_000c: brtrue.s IL_0010
IL_000e: ret
IL_000f: ldloc.0
IL_0010: stloc.0
IL_0011: br.s IL_0003
