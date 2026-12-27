.method static int32 CompilerScopes::m(int32)
{
  .locals init (int32 V_0)
  ldarg.0
  pop
  ldc.i4 2
  // begin scope
  stloc V_0
  ldloc V_0
  ret
  // V_0 is b
  // end scope
}
