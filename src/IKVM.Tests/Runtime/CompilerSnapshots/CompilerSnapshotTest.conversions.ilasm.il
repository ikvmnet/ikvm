.method static int32 CompilerSnapshotTest::conversions(float64, int64, float32, int32)
{
  ldarg.0
  conv.r8
  call int32 IKVM.Runtime.ByteCodeHelper::d2i(float64)
  ldarg.1
  conv.i4
  add
  ldarg.2
  conv.r4
  call int32 IKVM.Runtime.ByteCodeHelper::f2i(float32)
  add
  ldarg.3
  conv.i1
  add
  ldarg.3
  conv.u2
  add
  ldarg.3
  conv.i2
  add
  ldarg.0
  conv.r8
  call int64 IKVM.Runtime.ByteCodeHelper::d2l(float64)
  conv.i4
  add
  ldarg.1
  conv.r4
  call int32 IKVM.Runtime.ByteCodeHelper::f2i(float32)
  add
  ldarg.2
  conv.r4
  conv.r8
  call int32 IKVM.Runtime.ByteCodeHelper::d2i(float64)
  add
  ret
}
