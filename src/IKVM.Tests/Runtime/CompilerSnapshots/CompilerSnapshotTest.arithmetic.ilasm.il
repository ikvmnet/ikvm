.method static int32 CompilerSnapshotTest::arithmetic(int32, int32)
{
  ldarg.0
  ldarg.1
  add
  ldarg.0
  ldarg.1
  sub
  mul
  ldarg.1
  dup
  ldc.i4.m1
  bne.un.s L0
  pop
  neg
  br.s L1
L0:
  div
L1:
  ldc.i4 7
  dup
  ldc.i4.m1
  bne.un.s L2
  pop
  pop
  ldc.i4.0
  br.s L3
L2:
  rem
L3:
  ldc.i4 2
  shl
  ldc.i4 1
  shr
  ldc.i4 1
  shr.un
  ldarg.0
  xor
  ldarg.1
  ldarg.0
  ldc.i4 -1
  xor
  and
  or
  ret
}
