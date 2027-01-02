.method static int32 CompilerSnapshotTest::compares(int64, int64, float64, float64, float32, float32)
{
  .locals init (int32 V_0)
  ldc.i4 0
  stloc V_0
  ldarg.0
  ldarg.1
  bge.s L0
  ldloc V_0
  ldc.i4 1
  add
  stloc V_0
L0:
  ldarg.2
  conv.r8
  ldarg.3
  conv.r8
  ble.un.s L1
  ldloc V_0
  ldc.i4 2
  add
  stloc V_0
L1:
  ldarg.2
  conv.r8
  ldarg.3
  conv.r8
  bgt.un.s L2
  ldloc V_0
  ldc.i4 4
  add
  stloc V_0
L2:
  ldarg.s 4
  conv.r4
  ldarg.s 5
  conv.r4
  bge.un.s L3
  ldloc V_0
  ldc.i4 8
  add
  stloc V_0
L3:
  ldarg.s 4
  conv.r4
  ldarg.s 5
  conv.r4
  blt.un.s L4
  ldloc V_0
  ldc.i4 16
  add
  stloc V_0
L4:
  ldloc V_0
  ret
}
