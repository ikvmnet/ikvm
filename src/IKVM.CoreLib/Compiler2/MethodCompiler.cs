using System;

using IKVM.CoreLib.Cil;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Compiles the methods of a class from Java bytecode to CIL.
/// </summary>
/// <remarks>
/// <para>
/// A method goes through several steps. Each of them gets what the ones before have found out:
/// </para>
/// <list type="number">
/// <item>
/// <see cref="MethodAnalyzer{TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod}"/> decodes and verifies the
/// Java code. On the way it finds out the types of all values and which variables the CIL needs.
/// </item>
/// <item><see cref="AssertionRemover"/> removes assertions, if the class is compiled without them.</item>
/// <item><see cref="LocalVariableScopes{TJvmVerifierSystem, TJvmType}"/> gives them names, if there is a debugger that shows them.</item>
/// <item><see cref="MethodLayoutBuilder"/> turns the exception table into try blocks.</item>
/// <item>Then this class writes the CIL, one instruction of the Java code after the other. Each of its files is about one topic.</item>
/// </list>
/// <para>
/// Methods whose names begin with Compile write an instruction of the Java code, or a part of the method. Those that begin with Emit write a
/// few CIL instructions and don't look at the Java code. Those that get an emitter as an argument are also used for stubs, which are methods of
/// their own.
/// </para>
/// <para>
/// The compiler asks the type system about Java types and about .NET, and writes the code itself. Only what is special about a type, a field
/// or a method is written by the type system, into the same generator. What the code needs outside of the method goes into the class that is
/// being compiled.
/// </para>
/// <para>
/// Two things only exist in IKVM. A ghost interface is one that a .NET type has for Java, although it doesn't implement it in .NET, such as
/// java.lang.CharSequence for System.String. And map.xml is the file that ties the class library to .NET. A remapped class stands for a .NET
/// class because of it, and the call of one method can be replaced by that of another one.
/// </para>
/// <para>
/// One object compiles one method after the other. They needn't be all methods of the class.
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
sealed partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal> : IDisposable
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
    readonly CompilerOptions _options;

    readonly MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod> _analyzer;
    readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;
    readonly CilVariables<TJvmVerifierSystem, TJvmType> _variables;

    /// <summary>
    /// Gets whether the constant with an index names the field $assertionsDisabled, and the class is compiled without assertions. It is a field so
    /// that not every method creates a delegate.
    /// </summary>
    readonly Func<int, bool> _isAssertionStatus;

    /// <summary>
    /// Is called for each instruction that is removed with an assertion. It is a field so that not every method creates a delegate.
    /// </summary>
    readonly Action<int> _removeInstruction;

    /// <summary>
    /// Gets how many instructions load the value that an instruction stores in a local variable. It is a field so that not every method creates
    /// a delegate.
    /// </summary>
    readonly Func<int, int> _getStoredLoadCount;

    #region Method

    /// <summary>
    /// The method that is being compiled, in the type system.
    /// </summary>
    TJvmMethod _member = null!;

    /// <summary>
    /// The method that is being compiled, in the class file.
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
    readonly MethodLayout _layout = new();

    #endregion

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="system"></param>
    /// <param name="classSystem"></param>
    /// <param name="verifierSystem"></param>
    /// <param name="compilingClass"></param>
    /// <param name="jvmClass">The class file whose methods are compiled.</param>
    /// <param name="currentClass">Its class in the type system.</param>
    /// <param name="hostClass">The class that lends it its access rights, or nil if it doesn't come from Unsafe.defineAnonymousClass.</param>
    /// <param name="classFile">The same class file, which has been linked. It says which types, fields and methods its constants stand for.</param>
    /// <param name="options"></param>
    public MethodCompiler(TCompilerSystem system, TJvmClassSystem classSystem, TJvmVerifierSystem verifierSystem, TCompilingClass compilingClass, TJvmClass jvmClass, TJvmType currentClass, TJvmType? hostClass, ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, CompilerOptions options)
    {
        _system = system;
        _classSystem = classSystem;
        _linker = classFile.TypeSystem;
        _compilingClass = compilingClass;
        _currentClass = currentClass;
        _hostClass = hostClass;
        _classFile = classFile;
        _options = options;

        _analyzer = new(classSystem, verifierSystem, jvmClass, currentClass, hostClass, classFile);
        _types = _analyzer.Types;
        _variables = _analyzer.Variables;
        _isAssertionStatus = constantIndex => _classFile.IsDisabledAssertionStatus(_classFile.GetFieldref((ushort)constantIndex));
        _removeInstruction = RemoveInstruction;
        _getStoredLoadCount = instruction => _variables.GetLoadCount(_analysis[instruction].Variable);
    }

    /// <summary>
    /// Compiles a method.
    /// </summary>
    /// <remarks>
    /// If the code is wrong, Java would refuse the whole class when it is linked. Here the other methods can still be used: the method throws the
    /// error when it is called.
    /// </remarks>
    /// <param name="member">The method in the type system.</param>
    /// <param name="method">The method in the class file.</param>
    /// <param name="il">What the CIL is written to. It can contain code already, which comes first.</param>
    /// <returns></returns>
    public CompileResult Compile(TJvmMethod member, TJvmClassMethod method, TCodeEmitter il)
    {
        _member = member;
        _method = method;

        var events = CompilerEventSource.Instance;
        var tracesMethods = events.TracesMethods();
        if (tracesMethods)
            events.MethodStart(_classFile.Name, _system.GetName(member), _system.GetSignature(member), _classSystem.GetCode(method).Length);

        events.AnalyzeStart();
        var error = Analyze();
        events.AnalyzeStop();

        if (error == null)
        {
            events.PrepareStart();
            error = Prepare();
            events.PrepareStop();
        }

        if (error == null)
        {
            events.WriteStart();
            Write(il);
            events.WriteStop();
        }
        else
        {
            EmitThrow(il, error is ClassFormatException ? "java.lang.ClassFormatError" : "java.lang.VerifyError", error.Message);
        }

        if (tracesMethods)
            events.MethodStop();

        return new(error);
    }

    /// <summary>
    /// Verifies the method, and finds out what the later steps need to know about it.
    /// </summary>
    /// <returns>What is wrong with the code, or <c>null</c> if it is correct.</returns>
    LinkingException? Analyze()
    {
        // the class file has been refused if any other method than a static initializer has no code
        if (_classSystem.GetCode(_method).IsEmpty)
            return new VerifyException($"Class {_classFile.Name}, method {_system.GetName(_member)} signature {_system.GetSignature(_member)}: No Code attribute");

        _parameterTypes = _linker.GetParameters(_member);
        _returnType = _linker.GetReturnType(_member);
        try
        {
            _analysis = _analyzer.Analyze(_method, _parameterTypes, _returnType);
            return null;
        }
        catch (MalformedAttributeException e)
        {
            return new ClassFormatException("{0}", e.Message);
        }
        catch (BytecodeVerificationException e)
        {
            return new VerifyException(e.Message);
        }
    }

    /// <summary>
    /// Finds out what the CIL of a method needs besides its variables: their names, the try blocks and the order of the instructions.
    /// </summary>
    /// <returns>An error if there would be too many try blocks, otherwise <c>null</c>.</returns>
    LinkingException? Prepare()
    {
        _isLambdaForm = _classSystem.IsLambdaForm(_method);
        _code = _analysis.Code;

        if (_analysis.UsesAssertionStatus)
            new AssertionRemover(_analysis, _isAssertionStatus, _removeInstruction).Remove();

        // an exception that a debugger shows can't be left to a fault handler, so the variables get their names before the try blocks are made
        NameVariables();
        try
        {
            MethodLayoutBuilder.Build(_analysis, _getStoredLoadCount, _layout);
            return null;
        }
        catch (BytecodeVerificationException e)
        {
            return new VerifyException(e.Message);
        }
    }

    /// <summary>
    /// Takes the load of a local variable back that belongs to an assertion, so that nothing is stored only for it.
    /// </summary>
    /// <param name="index"></param>
    void RemoveInstruction(int index)
    {
        if (_code[index].LoadsLocal && _analysis.GetOutgoingStack(index).Top.Type is var type && _variables.IsStoredInVariable(type) && type.Kind != JvmTypeKind.Null)
            _variables.RemoveLoad(_analysis[index].Variable);
    }

    /// <summary>
    /// Writes the CIL of a method.
    /// </summary>
    /// <param name="il"></param>
    void Write(TCodeEmitter il)
    {
        _il = il;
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
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _analyzer.Dispose();
        _localNumbers.Dispose();
        _sharedLocals.Dispose();
        _labels.Dispose();
        _areArgumentsConverted.Dispose();
        _conversions.Dispose();
        _entries.Dispose();
        _lines.Dispose();
    }

    #region Values

    /// <summary>
    /// Gets the instruction that has pushed a value, or <c>null</c> if there can be several.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    JvmInstruction? GetProducer(in OperandStackEntry<TJvmType> entry) => entry.Producer == OperandStackEntry<TJvmType>.UnknownProducer ? null : _code[entry.Producer];

    /// <summary>
    /// Gets whether a value is certain to be "this" of an instance method, and a constructor has called another one before.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    bool IsThis(in OperandStackEntry<TJvmType> entry) =>
        !_classSystem.IsStatic(_method)
        && !_code.StoresIntoLocal0
        && GetProducer(entry) is { OpCode: ByteCode.OpCode.Aload, LocalIndex: 0 }
        && _types.IsObject(entry.Type);

    #endregion

}
