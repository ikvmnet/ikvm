using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// What <see cref="MethodCompiler{TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal}"/>
/// asks. It only wants to know the name of a method itself. The rest is what its steps ask: the decoder, the analyzer and the writer. Each of them
/// only sees its own part.
/// </summary>
/// <remarks>
/// <para>
/// There is one context for the class that is being compiled. So nobody has to say which class a question is about.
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
interface IMethodCompilerContext<TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod> :
    IBytecodeDecoderContext<TJvmClassMethod>,
    IMethodAnalyzerContext<TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>,
    IMethodWriterContext<TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod>
    where TCilGenerator : notnull
    where TJvmClassMethod : notnull
    where TJvmType : notnull
    where TJvmField : notnull
    where TJvmMethod : notnull
    where TClrType : notnull
    where TClrField : notnull
    where TClrMethod : notnull
{

    /// <summary>
    /// Gets the name of the class that is being compiled.
    /// </summary>
    string ClassName { get; }

    /// <summary>
    /// Gets the name of a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    string GetName(TJvmClassMethod method);

    /// <summary>
    /// Gets the descriptor of a method with dots instead of slashes.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    string GetDescriptor(TJvmClassMethod method);

}
