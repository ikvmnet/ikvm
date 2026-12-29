using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Compiler2;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

using BytecodeDecoder = BytecodeDecoder<TestMethodCompilerContext, TestJvmClassMethod>;
using MethodAnalyzer = MethodAnalyzer<TestMethodCompilerContext, TestJvmClassMethod, TestJavaType, TestJavaField, TestJavaMethod>;

/// <summary>
/// Verifies methods.
/// </summary>
public abstract class VerifierTestBase : BytecodeTestBase
{

    /// <summary>
    /// Gets or sets the class that lends the current class its access rights, or <c>null</c> if it has its own.
    /// </summary>
    private protected TestJavaType? HostClass { get; set; }

    /// <summary>
    /// Verifies a method.
    /// </summary>
    /// <param name="flags"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <param name="writeCode"></param>
    /// <param name="maxStack"></param>
    /// <param name="maxLocals"></param>
    /// <returns></returns>
    private protected MethodAnalysis<TestJavaType> Verify(AccessFlag flags, string name, string descriptor, Action<CodeBuilder, MethodTables> writeCode, int maxStack = TestMethodDefinition.DefaultSize, int maxLocals = TestMethodDefinition.DefaultSize)
    {
        var definition = new TestMethodDefinition(flags, name, descriptor, writeCode, maxStack, maxLocals);
        var classFile = Link(ClassFileParseOptions.Compiler2, definition);
        var (method, member) = GetMethod(classFile, definition);
        var context = new TestMethodCompilerContext(classFile, TypeSystem, new() { HostClass = HostClass });
        var code = new BytecodeDecoder(context).Decode(new(method, member));
        return new MethodAnalyzer(context).Analyze(code, new(method, member));
    }

    /// <summary>
    /// Verifies a static method.
    /// </summary>
    /// <param name="descriptor"></param>
    /// <param name="writeCode"></param>
    /// <param name="maxStack"></param>
    /// <param name="maxLocals"></param>
    /// <returns></returns>
    private protected MethodAnalysis<TestJavaType> Verify(string descriptor, Action<CodeBuilder, MethodTables> writeCode, int maxStack = TestMethodDefinition.DefaultSize, int maxLocals = TestMethodDefinition.DefaultSize) => Verify(AccessFlag.Static, "m", descriptor, writeCode, maxStack, maxLocals);

    /// <summary>
    /// Verifies a static method without exception handlers and stack map frames.
    /// </summary>
    /// <param name="descriptor"></param>
    /// <param name="writeCode"></param>
    /// <param name="maxStack"></param>
    /// <param name="maxLocals"></param>
    /// <returns></returns>
    private protected MethodAnalysis<TestJavaType> Verify(string descriptor, Action<CodeBuilder> writeCode, int maxStack = TestMethodDefinition.DefaultSize, int maxLocals = TestMethodDefinition.DefaultSize) => Verify(descriptor, (code, _) => writeCode(code), maxStack, maxLocals);

}
