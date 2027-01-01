.method static int32 CompilerArgument::m(bool)
{
  .locals init (int32 V_0)
  ldarg.0
  stloc V_0
  // V_0 is b
  ldloc V_0
  brfalse.s L0
  ldc.i4 1
  br.s L1
L0:
  ldc.i4 2
L1:
  ret
}
