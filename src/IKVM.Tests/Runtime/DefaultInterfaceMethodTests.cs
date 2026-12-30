using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    [TestClass]
    public class DefaultInterfaceMethodTests
    {

        [TestMethod]
        public void ShouldResolveOverlappingDefaultImplementation()
        {
            var code = @"

public class TestClass {

    public static interface CommandInteractionPayload {

        int getValue();

    }

    public static interface CommandInteraction extends CommandInteractionPayload {

    }

    public static interface CommandInteractionPayloadMixin extends CommandInteractionPayload {

        @Override
        default int getValue() {
            return 1;
        }

    }

    public static class CommandInteractionImpl implements CommandInteraction, CommandInteractionPayloadMixin {
        
    }

    public static interface SlashCommandInteraction extends CommandInteraction {

    }

    public static class SlashCommandInteractionImpl extends CommandInteractionImpl implements SlashCommandInteraction {
        
    }

}

";
            var unit = new InMemoryCodeUnit("TestClass", code);
            var compiler = new InMemoryCompiler(new[] { unit });
            compiler.Compile();

            var clazz = compiler.GetClass("TestClass$SlashCommandInteractionImpl");
            var ctor = clazz.getConstructor();
            dynamic test = ctor.newInstance(System.Array.Empty<object>());
            ((int)test.getValue()).Should().Be(1);
        }

        /// <summary>
        /// Interfaces that extend one that isn't public. Each of them has a copy of the method that it inherits from there.
        /// </summary>
        static readonly InMemoryCodeUnit[] InterfacesWithCopies =
        [
            new("library.Hidden", "package library; interface Hidden { default String greet() { return \"hi\"; } }"),
            new("library.First", "package library; public interface First extends Hidden { }"),
            new("library.Second", "package library; public interface Second extends Hidden { }"),
            new("library.Polite", "package library; public interface Polite extends Hidden { default String greet() { return \"good morning\"; } }"),
            new("library.Both", "package library; public interface Both extends Hidden, Polite { }"),
            new("library.FirstBase", "package library; public class FirstBase implements First { }"),
            new("library.HiddenAbstract", "package library; interface HiddenAbstract { String greet(); }"),
            new("library.Abstract", "package library; public interface Abstract extends HiddenAbstract { }"),
            new("library.Loud", "package library; public interface Loud extends HiddenAbstract { default String greet() { return \"HELLO\"; } }"),
        ];

        /// <summary>
        /// The copy of a method isn't another method. So it is in no conflict with a more specific one, in whatever order a class names its interfaces.
        /// </summary>
        /// <param name="host"></param>
        /// <param name="expected"></param>
        [TestMethod]
        [DataRow("class Host implements First, Second", "hi")]
        [DataRow("class Host implements First, Polite", "good morning")]
        [DataRow("class Host implements Polite, First", "good morning")]
        [DataRow("class Host implements Both", "good morning")]
        [DataRow("class Host extends FirstBase implements Polite, Second", "good morning")]
        [DataRow("class Host implements Abstract, Loud", "HELLO")]
        [DataRow("class Host implements Loud, Abstract", "HELLO")]
        public void ShouldInheritMostSpecificMethodInAnyOrder(string host, string expected)
        {
            var source = $$"""package application; import library.*; public {{host}} { public static String call() { return new Host().greet(); } }""";
            var compiler = new InMemoryCompiler([.. InterfacesWithCopies, new InMemoryCodeUnit("application.Host", source)]);
            compiler.Compile();
            compiler.GetClass("application.Host").getMethod("call").invoke(null).Should().Be(expected);
        }

    }

}
