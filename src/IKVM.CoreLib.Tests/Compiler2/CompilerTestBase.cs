using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Label = System.Reflection.Emit.Label;

namespace IKVM.CoreLib.Tests.Compiler2;

using MethodCompiler = MethodCompiler<TestCompilerSystem, TestCompilingClass, TestJvmTypeSystem, TestJvmTypeSystem, TestJvmTypeSystem, TestJvmClass, TestJvmClassMethod, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod, TestCodeGenerator, Type, FieldInfo, MethodBase, Label, LocalBuilder>;

/// <summary>
/// Compiles methods to real .NET methods. The JIT compiles each of them, so that a test fails if the CIL isn't correct.
/// </summary>
public abstract class CompilerTestBase : BytecodeTestBase
{

    static readonly ModuleBuilder s_module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("CompiledMethods"), AssemblyBuilderAccess.Run).DefineDynamicModule("CompiledMethods");
    static int s_typeCount;

    /// <summary>
    /// Gets or sets what the test wants to have different from the defaults.
    /// </summary>
    private protected TestCompilerSettings Settings { get; set; } = new();

    /// <summary>
    /// Forgets what methods of another test have said.
    /// </summary>
    [TestInitialize]
    public void ClearSaid() => Lib.Said.Clear();

    /// <summary>
    /// Compiles the methods of a class one after the other. As in the runtime, one compiler does that.
    /// </summary>
    /// <param name="definitions"></param>
    /// <returns></returns>
    private protected CompiledMethod[] CompileAll(params TestMethodDefinition[] definitions)
    {
        var parseOptions = Settings.Options.EmitsSymbols ? ClassFileParseOptions.LineNumberTable | ClassFileParseOptions.LocalVariableTable : Settings.Options.EmitsStackTraceInfo ? ClassFileParseOptions.LineNumberTable : ClassFileParseOptions.None;
        var classFile = Link(parseOptions | Settings.ParseOptions | ClassFileParseOptions.Compiler2, definitions);

        TypeBuilder type;
        lock (s_module)
            type = s_module.DefineType("Type" + s_typeCount++, TypeAttributes.Public);

        var system = new TestCompilerSystem(TypeSystem, Settings);
        var compilingClass = new TestCompilingClass(type, system);
        using var compiler = new MethodCompiler(system, TypeSystem, TypeSystem, compilingClass, new(classFile), TypeSystem.LoadType(TestTypes.Object, classFile.Name, LoadMode.Link), Settings.HostClass, classFile, Settings.Options);

        var compiled = new Func<MethodInfo, CompiledMethod>[definitions.Length];
        for (var i = 0; i < definitions.Length; i++)
        {
            var (method, member) = GetMethod(classFile, definitions[i]);
            var il = defineMethod("m" + i, member);
            var result = compiler.Compile(member, new(method), il);
            var (cil, stubs, warnings) = (il.List(), compilingClass.Stubs, compilingClass.Warnings.ToArray());
            compiled[i] = clrMethod => new(clrMethod, cil, il.Locals, stubs, warnings, result.Error);

            // nothing may be left in the compiler of a method that it has compiled before
            var secondIL = defineMethod("again" + i, member);
            compiler.Compile(member, new(method), secondIL);
            if (stubs.Count == 0)
                secondIL.List().Should().Equal(cil);
        }

        var clrType = type.CreateType()!;
        compilingClass.InitializeCallSites(clrType);
        return compiled.Select((i, number) => i(getMethod("m" + number))).ToArray();

        TestCodeGenerator defineMethod(string name, TestJavaMethod member)
        {
            var parameterTypes = member.Parameters.Select(i => system.TypeAsSignatureType(i)).ToList();
            if (!system.IsStatic(member))
                parameterTypes.Insert(0, system.GetClrType(member.DeclaringType));

            return new(type.DefineMethod(name, MethodAttributes.Public | MethodAttributes.Static, system.TypeAsSignatureType(member.ReturnType), parameterTypes.ToArray()).GetILGenerator());
        }

        MethodInfo getMethod(string name)
        {
            // the JIT refuses a method whose instructions don't fit together
            var method = clrType.GetMethod(name)!;
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
            return method;
        }
    }

    /// <summary>
    /// Compiles a method.
    /// </summary>
    /// <param name="flags"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <param name="writeCode"></param>
    /// <param name="maxStack"></param>
    /// <param name="maxLocals"></param>
    /// <returns></returns>
    private protected CompiledMethod Compile(AccessFlag flags, string name, string descriptor, Action<CodeBuilder, MethodTables> writeCode, int maxStack = TestMethodDefinition.DefaultSize, int maxLocals = TestMethodDefinition.DefaultSize) => CompileAll(new TestMethodDefinition(flags, name, descriptor, writeCode, maxStack, maxLocals)).Single();

    /// <summary>
    /// Compiles a static method.
    /// </summary>
    /// <param name="descriptor"></param>
    /// <param name="writeCode"></param>
    /// <param name="maxStack"></param>
    /// <param name="maxLocals"></param>
    /// <returns></returns>
    private protected CompiledMethod Compile(string descriptor, Action<CodeBuilder, MethodTables> writeCode, int maxStack = TestMethodDefinition.DefaultSize, int maxLocals = TestMethodDefinition.DefaultSize) => Compile(AccessFlag.Static, "m", descriptor, writeCode, maxStack, maxLocals);

    /// <summary>
    /// Compiles a static method without exception handlers and stack map frames.
    /// </summary>
    /// <param name="descriptor"></param>
    /// <param name="writeCode"></param>
    /// <param name="maxStack"></param>
    /// <param name="maxLocals"></param>
    /// <returns></returns>
    private protected CompiledMethod Compile(string descriptor, Action<CodeBuilder> writeCode, int maxStack = TestMethodDefinition.DefaultSize, int maxLocals = TestMethodDefinition.DefaultSize) => Compile(descriptor, (code, _) => writeCode(code), maxStack, maxLocals);

}
