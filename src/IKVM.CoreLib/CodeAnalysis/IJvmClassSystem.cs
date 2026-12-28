using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What the compiler asks about a class file: its constants, and what it says about its methods. None of it needs another class.
/// </summary>
/// <remarks>
/// A class file and its methods are opaque handles. The compiler only passes them on to this system.
/// </remarks>
/// <typeparam name="TJvmClass">The representation of a class file.</typeparam>
/// <typeparam name="TJvmClassMethod">The representation of a method in a class file.</typeparam>
interface IJvmClassSystem<TJvmClass, TJvmClassMethod>
    where TJvmClass : struct
    where TJvmClassMethod : struct
{

    /// <summary>
    /// Gets the version of a class file. Some constraints only apply to certain versions.
    /// </summary>
    /// <param name="jvmClass"></param>
    /// <returns></returns>
    ClassFormatVersion GetVersion(TJvmClass jvmClass);

    #region Constants

    /// <summary>
    /// Gets the kind of a constant (JVMS 4.4), or <see cref="ConstantKind.Unknown"/> if there is none with this index.
    /// </summary>
    /// <param name="jvmClass"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    ConstantKind GetConstantKind(TJvmClass jvmClass, int index);

    /// <summary>
    /// Gets the value of an int constant, or the bits of a float constant.
    /// </summary>
    /// <param name="jvmClass"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    int GetInt32Bits(TJvmClass jvmClass, int index);

    /// <summary>
    /// Gets the value of a long constant, or the bits of a double constant.
    /// </summary>
    /// <param name="jvmClass"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    long GetInt64Bits(TJvmClass jvmClass, int index);

    /// <summary>
    /// Gets the name of the class, field, method or call site that a constant stands for. A class has the name that the class file contains, so
    /// the name of an array class starts with one bracket for each dimension. The name of a field or method doesn't include the class or the
    /// descriptor.
    /// </summary>
    /// <param name="jvmClass"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    string GetConstantName(TJvmClass jvmClass, int index);

    #endregion

    #region Methods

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
    /// Gets whether a method is synchronized.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsSynchronized(TJvmClassMethod method);

    /// <summary>
    /// Gets whether a method is a compiled lambda form, which is a part of a method handle.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsLambdaForm(TJvmClassMethod method);

    /// <summary>
    /// Gets the bytes of the instructions of a method. There are none if the class file has no code for it.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    ReadOnlySpan<byte> GetCode(TJvmClassMethod method);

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
    ReadOnlyMemory<byte>? GetStackMapTable(TJvmClassMethod method);

    /// <summary>
    /// Gets the line numbers of the Java source. The table is empty if they aren't needed.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    LineNumberTable GetLineNumberTable(TJvmClassMethod method);

    /// <summary>
    /// Gets the local variables of the Java source. The table is empty if the class file doesn't contain them, or if they haven't been read.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    LocalVariableTable GetLocalVariableTable(TJvmClassMethod method);

    #endregion

}
