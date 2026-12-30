using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Local variables: each CIL variable gets its place when it is used for the first time, an argument or a local variable of .NET. Those with
/// the same origin and type share a local variable, because they are never in use at the same time. Code that isn't optimized keeps all local
/// variables in its stack frame, and a stack overflow ends the process. Only a variable that has a name for a debugger, or one whose only value
/// is a new object, has one of its own (<see cref="VariableOriginKind.NamedLocalVariable"/>, <see cref="VariableOriginKind.NewObject"/>).
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// A local variable of .NET.
    /// </summary>
    /// <param name="Origin">What the CIL variables that use it are in the Java code.</param>
    /// <param name="Type"></param>
    /// <param name="Local"></param>
    readonly record struct SharedLocal(VariableOrigin Origin, TClrType Type, TLocal Local);

    readonly ArrayBuilder<SharedLocal> _sharedLocals = new();

    /// <summary>
    /// For each CIL variable the position of its local variable in <see cref="_sharedLocals"/>, beginning with 1, or 0 if it has none yet.
    /// </summary>
    readonly ArrayBuilder<int> _localNumbers = new();

    /// <summary>
    /// Writes the store of the topmost value in a local variable of the Java code. If no instruction loads it, the value is dropped.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <param name="variable"></param>
    void CompileLocalStore(VerificationType<TJvmType> type, CilVariable variable)
    {
        if (_analysis.GetLoadCount(variable) == 0)
            variable = type.Kind == JvmTypeKind.Null ? _analysis.GetVariable(variable).VariableToClear : CilVariable.None;

        PopInto(type, variable);
    }

    /// <summary>
    /// Gets whether an instruction pushes null only for a store that changes nothing: no instruction loads the variable, or it still has the null that
    /// every local variable of .NET begins with. That is only known before the first merge point. Neither of the two instructions is written then.
    /// </summary>
    /// <remarks>
    /// Java code often does this before a try block or a condition. It isn't only superfluous: the JIT only knows the exact class of what is in a local
    /// variable if a single instruction stores into it. For a number the store has to stay, because the JIT looks for the first value of a loop counter.
    /// </remarks>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsUselessNull(int index)
    {
        if (!CanBeUselessNull(index))
            return false;

        var variable = _analysis[index + 1].Variable;
        return _analysis.GetLoadCount(variable) == 0 || !HasLocal(variable);
    }

    /// <summary>
    /// Gets whether <see cref="IsUselessNull"/> is true for an instruction, unless something has been stored in the local variable before. In contrast to
    /// that, the answer doesn't depend on what has been written so far.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool CanBeUselessNull(int index)
    {
        var store = index + 1;
        if (_code[index].OpCode != OpCode.AconstNull || _code[store].OpCode != OpCode.Astore || store >= _rangeEnd || IsMergePoint(store))
            return false;

        var variable = _analysis[store].Variable;
        if (_analysis.GetLoadCount(variable) == 0)
            return _analysis.GetVariable(variable).VariableToClear == CilVariable.None;

        return _analysis.IsExecutedOnce(store) && !IsArgument(variable, out _);
    }

    /// <summary>
    /// Writes iinc.
    /// </summary>
    /// <param name="variable"></param>
    /// <param name="increment"></param>
    void CompileIncrement(CilVariable variable, int increment)
    {
        if (_analysis.GetLoadCount(variable) == 0)
            return;

        EmitLoad(variable);
        _il.EmitLdc_I4(increment);
        _il.Emit(ILOpCode.Add);
        EmitStore(variable);
    }

    /// <summary>
    /// Writes an instruction that loads the value of a CIL variable.
    /// </summary>
    /// <param name="variable"></param>
    void EmitLoad(CilVariable variable)
    {
        if (IsArgument(variable, out var argumentIndex))
            _il.EmitLdarg(argumentIndex);
        else
            _il.Emit(ILOpCode.Ldloc, GetLocal(variable));
    }

    /// <summary>
    /// Writes an instruction that pops a value into a CIL variable.
    /// </summary>
    /// <param name="variable"></param>
    void EmitStore(CilVariable variable)
    {
        if (IsArgument(variable, out var argumentIndex))
            _il.EmitStarg(argumentIndex);
        else
            _il.Emit(ILOpCode.Stloc, GetLocal(variable));
    }

    /// <summary>
    /// Gets the local variable that a CIL variable becomes.
    /// </summary>
    /// <param name="variable">A variable that isn't an argument.</param>
    /// <returns></returns>
    TLocal GetLocal(CilVariable variable)
    {
        ref var number = ref _localNumbers[variable.Number];
        if (number == 0)
        {
            ref readonly var info = ref _analysis.GetVariable(variable);
            number = FindOrDeclareLocal(info.Origin, GetLocalType(info.Type)) + 1;
        }

        return _sharedLocals[number - 1].Local;
    }

    /// <summary>
    /// Gets whether the local variable that a CIL variable becomes has been declared already, so that something may have been stored in it.
    /// </summary>
    /// <param name="variable">A variable that isn't an argument.</param>
    /// <returns></returns>
    bool HasLocal(CilVariable variable)
    {
        ref readonly var info = ref _analysis.GetVariable(variable);
        return FindLocal(info.Origin, GetLocalType(info.Type)) >= 0;
    }

    /// <summary>
    /// Gets the local variable for a value of the operand stack that has to leave the evaluation stack for a while. For the same position and the
    /// same type it is always the same one.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    TLocal GetLocal(in OperandStackEntry<TJvmType> entry) => GetLocal(new(VariableOriginKind.OperandStack, entry.Count - 1), entry.Type);

    /// <summary>
    /// Gets the local variable for an origin and for values of a type. It is declared if there is none yet.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    TLocal GetLocal(VariableOrigin origin, VerificationType<TJvmType> type) => GetSharedLocal(origin, GetLocalType(type));

    /// <summary>
    /// Gets the local variable for an origin and a type. It is declared if there is none yet.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    TLocal GetSharedLocal(VariableOrigin origin, TClrType type) => _sharedLocals[FindOrDeclareLocal(origin, type)].Local;

    /// <summary>
    /// Finds the position of a local variable in <see cref="_sharedLocals"/>. It is declared if there is none yet.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    int FindOrDeclareLocal(VariableOrigin origin, TClrType type)
    {
        var number = FindLocal(origin, type);
        if (number >= 0)
            return number;

        _sharedLocals.Add(new(origin, type, _il.DeclareLocal(type)));
        return _sharedLocals.Count - 1;
    }

    /// <summary>
    /// Finds the position of a local variable in <see cref="_sharedLocals"/>.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="type"></param>
    /// <returns>The position, or -1 if there is none yet.</returns>
    int FindLocal(VariableOrigin origin, TClrType type)
    {
        for (var i = 0; i < _sharedLocals.Count; i++)
            if (_sharedLocals[i].Origin == origin && _context.IsSameClrType(_sharedLocals[i].Type, type))
                return i;

        return -1;
    }

    /// <summary>
    /// Gets a local variable for a value that is only needed for a few instructions.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TLocal GetTemporary(TClrType type) => GetSharedLocal(new(VariableOriginKind.Temporary), type);

    /// <summary>
    /// Gets the type of a local variable for values of a type. If nobody has checked that an object really is of its class, any object can be there.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType GetLocalType(VerificationType<TJvmType> type) => type.Kind switch
    {
        JvmTypeKind.Object when !type.IsUnchecked => _context.TypeAsLocalOrStackType(_types.GetAccessibleClass(type.Type)),
        >= JvmTypeKind.Int and <= JvmTypeKind.Double => _context.TypeAsLocalOrStackType(_types.ToComputationalType(type).Type),
        _ => _context.GetCoreType(CoreType.Object),
    };

}
