.method System.Int32 $this::stringSwitch(System.String)
.maxstack 2
.initlocals true
.local [0] System.String
.local [1] System.Int32
.local [2] System.Int32
// line 37
IL_0000: ldarg.0
IL_0001: stloc.0
IL_0002: ldc.i4.m1
IL_0003: stloc.1
IL_0004: ldloc.0
IL_0005: call System.Int32 java.lang.String::instancehelper_hashCode(System.String)
IL_000a: stloc.2
IL_000b: ldloc.2
IL_000c: ldc.i4.s 97
IL_000e: beq IL_0020
IL_0013: ldloc.2
IL_0014: ldc.i4.s 98
IL_0016: beq IL_0037
IL_001b: br IL_0049
IL_0020: ldloc.0
IL_0021: ldstr "a"
IL_0026: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_002b: brfalse IL_0049
IL_0030: ldc.i4.0
IL_0031: stloc.1
IL_0032: br IL_0049
IL_0037: ldloc.0
IL_0038: ldstr "b"
IL_003d: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_0042: brfalse IL_0049
IL_0047: ldc.i4.1
IL_0048: stloc.1
IL_0049: ldloc.1
IL_004a: stloc.2
IL_004b: ldloc.2
IL_004c: ldc.i4.0
IL_004d: beq IL_005e
IL_0052: ldloc.2
IL_0053: ldc.i4.1
IL_0054: beq IL_0060
IL_0059: br IL_0062
IL_005e: ldc.i4.1
IL_005f: ret
IL_0060: ldc.i4.2
IL_0061: ret
IL_0062: ldc.i4.0
IL_0063: ret
