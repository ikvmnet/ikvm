.method static int32 CompilerSnapshotTest::whileTrueBreak(int32)
{
  .locals init (int32 V_0)
  ldc.i4 0
  stloc V_0
L0:
  ldloc V_0
  ldarg.0
  ble L1
  br L2
L1:
  ldloc V_0
  ldc.i4 2
  add
  stloc V_0
  br L0
L2:
  ldloc V_0
  ret
}
