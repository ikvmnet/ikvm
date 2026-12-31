.method System.Int32 $this::lookupSwitch(System.Int32)
.maxstack 3
.initlocals true
IL_0000: ldarg.0
IL_0001: dup
IL_0002: ldc.i4.s -5
IL_0004: ceq
IL_0006: brfalse.s IL_000b
IL_0008: pop
IL_0009: br.s IL_0028
IL_000b: dup
IL_000c: ldc.i4.1
IL_000d: ceq
IL_000f: brfalse.s IL_0014
IL_0011: pop
IL_0012: br.s IL_0024
IL_0014: dup
IL_0015: ldc.i4 1000
IL_001a: ceq
IL_001c: brfalse.s IL_0021
IL_001e: pop
IL_001f: br.s IL_0026
IL_0021: pop
IL_0022: br.s IL_002a
IL_0024: ldc.i4.1
IL_0025: ret
IL_0026: ldc.i4.2
IL_0027: ret
IL_0028: ldc.i4.3
IL_0029: ret
IL_002a: ldc.i4.0
IL_002b: ret
