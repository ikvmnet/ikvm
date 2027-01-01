.method static int32 CompilerSynchronized::m(int32)
{
  .locals init (object V_0, int32 V_1, int32 V_2)
  call class java.lang.Class class IKVM.Runtime.ClassLiteral`1<class CompilerSynchronized>::get_Value()
  dup
  stloc V_0
  call void System.Threading.Monitor::Enter(object)
  .try
  {
    ldarg.0
    ldc.i4 1
    add
    // begin scope
    stloc V_1
    ldloc V_1
    stloc V_2
    leave.s L0
    // V_1 is x
    // end scope
  }
  finally
  {
    ldloc V_0
    call void System.Threading.Monitor::Exit(object)
    endfinally
  }
  br.s -2
L0:
  ldloc V_2
  ret
}
