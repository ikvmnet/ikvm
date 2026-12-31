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
IL_000f: brfalse.s IL_0017
IL_0011: pop
IL_0012: br IL_002a
IL_0017: dup
IL_0018: ldc.i4.s 98
IL_001a: ceq
IL_001c: brfalse.s IL_0024
IL_001e: pop
IL_001f: br IL_0041
IL_0024: pop
IL_0025: br IL_0053
IL_002a: ldloc.0
IL_002b: ldstr "a"
IL_0030: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_0035: brfalse IL_0053
IL_003a: ldc.i4.0
IL_003b: stloc.1
IL_003c: br IL_0053
IL_0041: ldloc.0
IL_0042: ldstr "b"
IL_0047: call System.Boolean java.lang.String::instancehelper_equals(System.String, System.Object)
IL_004c: brfalse IL_0053
IL_0051: ldc.i4.1
IL_0052: stloc.1
IL_0053: ldloc.1
IL_0054: dup
IL_0055: ldc.i4.0
IL_0056: ceq
IL_0058: brfalse.s IL_0060
IL_005a: pop
IL_005b: br IL_0072
IL_0060: dup
IL_0061: ldc.i4.1
IL_0062: ceq
IL_0064: brfalse.s IL_006c
IL_0066: pop
IL_0067: br IL_0074
IL_006c: pop
IL_006d: br IL_0076
IL_0072: ldc.i4.1
IL_0073: ret
IL_0074: ldc.i4.2
IL_0075: ret
IL_0076: ldc.i4.0
IL_0077: ret
