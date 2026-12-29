using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Runtime;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Checks that the .NET types and methods of <see cref="FakeContext"/> are those of the runtime.
/// </summary>
[TestClass]
public class FakeContextTests
{

    /// <summary>
    /// Gets the fake type for a type that the runtime uses.
    /// </summary>
    static FakeClrType ToFake(Type type)
    {
        if (type.IsByRef)
            return ToFake(type.GetElementType()).MakeByRefType();
        if (type.IsArray)
            return ToFake(type.GetElementType()).MakeArrayType();
        if (type.IsGenericParameter)
            return FakeClrType.MethodParameter;
        if (type.IsGenericType && type.IsGenericTypeDefinition == false)
            return ToFake(type.GetGenericTypeDefinition()).MakeGenericType(ToFake(type.GetGenericArguments().Single()));
        if (FakeClrType.Keywords.ContainsKey(type.FullName))
            return FakeClrType.BuiltIn(type.FullName);

        var name = type.FullName.Replace('+', '/');
        return type.IsValueType ? FakeClrType.ValueType(name) : FakeClrType.Class(name);
    }

    /// <summary>
    /// Gets the fake method for a method that the runtime uses.
    /// </summary>
    static FakeClrMethod ToFake(MethodBase methodBase)
    {
        var method = (MethodInfo)methodBase;
        var definition = method.IsGenericMethod ? method.GetGenericMethodDefinition() : method;
        var parameterTypes = definition.GetParameters().Select(i => ToFake(i.ParameterType)).ToArray();
        var fake = method.IsStatic
            ? FakeClrMethod.Static(ToFake(definition.ReturnType), ToFake(method.DeclaringType), method.Name, parameterTypes)
            : FakeClrMethod.Instance(ToFake(definition.ReturnType), ToFake(method.DeclaringType), method.Name, parameterTypes);

        return method.IsGenericMethod ? fake.MakeGenericMethod(ToFake(method.GetGenericArguments().Single())) : fake;
    }

    /// <summary>
    /// The .NET type of each Java type is the one that the runtime uses for it, both in signatures and on the stack.
    /// </summary>
    [TestMethod]
    public void TypesOfJavaTypesAreThoseOfTheRuntime()
    {
        var runtime = JVM.Context.TypeSystem;
        foreach (var entry in new FakeContext().ClrTypes)
        {
            var type = runtime.GetReturnTypeFromSignature(runtime.TypeOfJavaLangObject, "()" + entry.Key.SignatureName, LoadMode.Link);
            entry.Value.Should().Be(ToFake(runtime.TypeAsSignatureType(type)));
            entry.Value.Should().Be(ToFake(runtime.TypeAsLocalOrStackType(type)));
        }
    }

    /// <summary>
    /// Every <see cref="CoreType"/> is the same type as in the runtime.
    /// </summary>
    [TestMethod]
    public void CoreTypesAreThoseOfTheRuntime()
    {
        var runtime = JVM.Context.TypeSystem;
        foreach (CoreType type in Enum.GetValues(typeof(CoreType)))
            new FakeContext().GetCoreType(type).Should().Be(ToFake(runtime.GetCoreType(type)));
    }

    /// <summary>
    /// Every <see cref="HelperMethod"/> and <see cref="GenericHelperMethod"/> is the same method as in the runtime,
    /// with the same signature.
    /// </summary>
    [TestMethod]
    public void HelperMethodsAreThoseOfTheRuntime()
    {
        var runtime = JVM.Context.TypeSystem;
        foreach (HelperMethod method in Enum.GetValues(typeof(HelperMethod)))
            new FakeContext().GetHelperMethod(method).Should().Be(ToFake(runtime.GetHelperMethod(method)));

        foreach (GenericHelperMethod method in Enum.GetValues(typeof(GenericHelperMethod)))
        {
            // most of them take a delegate type
            var typeArgument = method is GenericHelperMethod.MapException or GenericHelperMethod.AnewarrayGhost ? typeof(Exception) : typeof(Action);
            new FakeContext().GetHelperMethod(method, ToFake(typeArgument)).Should().Be(ToFake(runtime.GetHelperMethod(method, typeArgument)));
        }
    }

    /// <summary>
    /// The types and methods that <see cref="FakeCodeEmitter"/> uses for instructions of its own are those of the
    /// runtime's <see cref="CodeEmitter"/>.
    /// </summary>
    [TestMethod]
    public void CodeEmitterOperandsAreThoseOfTheRuntime()
    {
        var fake = new FakeCodeEmitter();
        var runtime = JVM.Context.CodeEmitterFactory.Create(new DynamicMethod("operands", typeof(void), Type.EmptyTypes));
        fake.Int64Type.Should().Be(ToFake(runtime.Int64Type));
        fake.SingleType.Should().Be(ToFake(runtime.SingleType));
        fake.DoubleType.Should().Be(ToFake(runtime.DoubleType));
        fake.ObjectToStringMethod.Should().Be(ToFake(runtime.ObjectToStringMethod));
        fake.MonitorEnterMethod.Should().Be(ToFake(runtime.MonitorEnterMethod));
        fake.MonitorExitMethod.Should().Be(ToFake(runtime.MonitorExitMethod));
        fake.MemoryBarrierMethod.Should().Be(ToFake(runtime.MemoryBarrierMethod));
    }

}
