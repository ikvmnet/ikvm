.method static int32 CompilerTwoLocals::m(int32)
{
  .locals init (int32 V_0, int32 V_1)
  ldarg.0
  ldc.i4.0
  ble.s L0
  ldc.i4 1
  // begin scope
  stloc V_0
  ldloc V_0
  starg.s 0
  br.s L1
  // V_0 is x
  // end scope
L0:
  ldc.i4 2
  // begin scope
  stloc V_0
L1:
  ldarg.0
  ldloc V_0
  add
  starg.s 0
  ldc.i4 3
  stloc V_1
  // V_0 is x
  // end scope
  // begin scope
  ldarg.0
  ldloc V_1
  add
  ret
  // V_1 is x
  // end scope
}
