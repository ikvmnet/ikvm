.method static int32 CompilerVerify::m()
{
  ldstr "Unable to pop operand off an empty stack (class: CompilerVerify, method: m, signature: ()I, offset: 1, instruction: Iadd)"
  newobj instance void java.lang.VerifyError::.ctor(string)
  throw
}
