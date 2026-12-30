using System;
using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

[TestClass]
public class CodeEmitterTests
{

    static CodeEmitter Create() => JVM.Context.CodeEmitterFactory.Create(new DynamicMethod("CodeEmitterTests", typeof(void), Type.EmptyTypes));

    [TestMethod]
    public void TypeBuilderIsNotTheTypeItCreates()
    {
        var typeBuilder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("CodeEmitterTests"), AssemblyBuilderAccess.Run).DefineDynamicModule("CodeEmitterTests").DefineType("Created");
        var type = typeBuilder.CreateType();

        // Equals has another answer than the operator
        typeBuilder.Equals(type).Should().BeTrue();
        Create().IsSameType(typeBuilder, type).Should().BeFalse();
        Create().IsSameType(typeBuilder, typeBuilder).Should().BeTrue();
        Create().IsSameType(type, type).Should().BeTrue();
    }

    [TestMethod]
    public void EmitterIsReplayedOnce()
    {
        var il = Create();
        il.Emit(OpCodes.Ret);
        il.DoEmit();
        FluentActions.Invoking(il.DoEmit).Should().ThrowExactly<InvalidOperationException>();
    }

}
