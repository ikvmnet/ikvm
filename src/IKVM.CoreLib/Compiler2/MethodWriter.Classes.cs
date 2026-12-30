using System.Reflection.Metadata;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Casts and tests of the class of an object.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    #region Casts

    /// <summary>
    /// Writes checkcast.
    /// </summary>
    /// <param name="type"></param>
    void CompileCast(TJvmType type)
    {
        if (FindClassError(type, createsObject: false) is { } error)
            EmitError(error);
        else if (_context.IsUnloadable(type))
            EmitDynamicCast(_il, type);
        else
            _context.EmitCheckcast(type, _il);
    }

    /// <summary>
    /// Writes a cast to a class that can't be loaded now. Null can be cast to every class, so the class isn't looked for then.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    void EmitDynamicCast(TCilGenerator il, TJvmType type)
    {
        var isNull = il.DefineLabel();
        il.Emit(ILOpCode.Dup);
        il.Emit(ILOpCode.Brfalse, isNull);
        EmitClass(il, type);
        il.Emit(ILOpCode.Call, _context.GetHelperMethod(HelperMethod.DynamicCast));
        il.MarkLabel(isNull);
    }

    /// <summary>
    /// Gets whether checkcast ends with the call of a method: for a class that can't be loaded now, and for the types of .NET that Java classes
    /// stand for.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool CastEndsWithCall(TJvmType type) => _context.IsUnloadable(type) || _context.IsRemapped(type) && _context.IsClrType(type);

    /// <summary>
    /// Gets whether .NET has to look at an object that the analyzer has accepted for a class without checking it. Unboxing a value type looks at
    /// the object itself. The value type of a ghost interface can hold any object, and calling a method on it throws if it isn't the right one.
    /// In signatures a class that can't be loaded is System.Object. And for a class of another assembly that the current one can't access, .NET would
    /// throw an exception instead of looking. There ikvmc has written a stub for the method that is called, which looks at the object.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool NeedsOperandCast(TJvmType type) => !_context.IsUnloadable(type) && (IsAccessible(type) || _context.IsInSameAssembly(type)) && !_context.IsGhostArray(type) && !NeedsConversionToSignature(type) && !_context.IsSameType(type, _context.TypeOfJavaLangObject);

    /// <summary>
    /// Writes the check that an object is of a type. If it isn't, the JVM would throw an IncompatibleClassChangeError for an interface. Other
    /// classes can only be wrong if one was missing when the code was verified, or if the object has taken the place of a string constant.
    /// </summary>
    /// <param name="type"></param>
    void EmitOperandCast(TJvmType type)
    {
        if (_context.IsInterfaceOrInterfaceArray(type))
            _context.EmitAssertType(type, _il);
        else
            _il.Emit(ILOpCode.Castclass, _context.TypeAsSignatureType(type));
    }

    #endregion

    #region Tests

    /// <summary>
    /// Writes instanceof.
    /// </summary>
    /// <param name="type"></param>
    void CompileInstanceOf(TJvmType type)
    {
        if (FindClassError(type, createsObject: false) is { } error)
        {
            EmitError(error);
        }
        else if (_context.IsUnloadable(type))
        {
            EmitDynamicInstanceOf(type);
        }
        else if (HasOwnInstanceTest(type))
        {
            _context.EmitInstanceOf(type, _il);
        }
        else
        {
            _il.Emit(ILOpCode.Isinst, _context.GetClrType(type));
            _il.Emit(ILOpCode.Ldnull);
            _il.Emit(ILOpCode.Cgt_un);
        }
    }

    /// <summary>
    /// Gets whether isinst can tell if an object is an instance of a class. What it pushes is null or not null, which is enough for a branch.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsTestedByIsinst(TJvmType type) => !_context.IsUnloadable(type) && !HasOwnInstanceTest(type) && IsAccessible(type);

    /// <summary>
    /// Gets whether isinst isn't enough for a type, because objects of other types of .NET are instances of it, too: ghost interfaces, and the
    /// types of .NET that Java classes stand for.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool HasOwnInstanceTest(TJvmType type) => _context.IsGhost(type) || _context.IsGhostArray(type) || _context.IsRemapped(type) && _context.IsClrType(type);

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
        if (_context.IsUnloadable(type) || !IsAccessible(type))
            return false;

        var (elementType, dimensionCount) = GetInnermostElementType(type);
        if (_context.IsGhost(elementType) || dimensionCount > 0 && _context.IsSameType(elementType, _context.TypeOfJavaLangObject))
            return false;

        return !(_context.IsRemapped(elementType) && _context.IsClrType(elementType) && (dimensionCount > 0 || _context.IsFinal(elementType)));
    }

    /// <summary>
    /// Gets whether the System.Type of a value says of which class it is. If the analyzer hasn't checked the object, it can be anything. And an
    /// object of some types can be an array, and not every array has a System.Type of its own.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsIdentifiedByClrType(VerificationType<TJvmType> type)
    {
        if (!type.IsObject || type.IsUnchecked)
            return false;

        var objectType = type.Type;
        return !_context.IsUnloadable(objectType) && !_types.IsArray(objectType) && _context.GetName(objectType) is not ("java.lang.Object" or "java.io.Serializable" or "java.lang.Cloneable");
    }

    /// <summary>
    /// Writes the load of the System.Type of a class.
    /// </summary>
    /// <param name="type"></param>
    void EmitClrType(TJvmType type)
    {
        _il.Emit(ILOpCode.Ldtoken, _context.IsRemapped(type) && _context.IsFinal(type) ? _context.GetClrType(type) : _context.TypeAsBaseType(type));
        EmitCall(HelperMethod.GetTypeFromHandle);
    }

    #endregion

}
