using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What <see cref="MethodAnalyzer{TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod}"/> asks: about the method, about the constants that its
/// code names, and with <see cref="IVerificationTypeSystemContext{TJvmType}"/> about types.
/// </summary>
/// <remarks>
/// See <see cref="IBytecodeDecoderContext{TJvmClassMethod}"/> for how to implement a context.
/// </remarks>
/// <typeparam name="TJvmClassMethod">The representation of a method of the class that is being compiled.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmField">The representation of a field that the code accesses.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a method that the code calls.</typeparam>
interface IMethodAnalyzerContext<TJvmClassMethod, TJvmType, TJvmField, TJvmMethod> : IVerificationTypeSystemContext<TJvmType>
    where TJvmClassMethod : notnull
    where TJvmType : notnull
    where TJvmField : notnull
    where TJvmMethod : notnull
{

    #region Class

    /// <summary>
    /// Gets the version of the class file. Since Java 6 it declares the types at the merge points.
    /// </summary>
    ClassFormatVersion Version { get; }

    /// <summary>
    /// Gets the class that lends the current one its access rights. That is the host class if it comes from Unsafe.defineAnonymousClass, otherwise
    /// the class itself.
    /// </summary>
    TJvmType HostClass { get; }

    /// <summary>
    /// Gets whether a debugger shows the variables of the source.
    /// </summary>
    bool EmitsSymbols { get; }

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
    /// Gets the greatest depth that the operand stack of a method can have (max_stack in JVMS 4.7.3).
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    int GetMaxStack(TJvmClassMethod method);

    /// <summary>
    /// Gets the number of local variables of a method (max_locals in JVMS 4.7.3).
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    int GetMaxLocals(TJvmClassMethod method);

    /// <summary>
    /// Gets the exception table of a method with its bytecode offsets.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    ExceptionHandlerTable GetExceptionTable(TJvmClassMethod method);

    /// <summary>
    /// Gets the content of the StackMapTable attribute of a method, or <c>null</c> if there is none. Nobody has looked at it yet, because an
    /// error in it only concerns this method and not the whole class.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    ReadOnlySequence<byte>? GetStackMapTable(TJvmClassMethod method);

    /// <summary>
    /// Gets the local variables of the Java source. The table is empty if the class file doesn't contain them, or if they haven't been read.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    LocalVariableTable GetLocalVariableTable(TJvmClassMethod method);

    #endregion

    #region Types of constants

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

    #endregion

    #region Constants

    /// <summary>
    /// Gets a constant by its index in the constant pool.
    /// </summary>
    /// <param name="index"></param>
    /// <returns>The constant with its kind (JVMS 4.4), or nil if there is none with this index.</returns>
    ConstantHandle GetConstant(int index);

    /// <summary>
    /// Gets whether Unsafe.defineAnonymousClass has put another object in the place of a string constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    bool IsLiveObject(StringConstantHandle constant);

    /// <summary>
    /// Gets the name of the field, method or call site that a constant names.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetConstantName(ConstantHandle constant);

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
    /// Gets whether a constant names the field $assertionsDisabled of the current class, and the class is compiled without assertions.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    bool IsDisabledAssertionStatus(FieldrefConstantHandle constant);

    /// <summary>
    /// Gets the method that a constant names (JVMS 5.4.3.3 and 5.4.3.4).
    /// </summary>
    /// <param name="constant"></param>
    /// <returns>Nil if there is none, or if its class can't be loaded.</returns>
    TJvmMethod? GetMethod(RefConstantHandle constant);

    /// <summary>
    /// Gets the number of parameters of the method or the call site that a constant names, without the object of an instance method.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    int GetParameterCount(ConstantHandle constant);

    /// <summary>
    /// Gets the type of a parameter of the method or the call site that a constant names, as the current class sees it.
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    TJvmType GetParameterType(ConstantHandle constant, int index);

    /// <summary>
    /// Gets the type of the result of the method or the call site that a constant names, as the current class sees it. It can be void.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetReturnType(ConstantHandle constant);

    #endregion

    #region Fields and methods

    /// <summary>
    /// Gets whether there is no field, because the value is the default of <typeparamref name="TJvmField"/>.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    bool IsNil([NotNullWhen(false)] TJvmField? field);

    /// <summary>
    /// Gets whether there is no method, because the value is the default of <typeparamref name="TJvmMethod"/>.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsNil([NotNullWhen(false)] TJvmMethod? method);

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
    /// Gets the type of the result of a method, as the class that declares it sees it. It can be void.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TJvmType GetReturnType(TJvmMethod method);

    /// <summary>
    /// Gets whether the current class can only use a field with its own objects, because a superclass in another package declares it as protected
    /// (JVMS 4.10.1.8).
    /// </summary>
    /// <param name="field"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <returns></returns>
    bool IsProtectedInOtherPackage(TJvmField field, TJvmType referencedType);

    /// <summary>
    /// Gets whether the current class can only call a method on its own objects, because a superclass in another package declares it as protected
    /// (JVMS 4.10.1.8).
    /// </summary>
    /// <param name="method"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <returns></returns>
    bool IsProtectedInOtherPackage(TJvmMethod method, TJvmType referencedType);

    #endregion

}
