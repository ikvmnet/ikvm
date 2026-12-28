using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Exceptions: some of .NET stand for others of Java, so they are mapped when they are caught, and mapped back when they are thrown again.
/// </para>
/// </remarks>
partial class MethodWriter<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// How the runtime maps an exception of .NET to one of Java. Its method takes the same numbers.
    /// </summary>
    [Flags]
    enum MapFlags
    {

        /// <summary>
        /// The exception is mapped.
        /// </summary>
        None = 0,

        /// <summary>
        /// The exception is of a Java class, so that it stays the same.
        /// </summary>
        NoRemapping = 1,

        /// <summary>
        /// The handler doesn't look at the exception, so that its stack trace isn't needed.
        /// </summary>
        Unused = 2,

    }

    /// <summary>
    /// Whether a catch handler has been written that only drops the exception, without mapping it.
    /// </summary>
    bool _dropsUnmappedException;

    /// <summary>
    /// Writes the beginning of a catch handler, which leaves the exception for Java on the stack.
    /// </summary>
    /// <param name="type">The class of exceptions that the handler catches.</param>
    /// <param name="isDropped">Whether the handler doesn't look at the exception.</param>
    void BeginCatchBlock(TJvmType type, bool isDropped)
    {
        var allExceptions = _system.GetCoreType(CoreType.Exception);
        var flags = isDropped ? MapFlags.Unused : MapFlags.None;
        if (_system.IsSameType(type, _system.TypeOfJavaLangThrowable))
        {
            _il.BeginCatchBlock(allExceptions);
            EmitMapException(flags, allExceptions);
            return;
        }

        // no exception of .NET is mapped to one of these
        if (!_system.IsUnloadable(type) && !_system.IsMapUnsafeException(type) && !_system.IsRemapped(type))
        {
            _il.BeginCatchBlock(_system.TypeAsExceptionType(type));
            if (isDropped)
                _dropsUnmappedException = true;
            else
                EmitMapException(MapFlags.NoRemapping, _system.TypeAsExceptionType(type));

            return;
        }

        // an exception of .NET can stand for one of these, so all of them have to be looked at
        if (!_system.IsUnloadable(type) && _system.IsSubTypeOf(type, _system.TypeOfCliSystemException))
            flags |= MapFlags.NoRemapping;

        _il.BeginCatchBlock(allExceptions);
        EmitMapOrRethrow(flags, type);
    }

    /// <summary>
    /// Writes what maps an exception, and throws it again if the result isn't of the class that the handler catches.
    /// </summary>
    /// <param name="flags"></param>
    /// <param name="type"></param>
    void EmitMapOrRethrow(MapFlags flags, TJvmType type)
    {
        if (_system.IsUnloadable(type))
        {
            _il.EmitLdc_I4((int)flags);
            EmitClass(_il, type);
            EmitCall(HelperMethod.DynamicMapException);
        }
        else
        {
            EmitMapException(flags, _system.TypeAsExceptionType(type));
        }

        // the result is null if the exception isn't of the class
        var isCaught = _il.DefineLabel();
        _il.Emit(ILOpCode.Dup);
        _il.Emit(ILOpCode.Brtrue, isCaught);
        _il.Emit(ILOpCode.Rethrow);
        _il.MarkLabel(isCaught);
    }

    /// <summary>
    /// Writes the call that maps an exception.
    /// </summary>
    /// <param name="flags"></param>
    /// <param name="type">The type of the result.</param>
    void EmitMapException(MapFlags flags, TClrType type)
    {
        _il.EmitLdc_I4((int)flags);
        _il.Emit(ILOpCode.Call, _system.GetHelperMethod(GenericHelperMethod.MapException, type));
    }

    /// <summary>
    /// Writes athrow.
    /// </summary>
    /// <param name="index"></param>
    void CompileThrow(int index)
    {
        // an exception that is thrown again may stand for one of .NET, which goes on as what it was. A new one can't
        if (_analysis.GetProducer(_analysis.GetIncomingStack(index).Top) is not { OpCode: OpCode.InvokeSpecial } producer || _classFile.GetMethodref(producer.ConstantIndex).Name != "<init>")
            EmitCall(HelperMethod.UnmapException);

        KeepThisAlive(index);
        _il.Emit(ILOpCode.Throw);
    }

}
