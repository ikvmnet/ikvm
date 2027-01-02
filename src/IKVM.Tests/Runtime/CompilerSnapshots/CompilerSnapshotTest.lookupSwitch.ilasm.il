.method static int32 CompilerSnapshotTest::lookupSwitch(int32)
{
  ldarg.0
  dup
  ldc.i4 -5
  ceq
  brfalse.s L0
  pop
  br.s L1
L0:
  dup
  ldc.i4 1
  ceq
  brfalse.s L2
  pop
  br.s L3
L2:
  dup
  ldc.i4 1000
  ceq
  brfalse.s L4
  pop
  br.s L5
L4:
  pop
  br.s L6
L3:
  ldc.i4 1
  ret
L5:
  ldc.i4 2
  ret
L1:
  ldc.i4 3
  ret
L6:
  ldc.i4 0
  ret
}
