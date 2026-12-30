using System;
using System.Diagnostics.CodeAnalysis;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// What <see cref="MethodWriter{TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal}"/>
/// asks: about the method, about the constants that its code names, about Java types, fields and methods, and which types and methods of .NET stand
/// for them.
/// </summary>
/// <remarks>
/// <para>
/// The writer writes the code itself. Only what is special about a type, a field or a method is written by the context, into the same generator.
/// </para>
/// <para>
/// A value on the evaluation stack has the stack type of its Java type (<see cref="TypeAsLocalOrStackType"/>), except on its way to or from a field
/// or a method, where it has the signature type (<see cref="TypeAsSignatureType"/>). The object of a method that a value type or a ghost interface
/// declares is the address of the value.
/// </para>
/// <para>
/// The values of a class that can't be loaded are plain objects. Members that need the class itself must not be called for it, such as
/// <see cref="GetClrType"/>, <see cref="IsRemapped"/> and <see cref="EmitCheckcast"/>.
/// </para>
/// <para>
/// See <see cref="IBytecodeDecoderContext{TJvmClassMethod}"/> for how to implement a context.
/// </para>
/// </remarks>
/// <typeparam name="TCilGenerator">What the CIL is written to.</typeparam>
/// <typeparam name="TJvmClassMethod">The representation of a method of the class that is being compiled.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmField">The representation of a field that the code accesses.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a method that the code calls.</typeparam>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
interface IMethodWriterContext<TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod> : IVerificationTypeSystemContext<TJvmType>
    where TCilGenerator : notnull
    where TJvmClassMethod : notnull
    where TJvmType : notnull
    where TJvmField : notnull
    where TJvmMethod : notnull
    where TClrType : notnull
    where TClrField : notnull
    where TClrMethod : notnull
{

    #region Settings

    /// <summary>
    /// Gets whether the code gets debugging symbols.
    /// </summary>
    bool EmitsSymbols { get; }

    /// <summary>
    /// Gets whether the code gets line numbers for stack traces.
    /// </summary>
    bool EmitsStackTraceInfo { get; }

    /// <summary>
    /// Gets whether classes that can't be loaded now are looked for again when the code is executed. Otherwise what needs one of them throws a
    /// NoClassDefFoundError.
    /// </summary>
    bool BindsDynamically { get; }

    /// <summary>
    /// Gets whether only an initializer may store into a final field. For a long time no JVM looked at that.
    /// </summary>
    bool ChecksFinalStores { get; }

    /// <summary>
    /// Gets whether the JIT computes with more precision than a float or a double has, so that every result has to be rounded (ECMA-335
    /// I.12.1.3). The one of .NET Framework does on 32-bit systems.
    /// </summary>
    bool UsesExtendedPrecision { get; }

    /// <summary>
    /// Gets whether the JIT makes a tail call of a call even if a nop, or a pop of the result, stands between the call and ret. The one of .NET
    /// Framework does on 64-bit systems.
    /// </summary>
    bool IgnoresNopBeforeReturn { get; }

    #endregion

    #region Class

    /// <summary>
    /// Gets the version of the class file. Since Java 8 other instructions can call the methods of an interface.
    /// </summary>
    ClassFormatVersion Version { get; }

    /// <summary>
    /// Gets the class that lends the current one its access rights. That is the host class if it comes from Unsafe.defineAnonymousClass, otherwise
    /// the class itself.
    /// </summary>
    TJvmType HostClass { get; }

    /// <summary>
    /// Gets whether the current class belongs to the package java.lang.invoke, so that it can use what that only has for itself.
    /// </summary>
    bool IsInJavaLangInvoke { get; }

    #endregion

    #region Method

    /// <summary>
    /// Gets whether a method is static.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsStatic(TJvmClassMethod method);

    /// <summary>
    /// Gets whether a method is a constructor.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsConstructor(TJvmClassMethod method);

    /// <summary>
    /// Gets whether a method is the static initializer of the class.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsStaticInitializer(TJvmClassMethod method);

    /// <summary>
    /// Gets whether a method is synchronized.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsSynchronized(TJvmClassMethod method);

    /// <summary>
    /// Gets whether a method is a compiled lambda form, which is a part of a method handle. It has the access rights of its caller, not those of its
    /// class.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsLambdaForm(TJvmClassMethod method);

    /// <summary>
    /// Gets the number of parameters of a method, without the object of an instance method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    int GetParameterCount(TJvmClassMethod method);

    /// <summary>
    /// Gets the type of a parameter of a method.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    TJvmType GetParameterType(TJvmClassMethod method, int index);

    /// <summary>
    /// Gets the type of the result of a method, which can be void.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TJvmType GetReturnType(TJvmClassMethod method);

    /// <summary>
    /// Gets the line numbers of the Java source. The table is empty if they aren't needed.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    LineNumberTable GetLineNumberTable(TJvmClassMethod method);

    #endregion

    #region Constants

    /// <summary>
    /// Gets whether Unsafe.defineAnonymousClass has put another object in the place of a string constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    bool IsLiveObject(StringConstantHandle constant);

    /// <summary>
    /// Gets the value of an int constant, or the bits of a float constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    int GetInt32Bits(ConstantHandle constant);

    /// <summary>
    /// Gets the value of a long constant, or the bits of a double constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    long GetInt64Bits(ConstantHandle constant);

    /// <summary>
    /// Gets the text of a string constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetString(StringConstantHandle constant);

    /// <summary>
    /// Gets the text of a CONSTANT_Utf8_info, such as the name of a variable of the source.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetUtf8(Utf8ConstantHandle constant);

    /// <summary>
    /// Gets the name of the field, method or call site that a constant names.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetConstantName(ConstantHandle constant);

    /// <summary>
    /// Gets the descriptor of the field, method, method type or call site that a constant names, with dots instead of slashes.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetConstantDescriptor(ConstantHandle constant);

    /// <summary>
    /// Gets the name of the class that the constant for a field or a method names, with dots instead of slashes.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetConstantClassName(RefConstantHandle constant);

    /// <summary>
    /// Gets the class, interface or array type that a constant names.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetClass(ClassConstantHandle constant);

    /// <summary>
    /// Gets the class, interface or array type that the constant for a field or a method names. That can be a subclass of the one that declares the field
    /// or the method.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetClass(RefConstantHandle constant);

    /// <summary>
    /// Gets the field that a constant names (JVMS 5.4.3.2).
    /// </summary>
    /// <param name="constant"></param>
    /// <returns>Nil if there is none, or if its class can't be loaded.</returns>
    TJvmField? GetField(FieldrefConstantHandle constant);

    /// <summary>
    /// Gets the type of the field that a constant names, as the current class sees it.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetFieldType(FieldrefConstantHandle constant);

    /// <summary>
    /// Gets the type of the value of a dynamic constant (JVMS 4.4.10).
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetDynamicConstantType(DynamicConstantHandle constant);

    /// <summary>
    /// Gets the method that a constant names (JVMS 5.4.3.3 and 5.4.3.4).
    /// </summary>
    /// <param name="constant"></param>
    /// <returns>Nil if there is none, or if its class can't be loaded.</returns>
    TJvmMethod? GetMethod(RefConstantHandle constant);

    /// <summary>
    /// Gets the method that invokespecial calls if it doesn't call a constructor. If the constant names a superclass, that is the method which the
    /// direct superclass has (ACC_SUPER in JVMS 4.1).
    /// </summary>
    /// <param name="constant"></param>
    /// <returns>Nil if there is none, or if its class can't be loaded.</returns>
    TJvmMethod? GetSpecialMethod(RefConstantHandle constant);

    /// <summary>
    /// Gets the number of parameters of the method, method type or call site that a constant names, without the object of an instance method.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    int GetParameterCount(ConstantHandle constant);

    /// <summary>
    /// Gets the type of a parameter of the method, method type or call site that a constant names, as the current class sees it.
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    TJvmType GetParameterType(ConstantHandle constant, int index);

    /// <summary>
    /// Gets the type of the result of the method, method type or call site that a constant names, as the current class sees it. It can be void.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetReturnType(ConstantHandle constant);

    /// <summary>
    /// Gets what the method handle that a constant names does (reference_kind in JVMS 4.4.8).
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    MethodHandleKind GetMethodHandleKind(MethodHandleConstantHandle constant);

    /// <summary>
    /// Gets the constant for the field or the method that a method handle works with (reference_index in JVMS 4.4.8).
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    RefConstantHandle GetMethodHandleReference(MethodHandleConstantHandle constant);

    /// <summary>
    /// Gets the constant for the method handle of the bootstrap method of a call site (JVMS 4.7.23).
    /// </summary>
    /// <param name="constant">The constant for the call site.</param>
    /// <returns></returns>
    MethodHandleConstantHandle GetBootstrapMethodHandle(InvokeDynamicConstantHandle constant);

    /// <summary>
    /// Gets how many constants the bootstrap method of a call site gets as arguments.
    /// </summary>
    /// <param name="constant">The constant for the call site.</param>
    /// <returns></returns>
    int GetBootstrapArgumentCount(InvokeDynamicConstantHandle constant);

    /// <summary>
    /// Gets one of the constants that the bootstrap method of a call site gets as arguments.
    /// </summary>
    /// <param name="constant">The constant for the call site.</param>
    /// <param name="index"></param>
    /// <returns></returns>
    ConstantHandle GetBootstrapArgument(InvokeDynamicConstantHandle constant, int index);

    #endregion

    #region Well-known types

    /// <summary>
    /// Gets the type java.lang.String.
    /// </summary>
    TJvmType TypeOfJavaLangString { get; }

    /// <summary>
    /// Gets the type java.lang.Class.
    /// </summary>
    TJvmType TypeOfJavaLangClass { get; }

    /// <summary>
    /// Gets the type java.lang.invoke.MethodHandle.
    /// </summary>
    TJvmType TypeOfJavaLangInvokeMethodHandle { get; }

    /// <summary>
    /// Gets the type java.lang.invoke.MethodType.
    /// </summary>
    TJvmType TypeOfJavaLangInvokeMethodType { get; }

    /// <summary>
    /// Gets System.Object as Java sees it, the type cli.System.Object.
    /// </summary>
    TJvmType TypeOfCliSystemObject { get; }

    /// <summary>
    /// Gets System.Exception as Java sees it, the type cli.System.Exception.
    /// </summary>
    TJvmType TypeOfCliSystemException { get; }

    /// <summary>
    /// Gets the type void.
    /// </summary>
    TJvmType TypeOfVoid { get; }

    /// <summary>
    /// Gets a class of the class library.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    TJvmType LoadClass(string name);

    #endregion

    #region Types

    /// <summary>
    /// Gets whether a class is final.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsFinal(TJvmType type);

    /// <summary>
    /// Gets whether no object can be created of a type, because it is an interface or an abstract class.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsAbstract(TJvmType type);

    /// <summary>
    /// Gets whether a type is an interface, or an array whose innermost element type is one.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsInterfaceOrInterfaceArray(TJvmType type);

    /// <summary>
    /// Gets whether a type is a ghost interface: an interface that a .NET type has for Java, although it doesn't implement it in .NET.
    /// java.lang.CharSequence is one, because Java's String is System.String.
    /// </summary>
    /// <remarks>
    /// .NET can't pass a System.String where such an interface is expected. So the interface is compiled to a value type with one field for the
    /// object (<see cref="GetGhostRefField"/>). Fields, parameters and results have this value type, the operand stack and arrays hold the plain
    /// object.
    /// </remarks>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsGhost(TJvmType type);

    /// <summary>
    /// Gets whether a type is an array of a ghost interface.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsGhostArray(TJvmType type);

    /// <summary>
    /// Gets whether a type is a Java class or interface that stands for an existing .NET type, such as java.lang.Throwable, or that .NET type as Java
    /// sees it, such as cli.System.Exception.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsRemapped(TJvmType type);

    /// <summary>
    /// Gets whether a type is a .NET type as Java sees it, such as cli.System.Exception.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsClrType(TJvmType type);

    /// <summary>
    /// Gets whether .NET can't catch the exceptions of a class itself, because an exception of .NET may stand for one of them.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsMapUnsafeException(TJvmType type);

    /// <summary>
    /// Gets a method of a class by its name, so that it can be called. The classes that its descriptor names can be loaded for that.
    /// </summary>
    /// <remarks>
    /// A class loader can execute Java code to load a class. So this is only for the classes of the class library and of .NET. For all others there is
    /// <see cref="FindDeclaringType"/>.
    /// </remarks>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="descriptor">The descriptor with dots instead of slashes.</param>
    /// <param name="inherit">Whether it can also be one of a superclass.</param>
    /// <returns>Nil if there is none.</returns>
    TJvmMethod? GetMethod(TJvmType type, string name, string descriptor, bool inherit);

    /// <summary>
    /// Finds the class from which the objects of a class have a method: the class itself or a superclass.
    /// </summary>
    /// <remarks>
    /// No class is loaded for the answer, not even one that the descriptor names. The class loader of <paramref name="type"/> could execute Java code
    /// for that, which may need the class that is being compiled.
    /// </remarks>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="descriptor">The descriptor with dots instead of slashes.</param>
    /// <returns>Nil if there is no such method.</returns>
    TJvmType? FindDeclaringType(TJvmType type, string name, string descriptor);

    #endregion

    #region .NET types of Java types

    /// <summary>
    /// Gets whether the .NET type of a class is in the same assembly as that of the current class. A class that isn't public is internal in .NET, so the
    /// code of the current class can use it then, in contrast to Java also from another package.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsInSameAssembly(TJvmType type);

    /// <summary>
    /// Gets the .NET type of a type itself.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType GetClrType(TJvmType type);

    /// <summary>
    /// Gets the .NET type for the values of a type in signatures.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType TypeAsSignatureType(TJvmType type);

    /// <summary>
    /// Gets the .NET type for the values of a type in local variables and on the evaluation stack.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType TypeAsLocalOrStackType(TJvmType type);

    /// <summary>
    /// Gets the .NET type for the components of an array, or the one of an array type itself. A ghost interface and a class that can't be loaded are
    /// System.Object there.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType TypeAsArrayType(TJvmType type);

    /// <summary>
    /// Gets the .NET type that the subclasses of a class have as their base type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType TypeAsBaseType(TJvmType type);

    /// <summary>
    /// Gets the .NET type with which the exceptions of a class are caught.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType TypeAsExceptionType(TJvmType type);

    /// <summary>
    /// Gets the field with the object in the value type of a ghost interface.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrField GetGhostRefField(TJvmType type);

    /// <summary>
    /// Gets a delegate type through which a method handle is called.
    /// </summary>
    /// <param name="parameterTypes"></param>
    /// <param name="returnType"></param>
    /// <returns></returns>
    TClrType GetDelegateType(ReadOnlySpan<TJvmType> parameterTypes, TJvmType returnType);

    /// <summary>
    /// Gets the delegate type that stands for the method type of a call site, where the runtime creates a java.lang.invoke.MethodType from it.
    /// </summary>
    /// <param name="constant">The constant for the call site.</param>
    /// <returns></returns>
    TClrType GetMethodTypeDelegate(InvokeDynamicConstantHandle constant);

    #endregion

    #region Code for Java types

    /// <summary>
    /// Writes the conversion of a value from the stack type of its type to the signature type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitConvStackTypeToSignatureType(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes the conversion of a value from the signature type of its type to the stack type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitConvSignatureTypeToStackType(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes checkcast.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitCheckcast(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes a cast that throws an IncompatibleClassChangeError if the object isn't of the type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitAssertType(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes instanceof.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitInstanceOf(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes the boxing of a value of a value type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitBox(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes the unboxing of a value of a value type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitUnbox(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes the load of the java.lang.Class of a type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitClassLiteral(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes the load of the java.lang.Class of a type that can't be loaded now. It is looked for when the code is executed.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    /// <param name="isLambdaForm">Whether the code belongs to a compiled lambda form.</param>
    void EmitDynamicClassLiteral(TJvmType type, TCilGenerator il, bool isLambdaForm);

    /// <summary>
    /// Writes the call that runs the static initializer of a class, if there is one that .NET doesn't run itself.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="il"></param>
    void EmitRunClassConstructor(TJvmType type, TCilGenerator il);

    /// <summary>
    /// Writes the throw of a new exception.
    /// </summary>
    /// <param name="type">The class of the exception.</param>
    /// <param name="il"></param>
    /// <param name="message">The argument of its constructor, or <c>null</c> to call the one without arguments.</param>
    void EmitThrow(TJvmType type, TCilGenerator il, string? message);

    #endregion

    #region Fields

    /// <summary>
    /// Gets whether there is no field, because the value is the default of <typeparamref name="TJvmField"/>.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    bool IsNil([NotNullWhen(false)] TJvmField? field);

    /// <summary>
    /// Gets the name of a field.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    string GetName(TJvmField field);

    /// <summary>
    /// Gets the class that declares a field.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    TJvmType GetDeclaringType(TJvmField field);

    /// <summary>
    /// Gets the type of a field, as the class that declares it sees it.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    TJvmType GetFieldType(TJvmField field);

    /// <summary>
    /// Gets whether a field is static.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    bool IsStatic(TJvmField field);

    /// <summary>
    /// Gets whether a field is protected.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    bool IsProtected(TJvmField field);

    /// <summary>
    /// Gets whether a field is final.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    bool IsFinal(TJvmField field);

    /// <summary>
    /// Gets whether the code of a class can access a field (JVMS 5.4.4).
    /// </summary>
    /// <remarks>
    /// This includes a protected field of a superclass in another package, which the class can only use with its own objects. For the current class,
    /// the analyzer makes sure of that. For the host class, the runtime does it when the code is executed.
    /// </remarks>
    /// <param name="field"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <param name="caller"></param>
    /// <returns></returns>
    bool IsAccessibleFrom(TJvmField field, TJvmType referencedType, TJvmType caller);

    /// <summary>
    /// Gets how .NET loads and stores a field, which <see cref="EmitGet"/> and <see cref="EmitSet"/> write.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    FieldAccessKind GetFieldAccessKind(TJvmField field);

    /// <summary>
    /// Writes the load of a field.
    /// </summary>
    /// <param name="field"></param>
    /// <param name="il"></param>
    void EmitGet(TJvmField field, TCilGenerator il);

    /// <summary>
    /// Writes the store into a field.
    /// </summary>
    /// <param name="field"></param>
    /// <param name="il"></param>
    void EmitSet(TJvmField field, TCilGenerator il);

    /// <summary>
    /// Writes the store into a field, without the memory barrier after the one into a <see cref="FieldAccessKind.VolatileInstruction"/>.
    /// </summary>
    /// <param name="field"></param>
    /// <param name="il"></param>
    void EmitSetWithoutBarrier(TJvmField field, TCilGenerator il);

    #endregion

    #region Methods

    /// <summary>
    /// Gets whether there is no method, because the value is the default of <typeparamref name="TJvmMethod"/>.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsNil([NotNullWhen(false)] TJvmMethod? method);

    /// <summary>
    /// Gets the name of a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    string GetName(TJvmMethod method);

    /// <summary>
    /// Gets the descriptor of a method with dots instead of slashes.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    string GetDescriptor(TJvmMethod method);

    /// <summary>
    /// Gets the class that declares a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TJvmType GetDeclaringType(TJvmMethod method);

    /// <summary>
    /// Gets the number of parameters of a method, without the object of an instance method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    int GetParameterCount(TJvmMethod method);

    /// <summary>
    /// Gets the type of a parameter of a method, as the class that declares the method sees it.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    TJvmType GetParameterType(TJvmMethod method, int index);

    /// <summary>
    /// Gets the type of the result of a method, as the class that declares the method sees it. It can be void.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TJvmType GetReturnType(TJvmMethod method);

    /// <summary>
    /// Gets whether a method is static.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsStatic(TJvmMethod method);

    /// <summary>
    /// Gets whether a method is private.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsPrivate(TJvmMethod method);

    /// <summary>
    /// Gets whether a method is protected.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsProtected(TJvmMethod method);

    /// <summary>
    /// Gets whether a method has no code, so that invokespecial can't call it.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsAbstract(TJvmMethod method);

    /// <summary>
    /// Gets whether a method is a constructor.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsConstructor(TJvmMethod method);

    /// <summary>
    /// Gets whether a method is declared with a variable number of arguments. The last parameter is an array for them then.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsVarArgs(TJvmMethod method);

    /// <summary>
    /// Gets whether a method is the protected finalize or clone of java.lang.Object or java.lang.Throwable. The classes of .NET that these two stand
    /// for have their own.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsFinalizeOrClone(TJvmMethod method);

    /// <summary>
    /// Gets whether .NET can't call a method directly, so that it is looked for when the code is executed.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsDynamicOnly(TJvmMethod method);

    /// <summary>
    /// Gets whether a method has one more parameter in .NET, which says which class has called it.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool HasCallerID(TJvmMethod method);

    /// <summary>
    /// Gets whether the code of a class can call a method (JVMS 5.4.4).
    /// </summary>
    /// <remarks>
    /// This includes a protected method of a superclass in another package, which the class can only call on its own objects. For the current class,
    /// the analyzer makes sure of that. For the host class, the runtime does it when the code is executed.
    /// </remarks>
    /// <param name="method"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <param name="caller"></param>
    /// <returns></returns>
    bool IsAccessibleFrom(TJvmMethod method, TJvmType referencedType, TJvmType caller);

    /// <summary>
    /// Gets whether the current class can only call a method on its own objects, because a superclass in another package declares it as protected
    /// (JVMS 4.10.1.8).
    /// </summary>
    /// <param name="method"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <returns></returns>
    bool IsProtectedInOtherPackage(TJvmMethod method, TJvmType referencedType);

    /// <summary>
    /// Finds out whether the current class means the same types with the names in the descriptor of a method as the class that declares it (JVMS
    /// 5.3.4). If it doesn't, the JVM throws a LinkageError.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="constant">The constant that names the method.</param>
    /// <returns>The message of the error, or <c>null</c> if they mean the same.</returns>
    string? FindLoaderConstraintViolation(TJvmMethod method, RefConstantHandle constant);

    /// <summary>
    /// Writes a call that throws no exception by itself if the object is null.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="il"></param>
    void EmitCall(TJvmMethod method, TCilGenerator il);

    /// <summary>
    /// Writes a virtual call, or one that at least throws an exception if the object is null.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="il"></param>
    void EmitCallvirt(TJvmMethod method, TCilGenerator il);

    /// <summary>
    /// Writes the call of a constructor that creates an object.
    /// </summary>
    /// <param name="constructor"></param>
    /// <param name="il"></param>
    void EmitNewobj(TJvmMethod constructor, TCilGenerator il);

    #endregion

    #region Methods that something else takes the place of

    /// <summary>
    /// Gets whether map.xml has methods that take the place of others where a method calls them.
    /// </summary>
    /// <param name="caller"></param>
    /// <returns></returns>
    bool HasReplacedMethods(TJvmClassMethod caller);

    /// <summary>
    /// Gets the method that map.xml wants to be called instead of the one that a constant names.
    /// </summary>
    /// <param name="caller">The method with the call.</param>
    /// <param name="constant"></param>
    /// <returns>Nil if there is none.</returns>
    TJvmMethod? GetReplacement(TJvmClassMethod caller, RefConstantHandle constant);

    /// <summary>
    /// Gets whether a method is an intrinsic: for some of its calls, <see cref="EmitIntrinsic"/> writes other code.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsIntrinsic(TJvmMethod method);

    /// <summary>
    /// Writes the code that replaces the call of an intrinsic, if there is any for these arguments.
    /// </summary>
    /// <remarks>
    /// The arguments are on the stack, already in the form that they have in signatures. The code leaves the result there, as Java code works with it.
    /// </remarks>
    /// <param name="method"></param>
    /// <param name="il"></param>
    /// <param name="caller">The method with the call.</param>
    /// <param name="arguments">
    /// What is known about the arguments. The class of each object is certain, otherwise the call isn't replaced. The object of an instance method or a
    /// constructor comes first, but where a constructor creates the object, it isn't on the stack yet.
    /// </param>
    /// <param name="isExecutedOnce">Whether the call can't be executed several times while the calling method runs.</param>
    /// <returns>Whether something has been written.</returns>
    bool EmitIntrinsic(TJvmMethod method, TCilGenerator il, TJvmClassMethod caller, IntrinsicArgument<TJvmType>[] arguments, bool isExecutedOnce);

    /// <summary>
    /// Gets the type of the object that <see cref="EmitIntrinsic"/> leaves on the stack.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="arguments"></param>
    /// <returns>Nil if nothing more is known than what the descriptor of the method says.</returns>
    TJvmType? GetIntrinsicResultType(TJvmMethod method, IntrinsicArgument<TJvmType>[] arguments);

    /// <summary>
    /// Creates the method through which one of java.lang.invoke.MethodHandle is called that accepts any arguments (JVMS 2.9).
    /// </summary>
    /// <param name="constant">The constant that names the method. Its descriptor says which arguments the call has.</param>
    /// <param name="isLambdaForm">Whether the code belongs to a compiled lambda form.</param>
    /// <returns></returns>
    TJvmMethod CreateMethodHandleMethod(RefConstantHandle constant, bool isLambdaForm);

    #endregion

    #region .NET

    /// <summary>
    /// Gets whether two .NET types are the same, so that one local variable can hold the values of both.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    bool IsSameClrType(TClrType first, TClrType second);

    /// <summary>
    /// Gets a type of the base class library.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TClrType GetCoreType(CoreType type);

    /// <summary>
    /// Gets a method of the runtime or of the base class library.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TClrMethod GetHelperMethod(HelperMethod method);

    /// <summary>
    /// Gets a generic method of the runtime for a type argument.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="typeArgument"></param>
    /// <returns></returns>
    TClrMethod GetHelperMethod(GenericHelperMethod method, TClrType typeArgument);

    /// <summary>
    /// Gets the .NET type of a Java array: nested one-dimensional arrays, such as <c>T[][]</c> for two dimensions.
    /// </summary>
    /// <param name="elementType"></param>
    /// <param name="dimensionCount"></param>
    /// <returns></returns>
    TClrType MakeJaggedArrayType(TClrType elementType, int dimensionCount);

    /// <summary>
    /// Gets the constructor of a delegate type.
    /// </summary>
    /// <param name="delegateType"></param>
    /// <returns></returns>
    TClrMethod GetDelegateConstructor(TClrType delegateType);

    /// <summary>
    /// Gets the method Invoke of a delegate type.
    /// </summary>
    /// <param name="delegateType"></param>
    /// <returns></returns>
    TClrMethod GetDelegateInvokeMethod(TClrType delegateType);

    /// <summary>
    /// Gets the constructors that pack the last arguments of a delegate into objects, because a delegate type of .NET can't have so many parameters.
    /// They have to be called one after the other before the method Invoke, and usually there are none.
    /// </summary>
    /// <param name="delegateType"></param>
    /// <returns></returns>
    TClrMethod[] GetArgumentPackConstructors(TClrType delegateType);

    #endregion

    #region The class that is being written

    /// <summary>
    /// Tells the user about an error that the code will throw.
    /// </summary>
    /// <param name="error"></param>
    /// <param name="method">The method with the code.</param>
    void ReportError(in LinkageError error, TJvmClassMethod method);

    /// <summary>
    /// Writes the load of what says which class the code belongs to. The runtime decides by it which fields and methods the code can use.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="isLambdaForm">Whether the code belongs to a compiled lambda form, which has the access rights of its caller.</param>
    void EmitCallerID(TCilGenerator il, bool isLambdaForm);

    /// <summary>
    /// Writes the same as <see cref="EmitCallerID"/>, but with the host class as the one that the code belongs to.
    /// </summary>
    /// <param name="il"></param>
    void EmitHostCallerID(TCilGenerator il);

    /// <summary>
    /// Writes the load of the object that Unsafe.defineAnonymousClass has put in the place of a string constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="il"></param>
    void EmitLiveObject(StringConstantHandle constant, TCilGenerator il);

    /// <summary>
    /// Gets the static field with the java.lang.invoke.MethodType that a constant names. The field gets its value before the code can load it.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TClrField GetMethodTypeField(MethodTypeConstantHandle constant);

    /// <summary>
    /// Gets the static field that keeps the java.lang.invoke.MethodType which a constant names, when it has been found for the first time.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TClrField GetMethodTypeCacheField(MethodTypeConstantHandle constant);

    /// <summary>
    /// Gets the static field that keeps the method handle which a constant names, when it has been found for the first time.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TClrField GetMethodHandleCacheField(MethodHandleConstantHandle constant);

    /// <summary>
    /// Defines a static field that keeps a delegate for a field or a method, when that has been found for the first time.
    /// </summary>
    /// <param name="delegateType"></param>
    /// <returns></returns>
    TClrField DefineDelegateField(TClrType delegateType);

    /// <summary>
    /// Defines a static method. Its code has to be written afterwards.
    /// </summary>
    /// <param name="parameterTypes"></param>
    /// <param name="returnType"></param>
    /// <param name="takesAddress">Whether the first parameter is the address of a value.</param>
    /// <param name="il">What the code of the method is written to. <see cref="FinishMethod"/> has to be called at the end.</param>
    /// <returns></returns>
    TClrMethod DefineStub(ReadOnlySpan<TJvmType> parameterTypes, TJvmType returnType, bool takesAddress, out TCilGenerator il);

    /// <summary>
    /// Defines the helper type of an invokedynamic instruction. The code of its two methods has to be written afterwards.
    /// </summary>
    /// <param name="delegateType">The delegate type of the target.</param>
    /// <param name="returnType">The type of the result.</param>
    /// <returns></returns>
    CallSiteDefinition<TCilGenerator, TClrField, TClrMethod> DefineCallSite(TClrType delegateType, TJvmType returnType);

    /// <summary>
    /// Says that the code of a method is complete that <see cref="DefineStub"/> or <see cref="DefineCallSite"/> has defined.
    /// </summary>
    /// <param name="il">What the code has been written to.</param>
    void FinishMethod(TCilGenerator il);

    /// <summary>
    /// Writes invokedynamic, if java.lang.invoke.LambdaMetafactory is its bootstrap method and a class for the lambda expression can be created at
    /// once.
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="il"></param>
    /// <returns>Whether something has been written.</returns>
    bool EmitLambdaMetafactory(InvokeDynamicConstantHandle constant, TCilGenerator il);

    #endregion

}
