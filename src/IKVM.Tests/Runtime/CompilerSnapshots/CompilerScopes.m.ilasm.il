.method static int32 CompilerScopes::m(int32)
{
  .locals init (int32 b_0)
  // begin scope
  // begin scope
  ldarg.0
  pop
  ldc.i4 2
  // end scope
  // begin scope
  stloc b_0
  ldloc b_0
  ret
  // end scope
  // end scope
}
