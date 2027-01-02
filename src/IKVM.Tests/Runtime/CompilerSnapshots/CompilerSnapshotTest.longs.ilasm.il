.method static int64 CompilerSnapshotTest::longs(int64, int64, int32)
{
  ldarg.0
  ldarg.1
  mul
  ldarg.0
  ldarg.1
  dup
  ldc.i4.m1
  conv.i8
  bne.un.s L0
  pop
  neg
  br.s L1
L0:
  div
L1:
  add
  ldarg.0
  ldarg.1
  dup
  ldc.i4.m1
  conv.i8
  bne.un.s L2
  pop
  pop
  ldc.i4.0
  conv.i8
  br.s L3
L2:
  rem
L3:
  sub
  ldarg.2
  ldc.i4 63
  and
  shl
  ldarg.2
  ldc.i4 63
  and
  shr
  ldarg.2
  ldc.i4 63
  and
  shr.un
  ldarg.0
  ldarg.1
  ldarg.0
  ldc.i8 -1
  xor
  and
  or
  xor
  ret
}
