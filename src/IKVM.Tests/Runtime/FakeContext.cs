using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

using IKVM.CoreLib.Diagnostics;
using IKVM.CoreLib.Tests.Linking;
using IKVM.Runtime;

namespace IKVM.Tests.Runtime;

/// <summary>
/// What <see cref="FakeCompilerSystem"/> compiles against: the Java types of the verifier's tests with their .NET types,
/// and a runtime context that is never booted, for the well-known .NET types and the code emitters.
/// </summary>
sealed class FakeContext
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public FakeContext()
    {
        Runtime = new RuntimeContext(new RuntimeContextOptions(), new NullDiagnosticHandler(), new JVM.Resolver(), false);
        ModuleBuilder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("FakeCompilerSystem"), AssemblyBuilderAccess.RunAndCollect).DefineDynamicModule("FakeCompilerSystem");
        ClrTypes = new()
        {
            [TestTypes.PrimitiveVoid] = typeof(void),
            [TestTypes.PrimitiveBoolean] = typeof(bool),
            [TestTypes.PrimitiveByte] = typeof(byte),
            [TestTypes.PrimitiveChar] = typeof(char),
            [TestTypes.PrimitiveShort] = typeof(short),
            [TestTypes.PrimitiveInt] = typeof(int),
            [TestTypes.PrimitiveLong] = typeof(long),
            [TestTypes.PrimitiveFloat] = typeof(float),
            [TestTypes.PrimitiveDouble] = typeof(double),
        };
    }

    /// <summary>
    /// Gets the type system that reads and verifies the class files.
    /// </summary>
    public TestJvmTypeSystem Jvm { get; } = new(false);

    /// <summary>
    /// Gets the runtime context.
    /// </summary>
    public RuntimeContext Runtime { get; }

    /// <summary>
    /// Gets the module to define the .NET types of classes in.
    /// </summary>
    public ModuleBuilder ModuleBuilder { get; }

    /// <summary>
    /// Gets the .NET types of the Java types, to which a test adds those of its classes.
    /// </summary>
    public Dictionary<TestJavaType, Type> ClrTypes { get; }

}
