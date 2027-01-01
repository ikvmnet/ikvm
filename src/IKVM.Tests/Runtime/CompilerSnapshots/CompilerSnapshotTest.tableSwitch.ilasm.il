.method static int32 CompilerSnapshotTest::tableSwitch(int32)
{
  ldarg.0
  switch (L0, L1, L2)
  br.s L3
L0:
  ldc.i4 10
  ret
L1:
  ldc.i4 11
  ret
L2:
  ldc.i4 12
  ret
L3:
  ldc.i4 -1
  ret
}
