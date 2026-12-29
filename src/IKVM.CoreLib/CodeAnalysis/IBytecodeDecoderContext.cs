using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What <see cref="BytecodeDecoder{TContext, TJvmClassMethod}"/> asks: the code of a method, and the constants that it names.
/// </summary>
/// <remarks>
/// <para>
/// Each class that needs something from outside has a context like this one. It lists what the class wants to know, and says nothing about who
/// answers. If a class uses another one that has a context, its own contains that one.
/// </para>
/// <para>
/// What stands for a method, a type or a member is an opaque handle: only the context looks into it. So nobody else compares a handle with null either. If
/// there is nothing behind it, it is nil. That is the default value, and <c>IsNil</c> of the context tells whether a handle is nil. A constant is a handle
/// of IKVM.ByteCode instead, which has an <c>IsNil</c> of its own.
/// </para>
/// <para>
/// The context and the handles can be structs or classes. For structs the JIT compiles code of its own, in which the calls are bound statically and can be
/// inlined. With classes, each question is a call through the interface.
/// </para>
/// </remarks>
/// <typeparam name="TJvmClassMethod">The representation of a method of the class that is being compiled.</typeparam>
interface IBytecodeDecoderContext<TJvmClassMethod>
    where TJvmClassMethod : notnull
{

    /// <summary>
    /// Gets the version of the class file. Some constraints only apply to certain versions.
    /// </summary>
    ClassFormatVersion Version { get; }

    #region Method

    /// <summary>
    /// Gets the bytes of the instructions of a method. There are none if the class file has no code for it.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    ReadOnlySpan<byte> GetCode(TJvmClassMethod method);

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

    #endregion

    #region Constants

    /// <summary>
    /// Gets a constant by its index in the constant pool.
    /// </summary>
    /// <param name="index"></param>
    /// <returns>The constant with its kind (JVMS 4.4), or nil if there is none with this index.</returns>
    ConstantHandle GetConstant(int index);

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
    /// Gets the name of the class, field, method or call site that a constant names. That of a field or method doesn't include its class or its
    /// descriptor. The name of an array class starts with one bracket for each dimension.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetConstantName(ConstantHandle constant);

    /// <summary>
    /// Gets the descriptor of a dynamic constant (JVMS 4.4.10), which says of what type its value is.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    string GetConstantDescriptor(DynamicConstantHandle constant);

    #endregion

}
