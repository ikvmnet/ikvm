using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Arrays. For .NET an array of a ghost interface is an array of objects, and in an array of a value type there are no objects.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// Gets the type of the elements of an array, whose components can be arrays again (JVMS 2.4), or the type itself if it is no array.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType GetInnermostElementType(TJvmType type)
    {
        while (_system.IsArray(type))
            type = _system.GetElementType(type);

        return type;
    }

    /// <summary>
    /// Gets whether the class of the components of an array can't be loaded now.
    /// </summary>
    /// <param name="array">The type of the array, or null.</param>
    /// <returns></returns>
    bool HasUnloadableComponents(VerificationType<TJvmType> array) => _types.IsObject(array) && _system.IsUnloadable(_types.GetComponentType(_types.GetClass(array)));

    #region Loads and stores

    /// <summary>
    /// Writes the load of a component of an array.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="array">The type of the array, or null.</param>
    void CompileArrayLoad(OpCode opCode, VerificationType<TJvmType> array)
    {
        if (opCode == OpCode.Aaload && _types.IsObject(array))
        {
            CompileObjectLoad(_types.GetComponentType(_types.GetClass(array)));
            return;
        }

        _il.Emit(opCode switch
        {
            OpCode.Iaload => ILOpCode.Ldelem_i4,
            OpCode.Laload => ILOpCode.Ldelem_i8,
            OpCode.Faload => ILOpCode.Ldelem_r4,
            OpCode.Daload => ILOpCode.Ldelem_r8,
            OpCode.Baload => ILOpCode.Ldelem_i1,
            OpCode.Caload => ILOpCode.Ldelem_u2,
            OpCode.Saload => ILOpCode.Ldelem_i2,
            _ => ILOpCode.Ldelem_ref,
        });
    }

    /// <summary>
    /// Writes the load of an object from an array.
    /// </summary>
    /// <param name="componentType"></param>
    void CompileObjectLoad(TJvmType componentType)
    {
        if (FindMissingClass(componentType) is { } error)
        {
            EmitError(error);
        }
        else if (_system.IsUnloadable(componentType))
        {
            EmitCall(HelperMethod.DynamicAaload);
        }
        else if (!_system.IsNonPrimitiveValueType(componentType))
        {
            _il.Emit(ILOpCode.Ldelem_ref);
        }
        else
        {
            _il.Emit(ILOpCode.Ldelema, _system.GetClrType(componentType));
            _il.Emit(ILOpCode.Ldobj, _system.GetClrType(componentType));
            _system.EmitBox(componentType, _il);
        }
    }

    /// <summary>
    /// Writes the store of a component of an array.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="array">The type of the array, or null.</param>
    void CompileArrayStore(OpCode opCode, VerificationType<TJvmType> array)
    {
        if (opCode == OpCode.Aastore && _types.IsObject(array))
        {
            CompileObjectStore(_types.GetComponentType(_types.GetClass(array)));
            return;
        }

        _il.Emit(opCode switch
        {
            OpCode.Iastore => ILOpCode.Stelem_i4,
            OpCode.Lastore => ILOpCode.Stelem_i8,
            OpCode.Fastore => ILOpCode.Stelem_r4,
            OpCode.Dastore => ILOpCode.Stelem_r8,
            OpCode.Bastore => ILOpCode.Stelem_i1,
            OpCode.Castore or OpCode.Sastore => ILOpCode.Stelem_i2,
            _ => ILOpCode.Stelem_ref,
        });
    }

    /// <summary>
    /// Writes the store of an object in an array.
    /// </summary>
    /// <param name="componentType"></param>
    void CompileObjectStore(TJvmType componentType)
    {
        if (FindMissingClass(componentType) is { } error)
        {
            EmitError(error);
        }
        else if (_system.IsUnloadable(componentType))
        {
            EmitCall(HelperMethod.DynamicAastore);
        }
        else if (!_system.IsNonPrimitiveValueType(componentType))
        {
            _il.Emit(ILOpCode.Stelem_ref);
        }
        else
        {
            var value = GetTemporary(_system.GetCoreType(CoreType.Object));
            _il.Emit(ILOpCode.Stloc, value);
            _il.Emit(ILOpCode.Ldelema, _system.GetClrType(componentType));
            _il.Emit(ILOpCode.Ldloc, value);
            _system.EmitUnbox(componentType, _il);
            _il.Emit(ILOpCode.Stobj, _system.GetClrType(componentType));
        }
    }

    #endregion

    #region Creation

    /// <summary>
    /// Writes anewarray.
    /// </summary>
    /// <param name="componentType"></param>
    void CompileNewArray(TJvmType componentType)
    {
        if (FindError(componentType, createsObject: true) is { } error)
            EmitError(error);
        else
            EmitNewArray(_il, componentType);
    }

    /// <summary>
    /// Writes the creation of an array whose length is on the stack.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="componentType"></param>
    void EmitNewArray(TCodeEmitter il, TJvmType componentType)
    {
        if (_system.IsUnloadable(componentType))
        {
            EmitClass(il, componentType);
            il.Emit(ILOpCode.Call, _system.GetHelperMethod(HelperMethod.DynamicNewarray));
        }
        else if (_system.IsGhost(componentType) || _system.IsGhostArray(componentType))
        {
            // the array gets a tag that says what it is for Java
            il.Emit(ILOpCode.Ldtoken, GetGhostArrayType(componentType, _system.GetArrayRank(componentType) + 1));
            il.Emit(ILOpCode.Call, _system.GetHelperMethod(GenericHelperMethod.AnewarrayGhost, _system.TypeAsArrayType(componentType)));
        }
        else
        {
            il.Emit(ILOpCode.Newarr, _system.TypeAsArrayType(componentType));
        }
    }

    /// <summary>
    /// Writes multianewarray.
    /// </summary>
    /// <param name="arrayType"></param>
    /// <param name="dimensionCount">How many dimensions have a length on the stack.</param>
    void CompileNewMultidimensionalArray(TJvmType arrayType, int dimensionCount)
    {
        if (FindError(arrayType, createsObject: true) is { } error)
        {
            EmitError(error);
            return;
        }

        var lengths = StoreLengths(dimensionCount);
        if (_system.IsUnloadable(arrayType))
        {
            _il.Emit(ILOpCode.Ldloc, lengths);
            EmitClass(_il, arrayType);
            EmitCall(HelperMethod.DynamicMultianewarray);
            return;
        }

        var isGhostArray = _system.IsGhostArray(arrayType);
        _il.Emit(ILOpCode.Ldtoken, isGhostArray ? GetGhostArrayType(arrayType, _system.GetArrayRank(arrayType)) : _system.TypeAsArrayType(arrayType));
        _il.Emit(ILOpCode.Ldloc, lengths);
        EmitCall(isGhostArray ? HelperMethod.MultianewarrayGhost : HelperMethod.Multianewarray);
        _il.Emit(ILOpCode.Castclass, _system.TypeAsArrayType(arrayType));
    }

    /// <summary>
    /// Gets the type that tells the runtime what an array of a ghost interface is for Java. For .NET it is only an array of objects.
    /// </summary>
    /// <param name="type">The ghost interface, or an array of it.</param>
    /// <param name="rank">The number of dimensions of the array.</param>
    /// <returns></returns>
    TClrType GetGhostArrayType(TJvmType type, int rank) => _system.MakeJaggedArrayType(_system.GetClrType(GetInnermostElementType(type)), rank);

    /// <summary>
    /// Writes what puts the lengths on the stack into an array.
    /// </summary>
    /// <param name="count"></param>
    /// <returns>The local variable with the array.</returns>
    TLocal StoreLengths(int count)
    {
        var int32 = _system.GetCoreType(CoreType.Int32);
        var lengths = GetTemporary(_system.MakeJaggedArrayType(int32, 1));
        var length = GetTemporary(int32);
        _il.EmitLdc_I4(count);
        _il.Emit(ILOpCode.Newarr, int32);
        _il.Emit(ILOpCode.Stloc, lengths);

        // the last one is on top
        for (var i = count - 1; i >= 0; i--)
        {
            _il.Emit(ILOpCode.Stloc, length);
            _il.Emit(ILOpCode.Ldloc, lengths);
            _il.EmitLdc_I4(i);
            _il.Emit(ILOpCode.Ldloc, length);
            _il.Emit(ILOpCode.Stelem_i4);
        }

        return lengths;
    }

    #endregion

}
