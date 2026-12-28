using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Single instructions.
/// </para>
/// </remarks>
partial class MethodWriter<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// Writes the call of a method of the runtime or of .NET.
    /// </summary>
    /// <param name="method"></param>
    void EmitCall(HelperMethod method) => _il.Emit(ILOpCode.Call, _system.GetHelperMethod(method));

    /// <summary>
    /// Writes a single instruction. Its operands are on the stack.
    /// </summary>
    /// <param name="index"></param>
    void CompileInstruction(int index)
    {
        ref readonly var instruction = ref _code[index];

        // the operands of a call are converted together with what the call needs itself
        if (!instruction.InvokesMethod)
            ConvertOperands(index);

        switch (instruction.OpCode)
        {
            case OpCode.Nop:
                break;
            case OpCode.AconstNull:
                _il.Emit(ILOpCode.Ldnull);
                break;
            case OpCode.Ldc when instruction.IsNumericConstant:
                EmitNumber(instruction);
                break;
            case OpCode.Ldc:
                CompileConstant(instruction);
                break;

            case >= OpCode.Iload and <= OpCode.Aload:
                PushFrom(_analysis.GetOutgoingStack(index).Top.Type, _analysis[index].Variable);
                break;
            case >= OpCode.Istore and <= OpCode.Astore:
                CompileLocalStore(_analysis.GetIncomingStack(index).Top.Type, _analysis[index].Variable);
                break;
            case OpCode.Iinc:
                CompileIncrement(_analysis[index].Variable, instruction.Increment);
                break;

            case >= OpCode.Iaload and <= OpCode.Saload:
                CompileArrayLoad(instruction.OpCode, _analysis.GetIncomingStack(index)[1].Type);
                break;
            case >= OpCode.Iastore and <= OpCode.Sastore:
                CompileArrayStore(instruction.OpCode, _analysis.GetIncomingStack(index)[2].Type);
                break;
            case OpCode.Arraylength:
                _il.Emit(ILOpCode.Ldlen);
                _il.Emit(ILOpCode.Conv_i4);
                break;
            case OpCode.Newarray:
                _il.Emit(ILOpCode.Newarr, _system.TypeAsArrayType(_types.GetPrimitiveType(instruction.ComponentKind)));
                break;
            case OpCode.Anewarray:
                CompileNewArray(GetClass(instruction));
                break;
            case OpCode.Multianewarray:
                CompileNewMultidimensionalArray(GetClass(instruction), instruction.DimensionCount);
                break;

            case >= OpCode.Pop and <= OpCode.Swap:
                RearrangeStack(instruction.OpCode, _analysis.GetIncomingStack(index));
                break;
            case >= OpCode.Iadd and <= OpCode.Lxor:
                CompileArithmetic(instruction.OpCode, _analysis.GetIncomingStack(index).Top);
                break;
            case >= OpCode.I2l and <= OpCode.I2s:
                CompileConversion(instruction.OpCode);
                break;
            case >= OpCode.Lcmp and <= OpCode.Dcmpg:
                CompileComparison(instruction.OpCode);
                break;

            case OpCode.Goto when _code.IsEndlessLoop(index):
                LoopForever(index);
                break;
            case OpCode.Goto:
                Branch(index, instruction.BranchTarget);
                break;
            case OpCode.LookupSwitch:
                CompileSwitch(index);
                break;
            case >= OpCode.Ireturn and <= OpCode.Return:
                CompileReturn(index, hasValue: instruction.OpCode != OpCode.Return);
                break;
            case OpCode.Athrow:
                CompileThrow(index);
                break;

            case >= OpCode.GetStatic and <= OpCode.PutField:
                CompileFieldAccess(index);
                break;
            case OpCode.InvokeDynamic:
                CompileInvokeDynamic(index);
                break;
            case >= OpCode.InvokeVirtual and <= OpCode.InvokeInterface:
                CompileInvoke(index);
                break;
            case OpCode.New:
                CompileNew(index);
                break;
            case OpCode.Checkcast:
                CompileCast(GetClass(instruction));
                break;
            case OpCode.InstanceOf:
                CompileInstanceOf(GetClass(instruction));
                break;
            case OpCode.MonitorEnter:
                EmitCall(HelperMethod.MonitorEnter);
                break;
            case OpCode.MonitorExit:
                EmitCall(HelperMethod.MonitorExit);
                break;

            default:
                if (!instruction.IsConditionalBranch)
                    throw new InvalidOperationException($"{instruction.OpCode} is unknown.");

                BranchIf(BranchCondition.FromBranch(instruction.OpCode), index, instruction.BranchTarget);
                break;
        }
    }

    /// <summary>
    /// Gets the class that an instruction names.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    TJvmType GetClass(in JvmInstruction instruction) => _classFile.GetConstantPoolClassType(instruction.ConstantIndex);

}
