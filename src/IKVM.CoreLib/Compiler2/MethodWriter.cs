using System;

using IKVM.CoreLib.Cil;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Writes the CIL of methods, one instruction of the Java code after the other. It is the last of the four steps of
/// <see cref="MethodCompiler{TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each of its files is about one topic. Methods whose names begin with Compile write an instruction of the Java code, or a part of the
/// method. Those that begin with Emit write a few CIL instructions and don't look at the Java code. The others are named after what they do with the
/// values on the stack or with the control flow, such as Spill and FallThroughTo. Those that get a generator as an argument are also used for stubs,
/// which are methods of their own.
/// </para>
/// <para>
/// The writer asks its context about Java types and about .NET, and writes the code itself. Only what is special about a type, a field or a method
/// is written by the context, into the same generator. What the code needs outside of the method goes into the class that is being written, also
/// through the context.
/// </para>
/// <para>
/// Two things only exist in IKVM. A ghost interface is one that a .NET type has for Java, although it doesn't implement it in .NET, such as
/// java.lang.CharSequence for System.String. And map.xml is the file that ties the class library to .NET. A remapped class stands for a .NET
/// class because of it, and the call of one method can be replaced by that of another one.
/// </para>
/// <para>
/// One object writes one method after the other.
/// </para>
/// </remarks>
/// <typeparam name="TContext">What answers the questions about everything outside.</typeparam>
/// <typeparam name="TCilGenerator">What the CIL is written to.</typeparam>
/// <typeparam name="TJvmClassMethod">The representation of a method of the class.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmField">The representation of a field that the code accesses.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a method that the code calls.</typeparam>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
/// <typeparam name="TLabel">The label of a place in the CIL.</typeparam>
/// <typeparam name="TLocal">A local variable in the CIL.</typeparam>
sealed partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal> : IDisposable
    where TContext : IMethodWriterContext<TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod>
    where TCilGenerator : CilGenerator<TClrType, TClrField, TClrMethod, TLabel, TLocal>
    where TJvmClassMethod : notnull
    where TJvmType : notnull
    where TJvmField : notnull
    where TJvmMethod : notnull
    where TClrType : notnull
    where TClrField : notnull
    where TClrMethod : notnull
    where TLabel : notnull
    where TLocal : notnull
{

    readonly TContext _context;
    readonly TJvmType _currentClass;
    readonly VerificationTypeSystem<TContext, TJvmType> _types;

    #region Method

    /// <summary>
    /// The method that is being written.
    /// </summary>
    TJvmClassMethod _method = default!;

    /// <summary>
    /// The type of the result of the method, which can be void.
    /// </summary>
    TJvmType _returnType = default!;

    /// <summary>
    /// Whether the method is a compiled lambda form, which is a part of a method handle. It has the access rights of its caller, not those of its
    /// class.
    /// </summary>
    bool _isLambdaForm;

    /// <summary>
    /// What the CIL of the method is written to.
    /// </summary>
    TCilGenerator _il = null!;

    /// <summary>
    /// What the analyzer has found out about the method.
    /// </summary>
    MethodAnalysis<TJvmType> _analysis = null!;

    /// <summary>
    /// The instructions of the method.
    /// </summary>
    JvmCode _code = null!;

    /// <summary>
    /// The order in which the instructions of the method are written, with its try blocks.
    /// </summary>
    MethodLayout<TJvmType> _layout = null!;

    #endregion

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context"></param>
    public MethodWriter(TContext context)
    {
        _context = context;
        _currentClass = context.CurrentClass;
        _types = new(context);
    }

    /// <summary>
    /// Writes a method.
    /// </summary>
    /// <param name="layout">What the steps before have found out about it.</param>
    /// <param name="method"></param>
    /// <param name="il">What the CIL is written to. It can contain code already, which comes first.</param>
    public void Write(MethodLayout<TJvmType> layout, TJvmClassMethod method, TCilGenerator il)
    {
        _method = method;
        _returnType = _context.GetReturnType(method);
        _isLambdaForm = _context.IsLambdaForm(method);
        _hasReplacedMethods = _context.HasReplacedMethods(method);
        _il = il;
        _layout = layout;
        _analysis = layout.Analysis;
        _code = _analysis.Code;

        PrepareMethod();
        CompileBody();
    }

    /// <summary>
    /// Prepares what all files of this class keep about a method.
    /// </summary>
    void PrepareMethod()
    {
        _sharedLocals.Clear();
        _localNumbers.Clear();
        _localNumbers.AddDefault(_analysis.LoadCounts.Length);
        ResetLabels();
        PrepareLines();
        FindConvertedArguments();

        // an argument that isn't converted needs no scope, so this comes after it
        PrepareScopes();
        _omittedExceptionCount = 0;
        _dropsUnmappedException = false;
        _removedMergePointIndex = null;
        _hasReturnLabel = false;
        _callSites.Clear();
    }

    /// <summary>
    /// Writes a method that only throws an error, because its Java code is wrong.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="className">The class of the error.</param>
    /// <param name="message"></param>
    public void WriteError(TCilGenerator il, string className, string message) => EmitThrow(il, className, message);

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _localNumbers.Dispose();
        _sharedLocals.Dispose();
        _labels.Dispose();
        _areArgumentsConverted.Dispose();
        _conversions.Dispose();
        _entries.Dispose();
        _parameterTypes.Dispose();
        _lines.Dispose();
    }

    /// <summary>
    /// Gets whether a value is certain to be "this" of an instance method, and a constructor has called another one before.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    bool IsThis(in OperandStackEntry<TJvmType> entry) =>
        !_context.IsStatic(_method)
        && !_code.StoresIntoLocal0
        && _analysis.GetProducer(entry) is { OpCode: ByteCode.OpCode.Aload, LocalIndex: 0 }
        && entry.Type.IsObject;

}
