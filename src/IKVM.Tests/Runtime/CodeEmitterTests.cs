using System;
using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for <see cref="CodeEmitter"/>, the code emitter that writes to an <see cref="ILGenerator"/>.
/// </summary>
[TestClass]
public class CodeEmitterTests
{

    /// <summary>
    /// Creates an emitter for the code of a dynamic method.
    /// </summary>
    static CodeEmitter Create() => JVM.Context.CodeEmitterFactory.Create(new DynamicMethod("CodeEmitterTests", typeof(void), Type.EmptyTypes));

    /// <summary>
    /// The emitter takes a type builder and the type that it creates for two different types. So does the '==' operator
    /// of <see cref="Type"/>, but not its 'Equals'.
    /// </summary>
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

    /// <summary>
    /// An emitter writes its code once, and throws an exception if it is asked to do so again.
    /// </summary>
    [TestMethod]
    public void EmitterIsReplayedOnce()
    {
        var il = Create();
        il.Emit(OpCodes.Ret);
        il.DoEmit();
        FluentActions.Invoking(il.DoEmit).Should().ThrowExactly<InvalidOperationException>();
    }

}
