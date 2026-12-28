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
/// A method goes through four steps. Each of them gets the result of the one before, and nobody changes a result afterwards:
/// </para>
/// <list type="number">
/// <item><see cref="BytecodeDecoder{TJvmClassSystem, TJvmClass, TJvmClassMethod}"/> decodes the Java code. Its result is <see cref="JvmCode"/>.</item>
/// <item>
/// <see cref="MethodAnalyzer{TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod}"/> verifies it. On the way
/// it finds out the types of all values and which variables the CIL needs. It gives these names if there is a debugger that shows them, and removes the
/// assertions if the class is compiled without them. Its result is <see cref="MethodAnalysis{TJvmType}"/>.
/// </item>
/// <item><see cref="MethodLayout{TJvmType}"/> says in which order the instructions are written, and turns the exception table into try blocks.</item>
/// <item>
/// <see cref="MethodWriter{TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal}"/>
/// writes the CIL.
/// </item>
/// </list>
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
sealed class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal> : IDisposable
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
    readonly ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _classFile;

    readonly BytecodeDecoder<TJvmClassSystem, TJvmClass, TJvmClassMethod> _decoder;
    readonly MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod> _analyzer;
    readonly MethodWriter<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal> _writer;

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
        _classFile = classFile;

        _decoder = new(classSystem, jvmClass);
        _analyzer = new(classSystem, verifierSystem, jvmClass, currentClass, hostClass, classFile, options.EmitsSymbols);
        _writer = new(system, classSystem, compilingClass, currentClass, hostClass, classFile, _analyzer, options);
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
        var events = CompilerEventSource.Instance;
        var tracesMethods = events.TracesMethods();
        if (tracesMethods)
            events.MethodStart(_classFile.Name, _system.GetName(member), _system.GetSignature(member), _classSystem.GetCode(method).Length);

        LinkingException? error = null;
        try
        {
            // the class file has been refused if any other method than a static initializer has no code
            if (_classSystem.GetCode(method).IsEmpty)
                throw new BytecodeVerificationException($"Class {_classFile.Name}, method {_system.GetName(member)} signature {_system.GetSignature(member)}: No Code attribute");

            events.DecodeStart();
            var code = _decoder.Decode(method);
            events.DecodeStop();

            events.AnalyzeStart();
            var analysis = _analyzer.Analyze(code, method, _system.GetParameters(member), _system.GetReturnType(member));
            events.AnalyzeStop();

            events.LayoutStart();
            var layout = MethodLayout<TJvmType>.Create(analysis);
            events.LayoutStop();

            events.WriteStart();
            _writer.Write(layout, member, method, il);
            events.WriteStop();
        }
        catch (MalformedAttributeException e)
        {
            error = new ClassFormatException("{0}", e.Message);
            _writer.WriteError(il, "java.lang.ClassFormatError", error.Message);
        }
        catch (BytecodeVerificationException e)
        {
            error = new VerifyException(e.Message);
            _writer.WriteError(il, "java.lang.VerifyError", error.Message);
        }

        if (tracesMethods)
            events.MethodStop();

        return new(error);
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _decoder.Dispose();
        _analyzer.Dispose();
        _writer.Dispose();
    }

}
