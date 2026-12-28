using System.IO;

using FluentAssertions;

using Xunit;

namespace IKVM.Reflection.Tests
{

    /// <summary>
    /// Tests for <see cref="Module"/>.
    /// </summary>
    public class ModuleTests
    {

        /// <summary>
        /// The namespace of the fixture types, with a trailing dot.
        /// </summary>
        const string Ns = "IKVM.Reflection.Tests.Fixture.";

        /// <summary>
        /// Checks that <see cref="Module.GetType(string, bool, bool)"/> finds the types of the fixture module by name and
        /// returns <see langword="null"/> for names it does not define. Plain names are looked up without the type name
        /// parser, so these cover the names that take that path and the ones that must still be left to the parser, which
        /// decides the expected results.
        /// </summary>
        /// <param name="name">The type name to look up.</param>
        /// <param name="expected">The full name of the type that is found, or <see langword="null"/> for none.</param>
        [Theory]
        [InlineData(Ns + "AttributedClass", Ns + "AttributedClass")]
        [InlineData(Ns + "GenericClass`1", Ns + "GenericClass`1")]
        [InlineData(Ns + "GenericClass`1+NestedInGeneric", Ns + "GenericClass`1+NestedInGeneric")]
        [InlineData(Ns + "AttributedClass[]", Ns + "AttributedClass[]")]
        [InlineData(" " + Ns + "AttributedClass", Ns + "AttributedClass")]
        [InlineData(Ns + "NoSuchType", null)]
        [InlineData(Ns + "NoSuchType+Nested", null)]
        [InlineData(Ns + "GenericClass`1+NoSuchNested", null)]
        [InlineData("+" + Ns + "AttributedClass", null)]
        [InlineData(Ns + "AttributedClass+", null)]
        [InlineData(Ns + "GenericClass`1++NestedInGeneric", null)]
        [InlineData("System.Object", null)]
        [InlineData("", null)]
        public void GetTypeFindsTypesOfModule(string name, string expected)
        {
            using var u = TestUniverse.Create(Fixture.HostTargetFramework);
            var module = u.Universe.LoadFile(Fixture.GetAssemblyPath(Fixture.HostTargetFramework)).ManifestModule;

            module.GetType(name, false, false)?.FullName.Should().Be(expected);
            if (expected == null)
                module.GetType(name, false, false).Should().BeNull();
        }

        /// <summary>
        /// Checks that a type which the module only forwards is found by its full name, and so is a type without a
        /// namespace. Both are among the names that a lookup is tested against before the name is split.
        /// </summary>
        [Fact]
        public void GetTypeFindsForwardedTypesAndTypesWithoutNamespace()
        {
            using var u = TestUniverse.Create(Fixture.HostTargetFramework);
            var fixture = u.Universe.LoadFile(Fixture.GetAssemblyPath(Fixture.HostTargetFramework)).ManifestModule;
            fixture.GetType("System.Collections.Generic.List`1", false, false)!.FullName.Should().Be("System.Collections.Generic.List`1");

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", false);
            module.DefineType("Global", TypeAttributes.Public).CreateType();
            module.DefineType("Some.Global", TypeAttributes.Public).CreateType();
            assembly.Save("Test.dll");

            using var reader = TestUniverse.Create(Fixture.HostTargetFramework);
            var read = reader.Universe.LoadFile(Path.Combine(u.TempPath, "Test.dll")).ManifestModule;
            read.GetType("Global", false, false)!.FullName.Should().Be("Global");
            read.GetType("Some.Global", false, false)!.FullName.Should().Be("Some.Global");
            read.GetType(".Global", false, false).Should().BeNull();
        }

    }

}
