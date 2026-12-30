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
IL_000f: brfalse IL_001a
IL_0014: pop
IL_0015: br IL_0030
IL_001a: dup
IL_001b: ldc.i4.s 98
IL_001d: ceq
IL_001f: brfalse IL_002a
IL_0024: pop
IL_0025: br IL_0047
IL_002a: pop
IL_002b: br IL_0059
IL_0030: ldloc.0
IL_0031: ldstr "a"
IL_0036: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_003b: brfalse IL_0059
IL_0040: ldc.i4.0
IL_0041: stloc.1
IL_0042: br IL_0059
IL_0047: ldloc.0
IL_0048: ldstr "b"
IL_004d: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_0052: brfalse IL_0059
IL_0057: ldc.i4.1
IL_0058: stloc.1
IL_0059: ldloc.1
IL_005a: dup
IL_005b: ldc.i4.0
IL_005c: ceq
IL_005e: brfalse IL_0069
IL_0063: pop
IL_0064: br IL_007e
IL_0069: dup
IL_006a: ldc.i4.1
IL_006b: ceq
IL_006d: brfalse IL_0078
IL_0072: pop
IL_0073: br IL_0080
IL_0078: pop
IL_0079: br IL_0082
IL_007e: ldc.i4.1
IL_007f: ret
IL_0080: ldc.i4.2
IL_0081: ret
IL_0082: ldc.i4.0
IL_0083: ret
