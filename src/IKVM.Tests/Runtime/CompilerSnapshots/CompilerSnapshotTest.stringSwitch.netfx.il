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
IL_0016: brfalse.s IL_001e
IL_0018: pop
IL_0019: br IL_0034
IL_001e: dup
IL_001f: ldc.i4 98
IL_0024: ceq
IL_0026: brfalse.s IL_002e
IL_0028: pop
IL_0029: br IL_004f
IL_002e: pop
IL_002f: br IL_0065
IL_0034: ldloc.0
IL_0035: ldstr "a"
IL_003a: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_003f: brfalse IL_0065
IL_0044: ldc.i4 0
IL_0049: stloc.1
IL_004a: br IL_0065
IL_004f: ldloc.0
IL_0050: ldstr "b"
IL_0055: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_005a: brfalse IL_0065
IL_005f: ldc.i4 1
IL_0064: stloc.1
IL_0065: ldloc.1
IL_0066: dup
IL_0067: ldc.i4 0
IL_006c: ceq
IL_006e: brfalse.s IL_0076
IL_0070: pop
IL_0071: br IL_008c
IL_0076: dup
IL_0077: ldc.i4 1
IL_007c: ceq
IL_007e: brfalse.s IL_0086
IL_0080: pop
IL_0081: br IL_0092
IL_0086: pop
IL_0087: br IL_0098
IL_008c: ldc.i4 1
IL_0091: ret
IL_0092: ldc.i4 2
IL_0097: ret
IL_0098: ldc.i4 0
IL_009d: ret
