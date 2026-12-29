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
/// <item><see cref="BytecodeDecoder{TContext, TJvmClassMethod}"/> decodes the Java code. Its result is <see cref="JvmCode"/>.</item>
/// <item>
/// <see cref="MethodAnalyzer{TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod}"/> verifies it. On the way it finds out the types of all values
/// and which variables the CIL needs. It gives these names if there is a debugger that shows them, and removes the assertions if the class is
/// compiled without them. Its result is <see cref="MethodAnalysis{TJvmType}"/>.
/// </item>
/// <item><see cref="MethodLayout{TJvmType}"/> says in which order the instructions are written, and turns the exception table into try blocks.</item>
/// <item>
/// <see cref="MethodWriter{TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal}"/>
/// writes the CIL.
/// </item>
/// </list>
/// <para>
/// One object compiles one method after the other. They needn't be all methods of the class.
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
sealed class MethodCompiler<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal> : IDisposable
    where TContext : IMethodCompilerContext<TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod>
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
    readonly BytecodeDecoder<TContext, TJvmClassMethod> _decoder;
    readonly MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod> _analyzer;
    readonly LayoutBuffers _layoutBuffers = new();
    readonly MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal> _writer;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context">The surroundings of the class whose methods are compiled.</param>
    public MethodCompiler(TContext context)
    {
        _context = context;
        _decoder = new(context);
        _analyzer = new(context);
        _writer = new(context);
    }

    /// <summary>
    /// Compiles a method.
    /// </summary>
    /// <remarks>
    /// If the code is wrong, Java would refuse the whole class when it is linked. Here the other methods can still be used: the method throws the
    /// error when it is called.
    /// </remarks>
    /// <param name="method"></param>
    /// <param name="il">What the CIL is written to. It can contain code already, which comes first.</param>
    /// <returns></returns>
    public CompileResult Compile(TJvmClassMethod method, TCilGenerator il)
    {
        var events = CompilerEventSource.Instance;
        var tracesMethods = events.TracesMethods();
        if (tracesMethods)
            events.MethodStart(_context.ClassName, _context.GetName(method), _context.GetDescriptor(method), _context.GetCode(method).Length);

        LinkingException? error = null;
        MethodLayout<TJvmType>? layout = null;
        try
        {
            // the class file has been refused if any other method than a static initializer has no code
            if (_context.GetCode(method).IsEmpty)
                throw new BytecodeVerificationException($"Class {_context.ClassName}, method {_context.GetName(method)} signature {_context.GetDescriptor(method)}: No Code attribute");

            events.DecodeStart();
            var code = _decoder.Decode(method);
            events.DecodeStop();

            events.AnalyzeStart();
            var analysis = _analyzer.Analyze(code, method);
            events.AnalyzeStop();

            events.LayoutStart();
            layout = MethodLayout<TJvmType>.Create(analysis, _layoutBuffers);
            events.LayoutStop();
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

        // the Java code is correct, so an exception from here on isn't about it
        if (layout != null)
        {
            events.WriteStart();
            _writer.Write(layout, method, il);
            events.WriteStop();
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
        _layoutBuffers.Dispose();
        _writer.Dispose();
    }

}
