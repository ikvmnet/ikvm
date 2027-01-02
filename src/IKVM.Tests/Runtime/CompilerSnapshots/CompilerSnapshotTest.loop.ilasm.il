.method static int32 CompilerSnapshotTest::loop(int32)
{
  .locals init (int32 V_0, int32 V_1)
  ldc.i4 0
  stloc V_0
  ldc.i4 0
  stloc V_1
L0:
  ldloc V_1
  ldarg.0
  bge.s L1
  ldloc V_0
  ldloc V_1
  add
  stloc V_0
  ldloc V_1
  ldc.i4 1
  add
  stloc V_1
  br.s L0
L1:
  ldloc V_0
  ret
}
