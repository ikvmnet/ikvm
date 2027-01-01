.method static int64 CompilerSnapshotTest::wideLocals(int64, float64)
{
  .locals init (int64 V_0, float64 V_1)
  ldarg.0
  stloc V_0
  ldarg.1
  conv.r8
  stloc V_1
  ldloc V_0
  ldc.i8 1
  add
  stloc V_0
  ldloc V_1
  ldc.r8 float64(0x4000000000000000)
  mul
  conv.r8
  stloc V_1
  ldloc V_0
  ldloc V_1
  call int64 IKVM.Runtime.ByteCodeHelper::d2l(float64)
  add
  ret
}
