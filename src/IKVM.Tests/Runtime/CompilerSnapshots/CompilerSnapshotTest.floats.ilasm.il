.method static float32 CompilerSnapshotTest::floats(float32, float32)
{
  ldarg.0
  conv.r4
  ldarg.1
  conv.r4
  mul
  conv.r4
  ldc.r4 float32(0x40400000)
  div
  conv.r4
  ldarg.0
  conv.r4
  ldarg.1
  conv.r4
  rem
  conv.r4
  add
  conv.r4
  ldarg.0
  conv.r4
  neg
  sub
  conv.r4
  ret
}
