.method System.Int32 $this::breakContinueInTry(System.Int32)
.maxstack 3
.initlocals true
.local [0] System.Int32
.try IL_0002 to IL_0021 fault handler IL_0021 to IL_002f
.try IL_004c to IL_0066 fault handler IL_0066 to IL_0074
.try IL_0091 to IL_00a5 catch System.Exception handler IL_00a5 to IL_00bc
.try IL_0091 to IL_00c3 fault handler IL_00c3 to IL_00d1
// line 51
IL_0000: ldc.i4.0
IL_0001: stloc.0
IL_0002: ldloc.0
IL_0003: ldloc.0
IL_0004: ldc.i4.1
IL_0005: add
IL_0006: stloc.0
IL_0007: ldarg.0
IL_0008: ble IL_0012
IL_000d: br IL_0017
IL_0012: leave IL_0031
IL_0017: leave IL_0036
IL_001c: leave IL_002f
IL_0021: ldsfld System.Int32 $this::counter
IL_0026: ldc.i4.1
IL_0027: add
IL_0028: stsfld System.Int32 $this::counter
IL_002d: endfinally
IL_002e: endfinally
IL_002f: br.s IL_002f
IL_0031: br IL_004c
IL_0036: br IL_003b
IL_003b: ldsfld System.Int32 $this::counter
IL_0040: ldc.i4.1
IL_0041: add
IL_0042: stsfld System.Int32 $this::counter
IL_0047: br IL_0106
IL_004c: ldloc.0
IL_004d: ldc.i4.2
IL_004e: ceq
IL_0050: brfalse.s IL_0057
IL_0052: br IL_005c
IL_0057: leave IL_0076
IL_005c: leave IL_007b
IL_0061: leave IL_0074
IL_0066: ldsfld System.Int32 $this::counter
IL_006b: ldc.i4.1
IL_006c: add
IL_006d: stsfld System.Int32 $this::counter
IL_0072: endfinally
IL_0073: endfinally
IL_0074: br.s IL_0074
IL_0076: br IL_0091
IL_007b: br IL_0080
IL_0080: ldsfld System.Int32 $this::counter
IL_0085: ldc.i4.1
IL_0086: add
IL_0087: stsfld System.Int32 $this::counter
IL_008c: br IL_0002
IL_0091: call System.Void $this::f()
IL_0096: br IL_009b
IL_009b: leave IL_00d3
IL_00a0: leave IL_00bc
IL_00a5: ldc.i4.2
IL_00a6: call java.lang.RuntimeException IKVM.Runtime.ByteCodeHelper::MapException<java.lang.RuntimeException>(System.Exception, IKVM.Runtime.ByteCodeHelper/MapFlags)
IL_00ab: brtrue IL_00b2
IL_00b0: rethrow
IL_00b2: leave IL_00d8
IL_00b7: leave IL_00bc
IL_00bc: br.s IL_00bc
IL_00be: leave IL_00d1
IL_00c3: ldsfld System.Int32 $this::counter
IL_00c8: ldc.i4.1
IL_00c9: add
IL_00ca: stsfld System.Int32 $this::counter
IL_00cf: endfinally
IL_00d0: endfinally
IL_00d1: br.s IL_00d1
IL_00d3: br IL_00de
IL_00d8: ldnull
IL_00d9: br IL_00ef
IL_00de: ldsfld System.Int32 $this::counter
IL_00e3: ldc.i4.1
IL_00e4: add
IL_00e5: stsfld System.Int32 $this::counter
IL_00ea: br IL_0101
IL_00ef: pop
IL_00f0: ldsfld System.Int32 $this::counter
IL_00f5: ldc.i4.1
IL_00f6: add
IL_00f7: stsfld System.Int32 $this::counter
IL_00fc: br IL_0002
IL_0101: br IL_0002
IL_0106: ldloc.0
IL_0107: ret
