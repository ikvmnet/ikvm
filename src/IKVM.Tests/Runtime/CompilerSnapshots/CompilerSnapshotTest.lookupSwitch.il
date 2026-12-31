.method System.Int32 $this::lookupSwitch(System.Int32)
.maxstack 3
.initlocals true
IL_0000: ldarg.0
IL_0001: dup
IL_0002: ldc.i4.s -5
IL_0004: ceq
IL_0006: brfalse.s IL_000e
IL_0008: pop
IL_0009: br IL_0034
IL_000e: dup
IL_000f: ldc.i4.1
IL_0010: ceq
IL_0012: brfalse.s IL_001a
IL_0014: pop
IL_0015: br IL_0030
IL_001a: dup
IL_001b: ldc.i4 1000
IL_0020: ceq
IL_0022: brfalse.s IL_002a
IL_0024: pop
IL_0025: br IL_0032
IL_002a: pop
IL_002b: br IL_0036
IL_0030: ldc.i4.1
IL_0031: ret
IL_0032: ldc.i4.2
IL_0033: ret
IL_0034: ldc.i4.3
IL_0035: ret
IL_0036: ldc.i4.0
IL_0037: ret
