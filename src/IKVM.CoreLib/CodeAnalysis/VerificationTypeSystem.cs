using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The verification type system (JVMS 4.10.1.2): what the types of the values in a method are, and whether a value of one type can be used
/// where another type is expected.
/// </summary>
/// <remarks>
/// <para>
/// A class that can't be loaded is no error here. It has a type like every other class, and is assignable to and from others without a
/// check.
/// </para>
/// <para>
/// No member loads a class, because that can execute Java code which needs the class that is being compiled. Everything that the code refers
/// to has been loaded before.
/// </para>
/// </remarks>
/// <typeparam name="TContext">What answers the questions about types.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class VerificationTypeSystem<TContext, TJvmType>
    where TContext : IVerificationTypeSystemContext<TJvmType>
    where TJvmType : notnull
{

    readonly TContext _context;
    readonly TJvmType _currentClass;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context"></param>
    public VerificationTypeSystem(TContext context)
    {
        _context = context;
        _currentClass = context.CurrentClass;
        CurrentClass = GetVerificationType(_currentClass);
        Int = GetVerificationType(context.TypeOfInt);
        Boolean = GetVerificationType(context.TypeOfBoolean);
        Float = GetVerificationType(context.TypeOfFloat);
        Long = GetVerificationType(context.TypeOfLong);
        Double = GetVerificationType(context.TypeOfDouble);
        Null = new(JvmTypeKind.Null, default!);
        UninitializedThis = new(JvmTypeKind.UninitializedThis, default!);
        Throwable = GetVerificationType(context.TypeOfJavaLangThrowable);
    }

    #region Types

    /// <summary>
    /// Gets what is known about a value of a type.
    /// </summary>
    /// <param name="type">The type of a field, a parameter or a result, or a class that the code names.</param>
    /// <returns></returns>
    public VerificationType<TJvmType> GetVerificationType(TJvmType type) => new(_context.GetKind(type), type);

    /// <summary>
    /// Gets the type of the current class.
    /// </summary>
    public VerificationType<TJvmType> CurrentClass { get; }

    /// <summary>
    /// Gets the type int.
    /// </summary>
    public VerificationType<TJvmType> Int { get; }

    /// <summary>
    /// Gets the type boolean.
    /// </summary>
    public VerificationType<TJvmType> Boolean { get; }

    /// <summary>
    /// Gets the type float.
    /// </summary>
    public VerificationType<TJvmType> Float { get; }

    /// <summary>
    /// Gets the type long.
    /// </summary>
    public VerificationType<TJvmType> Long { get; }

    /// <summary>
    /// Gets the type double.
    /// </summary>
    public VerificationType<TJvmType> Double { get; }

    /// <summary>
    /// Gets the type of the null reference.
    /// </summary>
    public VerificationType<TJvmType> Null { get; }

    /// <summary>
    /// Gets the type of the object that a constructor is executed on, before it has called another constructor.
    /// </summary>
    public VerificationType<TJvmType> UninitializedThis { get; }

    /// <summary>
    /// Gets the type java.lang.Throwable.
    /// </summary>
    public VerificationType<TJvmType> Throwable { get; }

    /// <summary>
    /// Gets the type of an object that an instruction new has created, before a constructor has been called on it.
    /// </summary>
    /// <param name="index">The index of the instruction.</param>
    /// <returns></returns>
    public VerificationType<TJvmType> GetUninitialized(int index) => new(JvmTypeKind.Uninitialized, default!, index);

    /// <summary>
    /// Gets the type of the value that jsr pushes.
    /// </summary>
    /// <param name="returnTarget">The index of the instruction that ret goes on with, or 0 if the subroutine doesn't return.</param>
    /// <returns></returns>
    public VerificationType<TJvmType> GetReturnAddress(int returnTarget) => new(JvmTypeKind.ReturnAddress, default!, returnTarget);

    /// <summary>
    /// Gets the type of the values that the instructions of the JVM push for a kind.
    /// </summary>
    /// <param name="kind">The kind of a number or of null.</param>
    /// <returns></returns>
    public VerificationType<TJvmType> GetType(JvmTypeKind kind) => kind switch
    {
        JvmTypeKind.Int => Int,
        JvmTypeKind.Boolean => Boolean,
        JvmTypeKind.Float => Float,
        JvmTypeKind.Long => Long,
        JvmTypeKind.Double => Double,
        JvmTypeKind.Null => Null,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    #endregion

    #region Kinds

    /// <summary>
    /// Gets the type that the JVM computes with: int for boolean, byte, char and short, otherwise the same type (JVMS 2.11.1).
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public VerificationType<TJvmType> ToComputationalType(in VerificationType<TJvmType> type) => type.IsInt ? Int : type;

    /// <summary>
    /// Gets the type that a value has on the operand stack if it comes from a field, an array or a method of a type. Only of a boolean more is
    /// known than of any int.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public VerificationType<TJvmType> ToStackType(in VerificationType<TJvmType> type) => type.Kind == JvmTypeKind.Boolean ? type : ToComputationalType(type);

    #endregion

    #region Classes

    /// <summary>
    /// Gets whether two types are the same.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public bool IsSame(in VerificationType<TJvmType> first, in VerificationType<TJvmType> second)
    {
        if (first.Kind != second.Kind || first.Instruction != second.Instruction)
            return false;

        return !first.IsObject || first.IsUnchecked == second.IsUnchecked && IsSameClass(first.Type, second.Type);
    }

    /// <summary>
    /// Gets whether two classes are the same.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public bool IsSameClass(TJvmType first, TJvmType second) => _context.IsSameType(first, second) || IsSameUnloadable(first, second);

    /// <summary>
    /// Gets whether two classes that can't be loaded are the same. Each time one is looked up there can be a new type for it, but it has the same
    /// name.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    bool IsSameUnloadable(TJvmType first, TJvmType second) => _context.IsUnloadable(first) && _context.IsUnloadable(second) && _context.GetName(first) == _context.GetName(second);

    /// <summary>
    /// Gets the type that CIL can use for a class. .NET doesn't let it use one that the current class can't access. Then it is the nearest
    /// superclass that is accessible.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public TJvmType GetAccessibleClass(TJvmType type) => _context.IsUnloadable(type) || _context.IsAccessibleFrom(type, _currentClass) ? type : _context.GetPublicBaseType(type);

    /// <summary>
    /// Gets whether a type is certain to be an interface. Of one that can't be loaded that is unknown.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public bool IsInterface(TJvmType type) => !_context.IsUnloadable(type) && _context.IsInterface(type);

    /// <summary>
    /// Gets whether a class or interface names an interface as one of its direct superinterfaces.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="interfaceType"></param>
    /// <returns></returns>
    public bool IsDirectSuperinterface(TJvmType type, TJvmType interfaceType) => !_context.IsUnloadable(type) && _context.NamesInterface(type, interfaceType);

    #endregion

    #region Assignability

    /// <summary>
    /// Gets whether a value of one type can be used where another one is expected (isAssignable in JVMS 4.10.1.2). Whether one of them is
    /// unchecked doesn't matter.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    public Assignability GetAssignability(in VerificationType<TJvmType> source, in VerificationType<TJvmType> target)
    {
        if (source.IsObject && target.IsObject)
            return GetClassAssignability(source.Type, target.Type);

        var isAssignable = IsSame(source, target) || source.IsInt && target.IsInt || target.IsObject && source.Kind == JvmTypeKind.Null;
        return isAssignable ? Assignability.Assignable : Assignability.NotAssignable;
    }

    /// <summary>
    /// Gets whether an object of one class can be used as an object of another one.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    public Assignability GetClassAssignability(TJvmType source, TJvmType target)
    {
        if (IsSameClass(source, target))
            return Assignability.Assignable;

        if (!IsAssignable(source, target))
            return Assignability.NotAssignable;

        var isCertain = !_context.IsUnloadable(source) && !_context.IsUnloadable(target) && _context.IsAssignableTo(GetAccessibleClass(source), target);
        return isCertain ? Assignability.Assignable : Assignability.Unchecked;
    }

    /// <summary>
    /// Gets whether the JVM specification lets a value of one type be used where another one is expected (JVMS 4.10.1.2).
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsAssignable(TJvmType source, TJvmType target)
    {
        if (_context.IsSameType(source, target) || _context.IsSameType(target, _context.TypeOfJavaLangObject))
            return true;

        // the name says whether a type is an array, and of what, even if the class can't be loaded
        if (IsArray(target))
            return IsArray(source) && IsComponentAssignable(GetComponentType(source), GetComponentType(target));

        // that a class is missing only matters when the object is used
        if (_context.IsUnloadable(target))
            return true;

        // the analyzer doesn't look at interfaces, except that arrays only implement two of them
        if (_context.IsInterface(target))
            return !IsArray(source) || _context.GetName(target) is "java.lang.Cloneable" or "java.io.Serializable";

        if (IsArray(source))
            return false;

        if (_context.IsUnloadable(source))
            return true;

        // a superclass that can't be loaded may be the one that is asked for
        return !_context.IsInterface(source) && (_context.IsSubTypeOf(source, target) || _context.HasUnloadableBaseType(source));
    }

    /// <summary>
    /// Gets whether an array with components of one type can be used as an array of another type.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsComponentAssignable(TJvmType source, TJvmType target)
    {
        if (_context.IsSameType(source, target))
            return true;

        return !_context.IsPrimitive(source) && !_context.IsPrimitive(target) && !IsClrValueType(source) && IsAssignable(source, target);
    }

    /// <summary>
    /// Gets whether a type is a value type of .NET. An array of them is no array of objects, although Java code sees them as objects.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsClrValueType(TJvmType type) => !_context.IsUnloadable(type) && _context.IsNonPrimitiveValueType(type);

    /// <summary>
    /// Gets the first common superclass of the classes of two objects (JVMS 4.10.2.2). If one of them is an interface that the other one
    /// implements, it is that. If there is nothing better, it is java.lang.Object.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public VerificationType<TJvmType> GetCommonSuperclass(VerificationType<TJvmType> first, VerificationType<TJvmType> second) => GetVerificationType(GetCommonSuperclass(first.Type, second.Type));

    /// <summary>
    /// Gets the first common superclass of two classes, or the one that is an interface if the other one implements it. If there is nothing
    /// better, it is java.lang.Object.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    TJvmType GetCommonSuperclass(TJvmType first, TJvmType second)
    {
        if (_context.IsSameType(first, second))
            return first;

        var javaLangObject = _context.TypeOfJavaLangObject;
        if (IsArray(first) && IsArray(second))
        {
            var (firstComponent, secondComponent) = (GetComponentType(first), GetComponentType(second));
            if (_context.IsPrimitive(firstComponent) || _context.IsPrimitive(secondComponent) || IsClrValueType(firstComponent) || IsClrValueType(secondComponent))
                return javaLangObject;

            return GetArrayType(GetCommonSuperclass(firstComponent, secondComponent));
        }

        // the superclasses of a class that can't be loaded are unknown
        if (_context.IsUnloadable(first) || _context.IsUnloadable(second))
            return javaLangObject;

        if (_context.IsInterface(first) && _context.ImplementsInterface(second, first))
            return first;

        if (_context.IsInterface(second) && _context.ImplementsInterface(first, second))
            return second;

        if (_context.IsInterface(first) || _context.IsInterface(second))
            return javaLangObject;

        var common = first;
        while (!_context.IsSubTypeOf(second, common))
        {
            var superclass = _context.GetBaseType(common);
            if (_context.IsNil(superclass))
                return javaLangObject;

            common = superclass;
        }

        return common;
    }

    #endregion

    #region Arrays

    /// <summary>
    /// Gets whether a type is an array.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public bool IsArray(TJvmType type) => _context.GetName(type) is ['[', ..];

    /// <summary>
    /// Gets whether a value is an array, and not null.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public bool IsArray(VerificationType<TJvmType> type) => type.IsObject && IsArray(type.Type);

    /// <summary>
    /// Gets what the components of an array are, or <see cref="ArrayComponentKind.None"/> if the value is no array or null.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public ArrayComponentKind GetComponentKind(in VerificationType<TJvmType> type)
    {
        if (!type.IsObject)
            return ArrayComponentKind.None;

        // the character after the bracket says what the components are
        return _context.GetName(type.Type) is ['[', var component, ..] ? component switch
        {
            'Z' => ArrayComponentKind.Boolean,
            'B' => ArrayComponentKind.Byte,
            'C' => ArrayComponentKind.Char,
            'S' => ArrayComponentKind.Short,
            'I' => ArrayComponentKind.Int,
            'J' => ArrayComponentKind.Long,
            'F' => ArrayComponentKind.Float,
            'D' => ArrayComponentKind.Double,
            _ => ArrayComponentKind.Reference,
        } : ArrayComponentKind.None;
    }

    /// <summary>
    /// Gets the type of a value that comes out of an array of objects or arrays. Out of null there comes nothing, so then it is null, too.
    /// </summary>
    /// <param name="type">The type of the array, or null.</param>
    /// <returns></returns>
    public VerificationType<TJvmType> GetLoadedComponentType(in VerificationType<TJvmType> type)
    {
        if (!type.IsObject)
            return type;

        var componentType = GetVerificationType(GetComponentType(type.Type));
        return type.IsUnchecked ? componentType.AsUnchecked() : componentType;
    }

    /// <summary>
    /// Gets the type of the components of an array.
    /// </summary>
    /// <param name="arrayType"></param>
    /// <returns></returns>
    public TJvmType GetComponentType(TJvmType arrayType)
    {
        if (!_context.IsUnloadable(arrayType))
            return _context.GetComponentType(arrayType);

        // [Lp.C; becomes p.C, and [[Lp.C; becomes [Lp.C;
        var name = _context.GetName(arrayType);
        return _context.CreateUnloadableType(name[1] == 'L' ? name.Substring(2, name.Length - 3) : name.Substring(1));
    }

    /// <summary>
    /// Gets the type of the arrays whose components are of a type.
    /// </summary>
    /// <param name="componentType"></param>
    /// <returns></returns>
    public TJvmType GetArrayType(TJvmType componentType) => _context.IsUnloadable(componentType)
        ? _context.CreateUnloadableType("[" + _context.GetDescriptor(componentType))
        : _context.MakeArrayType(componentType);

    /// <summary>
    /// Gets the primitive type of the components of an array.
    /// </summary>
    /// <param name="componentKind"></param>
    /// <returns></returns>
    public TJvmType GetPrimitiveType(ArrayComponentKind componentKind) => componentKind switch
    {
        ArrayComponentKind.Boolean => _context.TypeOfBoolean,
        ArrayComponentKind.Byte => _context.TypeOfByte,
        ArrayComponentKind.Char => _context.TypeOfChar,
        ArrayComponentKind.Short => _context.TypeOfShort,
        ArrayComponentKind.Int => _context.TypeOfInt,
        ArrayComponentKind.Long => _context.TypeOfLong,
        ArrayComponentKind.Float => _context.TypeOfFloat,
        ArrayComponentKind.Double => _context.TypeOfDouble,
        _ => throw new ArgumentOutOfRangeException(nameof(componentKind)),
    };

    #endregion

    /// <summary>
    /// Gets how an error message names a type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public string GetDisplayName(VerificationType<TJvmType> type) => type.Kind switch
    {
        JvmTypeKind.Top => "top",
        JvmTypeKind.Object => _context.GetName(type.Type),
        JvmTypeKind.UninitializedThis => "uninitializedThis",
        JvmTypeKind.ReturnAddress => "returnAddress",
        var kind => kind.ToString().ToLowerInvariant(),
    };

}
