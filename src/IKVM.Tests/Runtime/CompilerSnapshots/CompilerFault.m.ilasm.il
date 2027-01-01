.method static int32 CompilerFault::m(int32, int32)
{
  .locals init (int32 V_0, int32 V_1, int32 V_2)
  .try
  {
  L0:
    ldarg.0
    ldarg.1
    add
    // begin scope
    stloc V_0
    ldloc V_0
    starg.s 0
    br.s L1
    // V_0 is q
    // end scope
  L1:
    leave.s L2
  }
  fault
  {
    ldarg.0
    // begin scope
    stloc V_1
    ldloc V_1
    starg.s 1
    endfinally
    // V_1 is n
    // end scope
  }
  br.s -2
L2:
  br.s L3
L3:
  ldarg.0
  // begin scope
  stloc V_2
  ldloc V_2
  starg.s 1
  // V_2 is n
  // end scope
  br.s L4
L4:
  ldarg.1
  ret
}
