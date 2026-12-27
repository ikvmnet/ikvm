.method static int32 CompilerTwoNames::m(bool)
{
  .locals init (int32 V_0)
  ldarg.0
  stloc V_0
  // V_0 is b
  // begin scope
  ldloc V_0
  ret
  // V_0 is c
  // end scope
}
