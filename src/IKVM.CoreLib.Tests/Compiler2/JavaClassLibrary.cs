using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The Java classes that the methods in the tests can use. Each stands for a .NET class: one of those in <see cref="JavaClasses"/>, whose Java
/// name and members are found out by reflection, or one of the base class library.
/// </summary>
sealed class JavaClassLibrary : ITestJavaMembers
{

    const BindingFlags DeclaredMembers = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

    readonly ConcurrentDictionary<Type, TestJavaType> _javaTypes = new();
    readonly ConcurrentDictionary<TestJavaType, Type> _clrTypes = new();
    readonly ConcurrentDictionary<TestJavaType, TestJavaMember[]> _members = new();
    readonly ConcurrentDictionary<TestJavaMember, MemberInfo> _clrMembers = new();

    /// <summary>
    /// Gets the only instance.
    /// </summary>
    public static JavaClassLibrary Instance { get; } = new();

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    JavaClassLibrary()
    {
        Add(TestTypes.PrimitiveVoid, typeof(void));
        Add(TestTypes.PrimitiveBoolean, typeof(bool));
        Add(TestTypes.PrimitiveByte, typeof(byte));
        Add(TestTypes.PrimitiveChar, typeof(char));
        Add(TestTypes.PrimitiveShort, typeof(short));
        Add(TestTypes.PrimitiveInt, typeof(int));
        Add(TestTypes.PrimitiveLong, typeof(long));
        Add(TestTypes.PrimitiveFloat, typeof(float));
        Add(TestTypes.PrimitiveDouble, typeof(double));
        Add(TestTypes.String, typeof(string));
        Add(TestTypes.Class, typeof(Type));
        Add(TestTypes.MethodHandle, typeof(Delegate));
        Add(TestTypes.MethodType, typeof(MethodType));
        Add(TestTypes.Integer, typeof(Integer));
        Add(TestTypes.Throwable, typeof(Exception));
        Add(TestTypes.Exception, typeof(JavaException));
        Add(TestTypes.RuntimeException, typeof(JavaRuntimeException));
        Add(TestTypes.Error, typeof(JavaError));
        Add(TestTypes.Object, typeof(object));

        AddMembers(TestTypes.Object,
            (typeof(object).GetConstructor([])!, "<init>"),
            (typeof(object).GetMethod(nameof(GetHashCode))!, "hashCode"),
            (typeof(object).GetMethod(nameof(ToString))!, "toString"),
            (typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.getClass))!, "getClass"),
            (typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.clone))!, "clone"));

        AddMembers(TestTypes.String, (typeof(string).GetProperty(nameof(string.Length))!.GetGetMethod()!, "length"));
        AddMembers(TestTypes.Class, (typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.desiredAssertionStatus))!, "desiredAssertionStatus"));

        AddMembers(TestTypes.Throwable,
            (typeof(Exception).GetConstructor([])!, "<init>"),
            (typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.cloneException))!, "clone"),
            (typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.fillInStackTrace))!, "fillInStackTrace"),
            (typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.initCause))!, "initCause"));

        foreach (var (type, clrType) in new[] { (TestTypes.Exception, typeof(JavaException)), (TestTypes.RuntimeException, typeof(JavaRuntimeException)), (TestTypes.Error, typeof(JavaError)) })
            AddMembers(type, (clrType.GetConstructor([])!, "<init>"));

        Classes = typeof(Subject).Assembly.GetTypes().Where(i => i.Namespace == typeof(Subject).Namespace && !typeof(Attribute).IsAssignableFrom(i)).Select(GetJavaType).ToArray();

        AddMembers(GetJavaType(typeof(Named)),
            (typeof(Named).GetMethod(nameof(Named.name))!, "name"),
            (typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.secret))!, "secret"));
    }

    /// <summary>
    /// Gets the classes that can be loaded by name, without those of the JDK.
    /// </summary>
    public TestJavaType[] Classes { get; }

    /// <summary>
    /// Gets the Java type that a .NET type stands for.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public TestJavaType GetJavaType(Type type)
    {
        if (type.IsArray)
            return GetJavaType(type.GetElementType()!).MakeArrayType();

        return _javaTypes.TryGetValue(type, out var known) ? known : Add(CreateJavaType(type), type);
    }

    /// <summary>
    /// Gets the .NET type that stands for a Java type. That of a class that can't be loaded is <see cref="object"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public Type GetClrType(TestJavaType type)
    {
        if (type.IsUnloadable)
            return typeof(object);

        return type.ElementType != null ? GetClrType(type.ElementType).MakeArrayType() : _clrTypes[type];
    }

    /// <summary>
    /// Gets the .NET field or method that stands for a member. An instance method may be a static one that gets the object as its first
    /// argument.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    public MemberInfo GetClrMember(TestJavaMember member) => _clrMembers[member];

    /// <inheritdoc />
    public TestJavaField? GetField(TestJavaType type, string name, string signature)
    {
        for (TestJavaType? t = type; t != null; t = t.BaseType)
            if (GetMembers(t).OfType<TestJavaField>().FirstOrDefault(i => i.Name == name && i.Signature == signature) is { } field)
                return field;

        return null;
    }

    /// <inheritdoc />
    public TestJavaMethod? GetMethod(TestJavaType type, string name, string signature, bool inherit)
    {
        if (GetMembers(type).OfType<TestJavaMethod>().FirstOrDefault(i => i.Name == name && i.Signature == signature) is { } method)
            return method;

        if (!inherit || name == "<init>")
            return null;

        foreach (var baseType in type.Interfaces.Append(type.BaseType ?? (type == TestTypes.Object ? null : TestTypes.Object)))
            if (baseType != null && GetMethod(baseType, name, signature, inherit: true) is { } inherited)
                return inherited;

        return null;
    }

    /// <summary>
    /// Creates a method that a class gets while it is compiled.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <param name="parameterTypes"></param>
    /// <param name="returnType"></param>
    /// <param name="clrMethod"></param>
    /// <returns></returns>
    public TestJavaMethod CreateMethod(TestJavaType type, string name, string signature, TestJavaType[] parameterTypes, TestJavaType returnType, MethodBase clrMethod)
    {
        var method = new TestJavaMethod(type, ClassFileAccessFlags.Public, name, signature, parameterTypes, returnType);
        _clrMembers[method] = clrMethod;
        return method;
    }

    #region Reflection

    /// <summary>
    /// Adds a type.
    /// </summary>
    /// <param name="javaType"></param>
    /// <param name="clrType"></param>
    /// <returns>The type, or the one that another thread has added before.</returns>
    TestJavaType Add(TestJavaType javaType, Type clrType)
    {
        var added = _javaTypes.GetOrAdd(clrType, javaType);
        _clrTypes.TryAdd(added, clrType);
        return added;
    }

    /// <summary>
    /// Creates the Java type for a class in <see cref="JavaClasses"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TestJavaType CreateJavaType(Type type)
    {
        if (type == typeof(CharSequence))
            return TestTypes.CharSequence;

        // reflection also returns the interfaces that only the superclass implements
        var interfaces = type.GetInterfaces().Except(type.BaseType?.GetInterfaces() ?? []).Select(GetJavaType).ToArray();
        return new TestJavaType(type.GetCustomAttribute<JavaNameAttribute>()?.Name ?? type.Name, type.IsInterface ? null : GetJavaType(type.IsValueType ? typeof(object) : type.BaseType!), interfaces, isInterface: type.IsInterface, isValueType: type.IsValueType)
        {
            AccessFlags = GetAccess(type) | (type.IsAbstract && !type.IsSealed ? ClassFileAccessFlags.Abstract : 0) | (type.IsInterface ? ClassFileAccessFlags.Interface : 0) | (type.IsSealed && !type.IsAbstract ? ClassFileAccessFlags.Final : 0),
        };
    }

    /// <summary>
    /// Gets the access flags that a class or a member has because of its attribute.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    static ClassFileAccessFlags GetAccess(MemberInfo member)
    {
        var flags = member.GetCustomAttribute<JavaFlagsAttribute>()?.Flags ?? ClassFileAccessFlags.Public;
        return flags == ClassFileAccessFlags.Final ? flags | ClassFileAccessFlags.Public : flags;
    }

    /// <summary>
    /// Gets the members that a type declares itself.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TestJavaMember[] GetMembers(TestJavaType type)
    {
        if (type.IsUnloadable || type.ElementType != null)
            return [];

        // an array of a core type has no entry
        return _members.GetOrAdd(type, i => _clrTypes.TryGetValue(i, out var clrType) && clrType.Namespace == typeof(Subject).Namespace ? CreateMembers(i, clrType).ToArray() : []);
    }

    /// <summary>
    /// Creates the members for those of a .NET type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="clrType"></param>
    /// <returns></returns>
    IEnumerable<TestJavaMember> CreateMembers(TestJavaType type, Type clrType)
    {
        foreach (var field in clrType.GetFields(DeclaredMembers))
            yield return Add(CreateField(type, field), field);

        foreach (var constructor in clrType.GetConstructors(DeclaredMembers & ~BindingFlags.Static))
            yield return Add(CreateMethod(type, constructor, "<init>"), constructor);

        foreach (var method in clrType.GetMethods(DeclaredMembers))
            yield return Add(CreateMethod(type, method, method.Name), method);
    }

    /// <summary>
    /// Adds members to a type whose .NET type isn't one of <see cref="JavaClasses"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="members">The .NET methods, and their names in Java.</param>
    void AddMembers(TestJavaType type, params (MethodBase Method, string Name)[] members) => _members[type] = members.Select(i => Add(CreateMethod(type, i.Method, i.Name), i.Method)).ToArray();

    /// <summary>
    /// Notes which .NET member stands for a member.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="clrMember"></param>
    /// <returns></returns>
    TestJavaMember Add(TestJavaMember member, MemberInfo clrMember)
    {
        _clrMembers[member] = clrMember;
        return member;
    }

    /// <summary>
    /// Creates the field for one of .NET.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="field"></param>
    /// <returns></returns>
    TestJavaField CreateField(TestJavaType type, FieldInfo field)
    {
        var isVolatile = field.GetRequiredCustomModifiers().Contains(typeof(IsVolatile));
        var flags = GetAccess(field) | (field.IsStatic ? ClassFileAccessFlags.Static : 0) | (isVolatile ? ClassFileAccessFlags.Volatile : 0);
        var fieldType = GetJavaType(field.FieldType);
        return new TestJavaField(type, flags, field.Name, fieldType.SignatureName, fieldType);
    }

    /// <summary>
    /// Gets whether a parameter doesn't exist in Java, because it gets what identifies the caller.
    /// </summary>
    /// <param name="parameter"></param>
    /// <returns></returns>
    public static bool IsCallerID(ParameterInfo parameter) => parameter.Name == "callerID";

    /// <summary>
    /// Creates the method for one of .NET.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="method"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    TestJavaMethod CreateMethod(TestJavaType type, MethodBase method, string name)
    {
        // a static method can stand for an instance method
        var hasReceiver = method.IsStatic && method.DeclaringType == typeof(RuntimeMethods);
        var parameterTypes = method.GetParameters().Skip(hasReceiver ? 1 : 0).Where(i => !IsCallerID(i)).Select(i => GetJavaType(i.ParameterType)).ToArray();
        var returnType = method is MethodInfo { ReturnType: var clrReturnType } ? GetJavaType(clrReturnType) : TestTypes.PrimitiveVoid;
        var hasVarArgs = method.GetParameters().Any(i => i.IsDefined(typeof(ParamArrayAttribute)));
        var flags = GetAccess(method) | (method.IsStatic && !hasReceiver ? ClassFileAccessFlags.Static : 0) | (method.IsAbstract ? ClassFileAccessFlags.Abstract : 0) | (hasVarArgs ? ClassFileAccessFlags.VarArgs : 0);
        return new TestJavaMethod(type, flags, name, "(" + string.Concat(parameterTypes.Select(i => i.SignatureName)) + ")" + returnType.SignatureName, parameterTypes, returnType);
    }

    #endregion

}
