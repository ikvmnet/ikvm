.method static int32 CompilerOverlap::m(int32)
{
  .locals init (int32 V_0, int32 V_1)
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
  ldarg.0
  // begin scope
  stloc V_1
  ldloc V_1
  // begin scope
  stloc V_0
  ldloc V_1
  ldc.i4 1
  add
  stloc V_1
  // V_0 is x
  // end scope
  // V_1 is y
  // end scope
  // begin scope
L1:
  ldloc V_0
  ret
  // V_0 is x
  // end scope
}
