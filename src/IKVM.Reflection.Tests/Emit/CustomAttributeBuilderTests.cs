using System.Collections.Generic;
using System.Linq;

using FluentAssertions;

using IKVM.Reflection.Emit;

using Xunit;

namespace IKVM.Reflection.Tests.Emit;

/// <summary>
/// Tests for <see cref="CustomAttributeBuilder"/>.
/// </summary>
public class CustomAttributeBuilderTests
{

    /// <summary>
    /// Checks that array arguments are written with their elements: a byte array, which is written in one call, an
    /// object array and an array of another value type.
    /// </summary>
    /// <param name="tfm">The target framework whose reference assemblies are loaded.</param>
    [Theory]
    [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
    public void WritesArrayArguments(string tfm)
    {
        using var u = TestUniverse.Create(tfm);
        var assembly = u.DefineAssembly();
        var module = assembly.DefineDynamicModule("Test", "Test.dll", false);

        var attribute = module.DefineType("ArraysAttribute", TypeAttributes.Public, u.Import(typeof(System.Attribute)));
        var constructor = attribute.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [u.Import(typeof(byte[])), u.Import(typeof(string[])), u.Import(typeof(int[]))]);
        var il = constructor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, u.Import(typeof(System.Attribute)).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)!);
        il.Emit(OpCodes.Ret);
        attribute.CreateType();

        var type = module.DefineType("Subject", TypeAttributes.Public);
        type.SetCustomAttribute(new CustomAttributeBuilder(constructor, [new byte[] { 0, 1, 127, 128, 255 }, new[] { "a", null, "b" }, new[] { 1, -2 }]));
        type.CreateType();
        assembly.Save("Test.dll");

        var arguments = u.VerifyAndLoad("Test.dll").GetType("Subject")!.GetCustomAttributesData().Single().ConstructorArguments;
        object?[] Values(int index) => ((IEnumerable<System.Reflection.CustomAttributeTypedArgument>)arguments[index].Value!).Select(i => i.Value).ToArray();
        Values(0).Should().Equal((byte)0, (byte)1, (byte)127, (byte)128, (byte)255);
        Values(1).Should().Equal(new object?[] { "a", null, "b" });
        Values(2).Should().Equal(1, -2);
    }

}
