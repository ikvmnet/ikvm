.method System.Int32 $this::stringSwitch(System.String)
.maxstack 15
.initlocals true
.local [0] System.String
.local [1] System.Int32
// line 37
IL_0000: ldarg.0
IL_0001: stloc.0
IL_0002: ldc.i4 -1
IL_0007: stloc.1
IL_0008: ldloc.0
IL_0009: call System.Int32 java.lang.String::instancehelper_hashCode(System.String)
IL_000e: dup
IL_000f: ldc.i4 97
IL_0014: ceq
IL_0016: brfalse.s IL_001b
IL_0018: pop
IL_0019: br.s IL_002b
IL_001b: dup
IL_001c: ldc.i4 98
IL_0021: ceq
IL_0023: brfalse.s IL_0028
IL_0025: pop
IL_0026: br.s IL_0040
IL_0028: pop
IL_0029: br.s IL_0053
IL_002b: ldloc.0
IL_002c: ldstr "a"
IL_0031: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_0036: brfalse.s IL_0053
IL_0038: ldc.i4 0
IL_003d: stloc.1
IL_003e: br.s IL_0053
IL_0040: ldloc.0
IL_0041: ldstr "b"
IL_0046: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_004b: brfalse.s IL_0053
IL_004d: ldc.i4 1
IL_0052: stloc.1
IL_0053: ldloc.1
IL_0054: dup
IL_0055: ldc.i4 0
IL_005a: ceq
IL_005c: brfalse.s IL_0061
IL_005e: pop
IL_005f: br.s IL_0071
IL_0061: dup
IL_0062: ldc.i4 1
IL_0067: ceq
IL_0069: brfalse.s IL_006e
IL_006b: pop
IL_006c: br.s IL_0077
IL_006e: pop
IL_006f: br.s IL_007d
IL_0071: ldc.i4 1
IL_0076: ret
IL_0077: ldc.i4 2
IL_007c: ret
IL_007d: ldc.i4 0
IL_0082: ret
