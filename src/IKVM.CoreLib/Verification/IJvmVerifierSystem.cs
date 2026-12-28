using System.Diagnostics.CodeAnalysis;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Verification;

/// <summary>
/// What the verifier asks of the JVM: the members that the method verifier and the verification state it computes call.
/// They are all about types, whose representation is an opaque handle. What the verifier wants to know about a linked field
/// or method, it asks the linker's system of the class file.
/// </summary>
/// <remarks>
/// See <see cref="IJvmLinkerSystem{TJvmType, TJvmMember, TJvmField, TJvmMethod}"/> for how these interfaces relate and
/// how to implement one.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
internal interface IJvmVerifierSystem<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// Returns whether this type system belongs to the importer.
    /// </summary>
    /// <remarks>
    /// This is non-optimal, and the required options should be more explicitly specified.
    /// </remarks>
    bool IsImporter { get; }

    /// <summary>
    /// Gets the type for 'java.lang.Object'.
    /// </summary>
    TJvmType TypeOfJavaLangObject { get; }

    /// <summary>
    /// Gets the type for 'java.lang.Throwable'.
    /// </summary>
    TJvmType TypeOfJavaLangThrowable { get; }

    /// <summary>
    /// Gets the type for 'java.lang.String'.
    /// </summary>
    TJvmType TypeOfJavaLangString { get; }

    /// <summary>
    /// Gets the type for 'java.lang.Class'.
    /// </summary>
    TJvmType TypeOfJavaLangClass { get; }

    /// <summary>
    /// Gets the type for 'java.lang.invoke.MethodHandle'.
    /// </summary>
    TJvmType TypeOfJavaLangInvokeMethodHandle { get; }

    /// <summary>
    /// Gets the type for 'java.lang.invoke.MethodType'.
    /// </summary>
    TJvmType TypeOfJavaLangInvokeMethodType { get; }

    /// <summary>
    /// Gets the type for 'void'.
    /// </summary>
    TJvmType TypeOfVoid { get; }

    /// <summary>
    /// Gets the type for 'boolean'.
    /// </summary>
    TJvmType TypeOfBoolean { get; }

    /// <summary>
    /// Gets the type for 'byte'.
    /// </summary>
    TJvmType TypeOfByte { get; }

    /// <summary>
    /// Gets the type for 'char'.
    /// </summary>
    TJvmType TypeOfChar { get; }

    /// <summary>
    /// Gets the type for 'short'.
    /// </summary>
    TJvmType TypeOfShort { get; }

    /// <summary>
    /// Gets the type for 'int'.
    /// </summary>
    TJvmType TypeOfInt { get; }

    /// <summary>
    /// Gets the type for 'long'.
    /// </summary>
    TJvmType TypeOfLong { get; }

    /// <summary>
    /// Gets the type for 'float'.
    /// </summary>
    TJvmType TypeOfFloat { get; }

    /// <summary>
    /// Gets the type for 'double'.
    /// </summary>
    TJvmType TypeOfDouble { get; }

    /// <summary>
    /// Gets the 'null' verifier type.
    /// </summary>
    TJvmType TypeOfVerifierNull { get; }

    /// <summary>
    /// Gets the unloadable type the verifier uses for the result of merging types of which at least one is unloadable.
    /// </summary>
    TJvmType TypeOfVerifierUnloadable { get; }

    /// <summary>
    /// Gets the type of 'this' in a constructor that has not called another constructor yet.
    /// </summary>
    TJvmType TypeOfVerifierUninitializedThis { get; }

    /// <summary>
    /// Gets the type of an object that an instruction 'new' has created, and on which no constructor has been called yet. It is the same
    /// each time for the same instruction.
    /// </summary>
    /// <param name="instruction">The index of the instruction.</param>
    /// <returns></returns>
    TJvmType GetVerifierUninitializedType(int instruction);

    /// <summary>
    /// Gets the type of a return address, which 'jsr' pushes for 'ret'. It is the same each time for the same instruction.
    /// </summary>
    /// <param name="instruction">The index of the instruction that 'ret' goes on with.</param>
    /// <returns></returns>
    TJvmType GetVerifierReturnAddressType(int instruction);

    /// <summary>
    /// Gets the instruction that a type from <see cref="GetVerifierUninitializedType"/> or <see cref="GetVerifierReturnAddressType"/> was made
    /// for.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    int GetVerifierInstruction(TJvmType type);

    /// <summary>
    /// Gets the type of a value that is only said to be of <paramref name="type"/>: the JVM lets every object be used where an interface is
    /// expected, and a class that could not be loaded can not be compared with another one. It is the same each time for the same type. Only
    /// <see cref="IsNil"/>, <see cref="IsSameType"/>, <see cref="GetKind"/> and the members with 'Verifier' in their names are called for it.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType GetVerifierUncheckedType(TJvmType type);

    /// <summary>
    /// Gets whether a type comes from <see cref="GetVerifierUncheckedType"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsVerifierUncheckedType(TJvmType type);

    /// <summary>
    /// Gets the type that <see cref="GetVerifierUncheckedType"/> was called with, or <paramref name="type"/> itself if it does not come from
    /// there.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType GetVerifierCheckedType(TJvmType type);

    /// <summary>
    /// Creates an unloadable type with the given name.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    TJvmType CreateUnloadableType(string name);

    /// <summary>
    /// Gets whether there is no type, because the value is the default of <typeparamref name="TJvmType"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsNil([NotNullWhen(false)] TJvmType? type);

    /// <summary>
    /// Gets whether two types are the same, which is also the case if both are nil. Unloadable types with the same name need not be the
    /// same.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="other"></param>
    /// <returns></returns>
    bool IsSameType(TJvmType? type, TJvmType? other);

    /// <summary>
    /// Gets what kind of type the type is.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    JvmTypeKind GetKind(TJvmType? type);

    /// <summary>
    /// Gets the name of the type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    string GetName(TJvmType type);

    /// <summary>
    /// Gets the name of the type as it appears in a field descriptor, such as 'I' or 'Ljava/lang/String;' with dots in place of slashes.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    string GetSignatureName(TJvmType type);

    /// <summary>
    /// Gets whether or not the type is unloadable.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsUnloadable(TJvmType type);

    /// <summary>
    /// Gets whether or not the type is an interface.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsInterface(TJvmType type);

    /// <summary>
    /// Gets whether or not the type is a primitive type, including 'void'.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsPrimitive(TJvmType type);

    /// <summary>
    /// Gets whether or not the type is a .NET value type that is neither a Java primitive type nor a ghost interface, an
    /// interface such as 'java.lang.CharSequence' that is compiled to a value type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsNonPrimitiveValueType(TJvmType type);

    /// <summary>
    /// Gets whether or not the type is an interface, or an array whose innermost element type is an interface.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsInterfaceOrInterfaceArray(TJvmType type);

    /// <summary>
    /// Gets the number of dimensions of the type if it is an array, or zero.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    int GetArrayRank(TJvmType type);

    /// <summary>
    /// Gets the element type of an array type, which the JVM specification calls its component type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType GetElementType(TJvmType type);

    /// <summary>
    /// Gets the array type with the given number of dimensions whose element type is <paramref name="type"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="rank"></param>
    /// <returns></returns>
    TJvmType MakeArrayType(TJvmType type, int rank);

    /// <summary>
    /// Gets whether <paramref name="type"/> is accessible from <paramref name="other"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="other"></param>
    /// <returns></returns>
    bool IsAccessibleFrom(TJvmType type, TJvmType other);

    /// <summary>
    /// Gets the type to use in place of <paramref name="type"/>, which is not public, where it is not accessible: its nearest public base
    /// type, or 'java.lang.Object' for an interface.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType GetPublicBaseType(TJvmType type);

    /// <summary>
    /// Gets the base type of the type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType? GetBaseType(TJvmType type);

    /// <summary>
    /// Gets the interfaces the type directly implements.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType[] GetInterfaces(TJvmType type);

    /// <summary>
    /// Returns <c>true</c> if <paramref name="type"/> is a sub type of <paramref name="baseType"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="baseType"></param>
    /// <returns></returns>
    bool IsSubTypeOf(TJvmType type, TJvmType baseType);

    /// <summary>
    /// Returns <c>true</c> if <paramref name="type"/> implements the interface <paramref name="interfaceType"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="interfaceType"></param>
    /// <returns></returns>
    bool ImplementsInterface(TJvmType type, TJvmType interfaceType);

    /// <summary>
    /// Returns <c>true</c> if a value of <paramref name="type"/> can be assigned to <paramref name="target"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsAssignableTo(TJvmType type, TJvmType target);

    /// <summary>
    /// Returns <c>true</c> if one of the base types of <paramref name="type"/> is unloadable.
    /// </summary>
    /// <remarks>
    /// The importer reports the missing type as a diagnostic.
    /// </remarks>
    /// <param name="type"></param>
    /// <returns></returns>
    bool HasUnloadableBaseType(TJvmType type);

}
