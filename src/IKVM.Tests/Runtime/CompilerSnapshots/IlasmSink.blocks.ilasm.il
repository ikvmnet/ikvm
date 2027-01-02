.method static void Test::method(int32)
{
  .line 10
  ldarg.0
  switch (L0, L1)
L1:
  ldarg.0
  brtrue.s L0
  // begin scope
  .try
  {
    .line 11
    ldarg.1
    pop
    // end scope
  }
  catch System.Exception
  {
    pop
  }
  br.s -2
  .try
  {
    ldnull
    pop
  }
  finally
  {
    endfinally
  }
  br.s -2
  .try
  {
    leave.s 0
  }
  fault
  {
    endfinally
  }
  br.s -2
L0:
  .line 12
  ret
}
