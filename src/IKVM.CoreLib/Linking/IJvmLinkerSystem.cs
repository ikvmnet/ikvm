using System.Diagnostics.CodeAnalysis;

using IKVM.CoreLib.Diagnostics;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Linking;

/// <summary>
/// What linking asks of the JVM: the members that class files, their constant pools, fields and methods call to resolve the
/// types, fields and methods they refer to. The type, member, field and method representations are opaque handles; every
/// operation goes through this interface.
/// </summary>
/// <remarks>
/// <para>
/// The verifier and the compiler have such an interface too. Each lists the members that its subsystem calls, and a
/// member in more than one of them is declared identically, so that one struct can implement them all. A class that
/// handles another subsystem's types has a type parameter for the system of that one too.
/// </para>
/// <para>
/// Implement it with a struct, and constrain the type parameter to <c>struct</c>: the calls are then bound statically and
/// can be inlined.
/// </para>
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmMember">The common representation of JVM fields and methods.</typeparam>
/// <typeparam name="TJvmField">The representation of a JVM field.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
internal interface IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
    where TJvmType : notnull
    where TJvmMember : class
    where TJvmField : class, TJvmMember
    where TJvmMethod : class, TJvmMember
{

    /// <summary>
    /// Returns whether this type system belongs to the importer.
    /// </summary>
    /// <remarks>
    /// This is non-optimal, and the required options should be more explicitly specified.
    /// </remarks>
    bool IsImporter { get; }

    /// <summary>
    /// Gets the diagnostics handler for this type system.
    /// </summary>
    IDiagnosticHandler Diagnostics { get; }

    /// <summary>
    /// Gets whether the type system allows non-virtual calls.
    /// </summary>
    bool AllowNonVirtualCalls { get; }

    /// <summary>
    /// Gets the type for 'java.lang.Object'.
    /// </summary>
    TJvmType TypeOfJavaLangObject { get; }

    /// <summary>
    /// Gets the 'null' verifier type.
    /// </summary>
    TJvmType TypeOfVerifierNull { get; }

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
    /// Gets the name of the type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    string GetName(TJvmType type);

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
    /// Gets the modifiers of the type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    ClassFileAccessFlags GetAccessFlags(TJvmType type);

    /// <summary>
    /// Gets the base type of the type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType? GetBaseType(TJvmType type);

    /// <summary>
    /// Returns <c>true</c> if <paramref name="type"/> is a sub type of <paramref name="baseType"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="baseType"></param>
    /// <returns></returns>
    bool IsSubTypeOf(TJvmType type, TJvmType baseType);

    /// <summary>
    /// Returns <c>true</c> if <paramref name="type"/> is permitted to access the package of <paramref name="target"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool CheckPackageAccess(TJvmType type, TJvmType target);

    /// <summary>
    /// Gets the field of the type with the given name and signature.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <returns></returns>
    TJvmField? GetField(TJvmType type, string name, string signature);

    /// <summary>
    /// Gets the method of the type with the given name and signature. Optionally specifies whether inherited methods should be included in the search.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <param name="inherit"></param>
    /// <returns></returns>
    TJvmMethod? GetMethod(TJvmType type, string name, string signature, bool inherit);

    /// <summary>
    /// Gets the method with the given name and signature that the interface <paramref name="type"/> declares, or inherits
    /// from an interface it extends.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <returns></returns>
    TJvmMethod? GetInterfaceMethod(TJvmType type, string name, string signature);

    /// <summary>
    /// Gets the type that declares the member. Linking asks neither this nor what follows up to <see cref="GetReturnType"/>: these are for the
    /// verifier.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    TJvmType GetDeclaringType(TJvmMember member);

    /// <summary>
    /// Gets whether the member is static.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    bool IsStatic(TJvmMember member);

    /// <summary>
    /// Gets whether the member is protected.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    bool IsProtected(TJvmMember member);

    /// <summary>
    /// Gets whether code of <paramref name="caller"/> can access the member.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="referencedType">The type that the constant names. The member may come from one of its base types.</param>
    /// <param name="caller"></param>
    /// <param name="instance">The type of the object whose member is accessed, which matters if the member is protected.</param>
    /// <returns></returns>
    bool IsAccessibleFrom(TJvmMember member, TJvmType referencedType, TJvmType caller, TJvmType instance);

    /// <summary>
    /// Gets the type of the field. The verifier asks this about a field that a constant was linked to; linking itself does
    /// not.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    TJvmType GetFieldType(TJvmField field);

    /// <summary>
    /// Gets the parameter types of the method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TJvmType[] GetParameters(TJvmMethod method);

    /// <summary>
    /// Gets the return type of the method. The verifier asks this about a method that a constant was linked to; linking
    /// itself does not.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TJvmType GetReturnType(TJvmMethod method);

    /// <summary>
    /// Loads a type by name, using <paramref name="context"/> as the loading context.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="name"></param>
    /// <param name="mode"></param>
    /// <returns></returns>
    TJvmType LoadType(TJvmType context, string name, LoadMode mode);

    /// <summary>
    /// Gets the type described by a field signature, using <paramref name="context"/> as the loading context.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="signature"></param>
    /// <param name="mode"></param>
    /// <returns></returns>
    TJvmType GetFieldTypeFromSignature(TJvmType context, string signature, LoadMode mode);

    /// <summary>
    /// Gets the argument types described by a method descriptor, using <paramref name="context"/> as the loading context.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="descriptor"></param>
    /// <param name="mode"></param>
    /// <returns></returns>
    TJvmType[] GetArgTypeListFromSignature(TJvmType context, string descriptor, LoadMode mode);

    /// <summary>
    /// Gets the return type described by a method descriptor, using <paramref name="context"/> as the loading context.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="descriptor"></param>
    /// <param name="mode"></param>
    /// <returns></returns>
    TJvmType GetReturnTypeFromSignature(TJvmType context, string descriptor, LoadMode mode);

    /// <summary>
    /// Ensures the field is linked, linking it with the specified mode if it is not already. Has no effect on a field
    /// that is already linked.
    /// </summary>
    /// <param name="field"></param>
    /// <param name="mode"></param>
    void EnsureLinked(TJvmField field, LoadMode mode);

    /// <summary>
    /// Ensures the method is linked, linking it with the specified mode if it is not already. Has no effect on a method
    /// that is already linked.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="mode"></param>
    void EnsureLinked(TJvmMethod method, LoadMode mode);

}
