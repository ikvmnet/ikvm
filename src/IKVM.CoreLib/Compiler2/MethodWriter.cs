using System;

using IKVM.CoreLib.Cil;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Writes the CIL of methods, one instruction of the Java code after the other. It is the last of the four steps of
/// <see cref="MethodCompiler{TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each of its files is about one topic. Methods whose names begin with Compile write an instruction of the Java code, or a part of the
/// method. Those that begin with Emit write a few CIL instructions and don't look at the Java code. Those that get an emitter as an argument are
/// also used for stubs, which are methods of their own.
/// </para>
/// <para>
/// The writer asks the type system about Java types and about .NET, and writes the code itself. Only what is special about a type, a field
/// or a method is written by the type system, into the same generator. What the code needs outside of the method goes into the class that is
/// being compiled.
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
/// <typeparam name="TCompilerSystem">What answers the compiler's questions about Java types and about .NET.</typeparam>
/// <typeparam name="TCompilingClass">The class that is being compiled.</typeparam>
/// <typeparam name="TJvmClassSystem">What answers the questions about the class file.</typeparam>
/// <typeparam name="TJvmVerifierSystem">What answers the questions about types.</typeparam>
/// <typeparam name="TJvmLinkerSystem">What the class file has been linked with.</typeparam>
/// <typeparam name="TJvmClass">The representation of a class file.</typeparam>
/// <typeparam name="TJvmClassMethod">The representation of a method in a class file.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmMember">The common representation of JVM fields and methods.</typeparam>
/// <typeparam name="TJvmField">The representation of a JVM field.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
/// <typeparam name="TCodeEmitter">What the CIL is written to.</typeparam>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
/// <typeparam name="TLabel">The label of a place in the CIL.</typeparam>
/// <typeparam name="TLocal">A local variable in the CIL.</typeparam>
sealed partial class MethodWriter<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal> : IDisposable
    where TCompilerSystem : struct, IJvmCompilerSystem<TCompilingClass, TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod>, IClrCompilerSystem<TCodeEmitter, TClrType, TClrMethod>
    where TCompilingClass : class, ICompilingClass<TJvmType, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod>
    where TJvmClassSystem : struct, IJvmClassSystem<TJvmClass, TJvmClassMethod>
    where TJvmVerifierSystem : struct, Verification.IJvmVerifierSystem<TJvmType>
    where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
    where TJvmClass : struct
    where TJvmClassMethod : struct
    where TJvmType : notnull
    where TJvmMember : class
    where TJvmField : class, TJvmMember
    where TJvmMethod : class, TJvmMember
    where TCodeEmitter : CilGenerator<TClrType, TClrField, TClrMethod, TLabel, TLocal>
    where TClrType : notnull
    where TClrField : class
    where TClrMethod : class
{

    readonly TCompilerSystem _system;
    readonly TJvmClassSystem _classSystem;
    readonly TJvmLinkerSystem _linker;
    readonly TCompilingClass _compilingClass;
    readonly TJvmType _currentClass;
    readonly TJvmType? _hostClass;
    readonly ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _classFile;
    readonly MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod> _analyzer;
    readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;
    readonly CompilerOptions _options;

    #region Method

    /// <summary>
    /// The method that is being written, in the type system.
    /// </summary>
    TJvmMethod _member = null!;

    /// <summary>
    /// The method that is being written, in the class file.
    /// </summary>
    TJvmClassMethod _method;

    /// <summary>
    /// The types of the parameters of the method, without the object of an instance method.
    /// </summary>
    TJvmType[] _parameterTypes = [];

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
    TCodeEmitter _il = null!;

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
    /// <param name="system"></param>
    /// <param name="classSystem"></param>
    /// <param name="compilingClass"></param>
    /// <param name="currentClass">The class whose methods are written, in the type system.</param>
    /// <param name="hostClass">The class that lends it its access rights, or nil if it doesn't come from Unsafe.defineAnonymousClass.</param>
    /// <param name="classFile">Its class file, which has been linked. It says which types, fields and methods its constants stand for.</param>
    /// <param name="analyzer"></param>
    /// <param name="options"></param>
    public MethodWriter(TCompilerSystem system, TJvmClassSystem classSystem, TCompilingClass compilingClass, TJvmType currentClass, TJvmType? hostClass, ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod> analyzer, CompilerOptions options)
    {
        _system = system;
        _classSystem = classSystem;
        _linker = classFile.TypeSystem;
        _compilingClass = compilingClass;
        _currentClass = currentClass;
        _hostClass = hostClass;
        _classFile = classFile;
        _analyzer = analyzer;
        _types = analyzer.Types;
        _options = options;
    }

    /// <summary>
    /// Writes a method.
    /// </summary>
    /// <param name="layout">What the steps before have found out about it.</param>
    /// <param name="member">The method in the type system.</param>
    /// <param name="method">The method in the class file.</param>
    /// <param name="il">What the CIL is written to. It can contain code already, which comes first.</param>
    public void Write(MethodLayout<TJvmType> layout, TJvmMethod member, TJvmClassMethod method, TCodeEmitter il)
    {
        _member = member;
        _method = method;
        _parameterTypes = _linker.GetParameters(member);
        _returnType = _linker.GetReturnType(member);
        _isLambdaForm = _classSystem.IsLambdaForm(method);
        _il = il;
        _layout = layout;
        _analysis = layout.Analysis;
        _code = _analysis.Code;

        ResetMethodState();
        CompileBody();
    }

    /// <summary>
    /// Resets what all files of this class keep about a method.
    /// </summary>
    void ResetMethodState()
    {
        _sharedLocals.Clear();
        _localNumbers.Clear();
        _localNumbers.AddDefault(_analysis.LoadCounts.Length);
        ResetLabels();
        ResetLines();
        FindConvertedArguments();
        ResetScopes();
        _omittedExceptionCount = 0;
        _dropsUnmappedException = false;
        _removedMergePoint = null;
        _hasReturnLabel = false;
        _replacedMethods = _system.GetReplacedMethods(_member);
        _callSites.Clear();
    }

    /// <summary>
    /// Writes a method that only throws an error, because its Java code is wrong.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="className">The class of the error.</param>
    /// <param name="message"></param>
    public void WriteError(TCodeEmitter il, string className, string message) => EmitThrow(il, className, message);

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
        _lines.Dispose();
    }

    /// <summary>
    /// Gets whether a value is certain to be "this" of an instance method, and a constructor has called another one before.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    bool IsThis(in OperandStackEntry<TJvmType> entry) =>
        !_classSystem.IsStatic(_method)
        && !_code.StoresIntoLocal0
        && _analysis.GetProducer(entry) is { OpCode: ByteCode.OpCode.Aload, LocalIndex: 0 }
        && entry.Type.IsObject;

}
