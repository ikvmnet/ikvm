.method static int32 CompilerTwoEntries::m(int32)
{
  .locals init (int32 V_0)
  ldarg.0
  ldc.i4.0
  ble.s L0
  ldc.i4 1
  // begin scope
  stloc V_0
  br.s L1
  // V_0 is x
  // end scope
L0:
  ldc.i4 2
  // begin scope
  stloc V_0
L1:
  ldloc V_0
  ret
  // V_0 is x
  // end scope
}
