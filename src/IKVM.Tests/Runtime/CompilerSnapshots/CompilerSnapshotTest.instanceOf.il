.method System.Boolean $this::instanceOf(System.Object)
.maxstack 2
.initlocals true
// line 70
IL_0000: ldarg.0
IL_0001: isinst System.String
IL_0006: brfalse.s IL_0019
IL_0008: ldarg.0
IL_0009: castclass System.String
IL_000e: call System.Int32 java.lang.String::instancehelper_length(System.String)
IL_0013: ldc.i4.0
IL_0014: ble.s IL_0019
IL_0016: ldc.i4.1
IL_0017: br.s IL_001a
IL_0019: ldc.i4.0
IL_001a: ret
