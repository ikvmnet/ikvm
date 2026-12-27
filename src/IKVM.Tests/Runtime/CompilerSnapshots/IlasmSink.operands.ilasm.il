.method static void Test::method(int32)
{
  .locals init (int64 V_0, int64 V_1, object V_2)
  ldarg.s 5
  ldarg 300
  ldc.i4 5
  ldc.i8 -12345678901
  unaligned. 1
  ldind.i4
  ldstr "a \"quoted\" \\ string\u00e9\u000a"
  ldc.r4 float32(0x7FC00001)
  ldc.r8 float64(0x3FB999999999999A)
  ldc.r8 float64(0x8000000000000000)
  ldobj int32
  castclass Test
  castclass class Test[]
  ldsfld class System.Exception Test::'__<>field'
  newobj instance void Test::.ctor(int32&)
  callvirt instance int32 System.Object::GetHashCode()
  call !!0 class List`1<int32>::generic<class Test>()
  call void System.Threading.Thread::MemoryBarrier()
  call void System.Threading.Monitor::Enter(object)
  call void System.Threading.Monitor::Exit(object)
  ldvirtftn instance string System.Object::ToString()
  pop
  ldarg.1
  ldarg.1
  stloc V_0
  stloc V_1
  ldloc V_1
  ldloc V_0
  cgt
  ldloc V_1
  ldloc V_0
  clt
  sub
  stloc V_2
  ret
}
