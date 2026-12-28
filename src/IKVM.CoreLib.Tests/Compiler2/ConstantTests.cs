using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Constants that have to be resolved.
/// </summary>
[TestClass]
public class ConstantTests : CompilerTestBase
{

    /// <summary>
    /// The class of an array is known as well as that of its components. For a class that can't be loaded, the runtime looks when the code is executed.
    /// </summary>
    [TestMethod]
    public void Classes()
    {
        Compile("()V", code => code.Ldc(Class("Box")).Pop().Ldc(Class("[I")).Pop().Ldc(Class("Lost")).Pop().Return()).Cil.Should().Equal(
            "ldtoken Box",
            "call Type.GetTypeFromHandle",
            "pop",
            "ldtoken Int32[]",
            "call Type.GetTypeFromHandle",
            "pop",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A method type is kept in a field of the class. If one of its classes can't be loaded, it is created when the code is executed.
    /// </summary>
    [TestMethod]
    public void MethodTypes()
    {
        Version = ClassFormatVersion.Java8;
        Compile("()V", code => code.Ldc(Constants.GetOrAddMethodType("(I)J")).Pop().Ldc(Constants.GetOrAddMethodType("(LLost;)V")).Pop().Return()).Cil.Should().Equal(
            "ldsfld methodType",
            "pop",
            "ldsflda methodTypeCache2",
            "ldstr \"(LLost;)V\"",
            "call GetCallerID",
            "call DynamicLoadMethodType",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The runtime finds the method or the field for a method handle, and keeps the method handle in a field of the class.
    /// </summary>
    [TestMethod]
    public void MethodHandles()
    {
        Version = ClassFormatVersion.Java8;
        Compile("()V", code => code
            .Ldc(StaticMethodHandle("Lib", "get", "(I)I")).Pop()
            .Ldc(Constants.GetOrAddMethodHandle(MethodHandleKind.GetField, Field("Box", "count", "I"))).Pop()
            .Return()).Cil.Should().Equal(
            "ldsflda methodHandleCache",
            "ldc.i4 6",
            "ldstr \"Lib\"",
            "ldstr \"get\"",
            "ldstr \"(I)I\"",
            "call GetCallerID",
            "call DynamicLoadMethodHandle",
            "pop",
            "ldsflda methodHandleCache2",
            "ldc.i4 1",
            "ldstr \"Box\"",
            "ldstr \"count\"",
            "ldstr \"I\"",
            "call GetCallerID",
            "call DynamicLoadMethodHandle",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A class can have method handles for the protected methods of its superclass, and everybody can for <c>MethodHandle.invokeExact</c>.
    /// </summary>
    [TestMethod]
    public void MethodHandlesForSpecialMethods()
    {
        ClassName = "Derived";
        Version = ClassFormatVersion.Java8;
        Compile("()V", code => code
            .Ldc(Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeVirtual, Method("other/Base", "open", "()V"))).Pop()
            .Ldc(Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeVirtual, Method("java/lang/invoke/MethodHandle", "invokeExact", "(I)V"))).Pop()
            .Return()).Warnings.Should().BeEmpty();
    }

}
