.method static float64 CompilerSnapshotTest::doubles(float64, float64)
{
  ldarg.0
  conv.r8
  ldarg.1
  conv.r8
  mul
  ldc.r8 float64(0x4008000000000000)
  div
  ldarg.0
  conv.r8
  ldarg.1
  conv.r8
  rem
  add
  ldarg.0
  conv.r8
  neg
  sub
  ret
}
