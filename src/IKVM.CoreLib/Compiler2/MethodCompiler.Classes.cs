using System.Reflection.Metadata;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Casts and tests of the class of an object.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    #region Casts

    /// <summary>
    /// Writes checkcast.
    /// </summary>
    /// <param name="type"></param>
    void CompileCast(TJvmType type)
    {
        if (FindError(type, createsObject: false) is { } error)
            EmitError(error);
        else if (_system.IsUnloadable(type))
            EmitDynamicCast(_il, type);
        else
            _system.EmitCheckcast(type, _il);
    }

    /// <summary>
    /// Writes a cast to a class that can't be loaded now. Null can be cast to every class, so the class isn't looked for then.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    void EmitDynamicCast(TCodeEmitter il, TJvmType type)
    {
        var isNull = il.DefineLabel();
        il.Emit(ILOpCode.Dup);
        il.Emit(ILOpCode.Brfalse, isNull);
        EmitClass(il, type);
        il.Emit(ILOpCode.Call, _system.GetHelperMethod(HelperMethod.DynamicCast));
        il.MarkLabel(isNull);
    }

    /// <summary>
    /// Gets whether checkcast ends with the call of a method: for a class that can't be loaded now, and for the types of .NET that Java classes
    /// stand for.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool CastEndsWithCall(TJvmType type) => _system.IsUnloadable(type) || _system.IsRemapped(type) && _system.IsClrType(type);

    /// <summary>
    /// Gets whether .NET has to look at an object that the analyzer has accepted for a class without checking it. Unboxing a value type looks at
    /// the object itself. The value type of a ghost interface can hold any object, and calling a method on it throws if it isn't the right one.
    /// In signatures a class that can't be loaded is System.Object.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool NeedsOperandCast(TJvmType type) => !_system.IsUnloadable(type) && !_system.IsGhostArray(type) && !NeedsConversionToSignature(type) && !_system.IsSameType(type, _system.TypeOfJavaLangObject);

    /// <summary>
    /// Writes what makes sure that an object has a type. If it hasn't, the JVM would throw an IncompatibleClassChangeError for an interface, and
    /// other classes can only be wrong if one was missing when the code was verified.
    /// </summary>
    /// <param name="type"></param>
    void EmitOperandCast(TJvmType type)
    {
        if (_system.IsInterfaceOrInterfaceArray(type))
            _system.EmitAssertType(type, _il);
        else
            _il.Emit(ILOpCode.Castclass, _system.TypeAsSignatureType(type));
    }

    #endregion

    #region Tests

    /// <summary>
    /// Writes instanceof.
    /// </summary>
    /// <param name="type"></param>
    void CompileInstanceOf(TJvmType type)
    {
        if (FindError(type, createsObject: false) is { } error)
        {
            EmitError(error);
        }
        else if (_system.IsUnloadable(type))
        {
            EmitDynamicInstanceOf(type);
        }
        else if (HasOwnInstanceTest(type))
        {
            _system.EmitInstanceOf(type, _il);
        }
        else
        {
            _il.Emit(ILOpCode.Isinst, _system.GetClrType(type));
            _il.Emit(ILOpCode.Ldnull);
            _il.Emit(ILOpCode.Cgt_un);
        }
    }

    /// <summary>
    /// Gets whether isinst can tell if an object is an instance of a class. What it pushes is null or not null, which is enough for a branch.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsTestedByIsinst(TJvmType type) => !_system.IsUnloadable(type) && !HasOwnInstanceTest(type) && IsAccessible(type);

    /// <summary>
    /// Gets whether isinst isn't enough for a type, because objects of other types of .NET are instances of it, too: ghost interfaces, and the
    /// types of .NET that Java classes stand for.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool HasOwnInstanceTest(TJvmType type) => _system.IsGhost(type) || _system.IsGhostArray(type) || _system.IsRemapped(type) && _system.IsClrType(type);

    /// <summary>
    /// Writes the test for a class that can't be loaded now. Null is an instance of no class, so the class isn't looked for then.
    /// </summary>
    /// <param name="type"></param>
    void EmitDynamicInstanceOf(TJvmType type)
    {
        var isObject = _il.DefineLabel();
        var end = _il.DefineLabel();
        _il.Emit(ILOpCode.Dup);
        _il.Emit(ILOpCode.Brtrue, isObject);
        _il.Emit(ILOpCode.Pop);
        _il.EmitLdc_I4(0);
        _il.Emit(ILOpCode.Br, end);
        _il.MarkLabel(isObject);
        EmitClass(_il, type);
        EmitCall(HelperMethod.DynamicInstanceOf);
        _il.MarkLabel(end);
    }

    /// <summary>
    /// Gets whether all objects of a class have the same System.Type, and no others have it. An array of java.lang.CharSequence is an array of
    /// objects for .NET, for example, and the String of .NET is the one of Java.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool HasOwnClrType(TJvmType type)
    {
        if (_system.IsUnloadable(type) || !IsAccessible(type))
            return false;

        var isArray = _system.IsArray(type);
        var elementType = GetInnermostElementType(type);
        if (_system.IsGhost(elementType) || isArray && _system.IsSameType(elementType, _system.TypeOfJavaLangObject))
            return false;

        return !(_system.IsRemapped(elementType) && _system.IsClrType(elementType) && (isArray || _system.IsFinal(elementType)));
    }

    /// <summary>
    /// Gets whether the System.Type of a value says of which class it is. If the analyzer hasn't checked the object, it can be anything. And an
    /// object of some types can be an array, and not every array has a System.Type of its own.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsIdentifiedByClrType(VerificationType<TJvmType> type)
    {
        if (!_types.IsObject(type) || _types.IsUnchecked(type))
            return false;

        var objectType = _types.GetClass(type);
        return !_system.IsUnloadable(objectType) && !_system.IsArray(objectType) && _linker.GetName(objectType) is not ("java.lang.Object" or "java.io.Serializable" or "java.lang.Cloneable");
    }

    /// <summary>
    /// Writes the load of the System.Type of a class.
    /// </summary>
    /// <param name="type"></param>
    void EmitClrType(TJvmType type)
    {
        _il.Emit(ILOpCode.Ldtoken, _system.IsRemapped(type) && _system.IsFinal(type) ? _system.GetClrType(type) : _system.TypeAsBaseType(type));
        EmitCall(HelperMethod.GetTypeFromHandle);
    }

    #endregion

}
