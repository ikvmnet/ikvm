.method System.Int32 $this::stringSwitch(System.String)
.maxstack 3
.initlocals true
.local [0] System.String
.local [1] System.Int32
// line 37
IL_0000: ldarg.0
IL_0001: stloc.0
IL_0002: ldc.i4.m1
IL_0003: stloc.1
IL_0004: ldloc.0
IL_0005: call System.Int32 java.lang.String::instancehelper_hashCode(System.String)
IL_000a: dup
IL_000b: ldc.i4.s 97
IL_000d: ceq
IL_000f: brfalse.s IL_0014
IL_0011: pop
IL_0012: br.s IL_0021
IL_0014: dup
IL_0015: ldc.i4.s 98
IL_0017: ceq
IL_0019: brfalse.s IL_001e
IL_001b: pop
IL_001c: br.s IL_0032
IL_001e: pop
IL_001f: br.s IL_0041
IL_0021: ldloc.0
IL_0022: ldstr "a"
IL_0027: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_002c: brfalse.s IL_0041
IL_002e: ldc.i4.0
IL_002f: stloc.1
IL_0030: br.s IL_0041
IL_0032: ldloc.0
IL_0033: ldstr "b"
IL_0038: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_003d: brfalse.s IL_0041
IL_003f: ldc.i4.1
IL_0040: stloc.1
IL_0041: ldloc.1
IL_0042: dup
IL_0043: ldc.i4.0
IL_0044: ceq
IL_0046: brfalse.s IL_004b
IL_0048: pop
IL_0049: br.s IL_0057
IL_004b: dup
IL_004c: ldc.i4.1
IL_004d: ceq
IL_004f: brfalse.s IL_0054
IL_0051: pop
IL_0052: br.s IL_0059
IL_0054: pop
IL_0055: br.s IL_005b
IL_0057: ldc.i4.1
IL_0058: ret
IL_0059: ldc.i4.2
IL_005a: ret
IL_005b: ldc.i4.0
IL_005c: ret
