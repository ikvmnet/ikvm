using System.Linq;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using java.lang.invoke;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests calls of methods that reflection or a method handle has used before. For those the runtime has looked up the finished .NET method. Other methods it
/// only knows by their <see cref="MethodBuilder"/>.
/// </summary>
[TestClass]
public class ResolvedMethodTests
{

    /// <summary>
    /// A class whose objects are made by a builder, which the class itself uses as well.
    /// </summary>
    const string ProductSource = """
        public class Product {

            public static Product create() {
                return new Builder().build();
            }

            public static class Builder {

                public Product build() {
                    return new Product();
                }

            }

        }
        """;

    /// <summary>
    /// Methods that the runtime calls in different ways. The class in their signatures isn't used by anything else.
    /// </summary>
    const string CalleeSource = """
        class Unused {
        }

        interface Interface {

            Unused abstractMethod(Unused argument);

            default Unused defaultMethod(Unused argument) {
                return argument;
            }

        }

        abstract class Callee implements Interface {

            static Unused staticMethod(Unused argument) {
                return argument;
            }

            Unused virtualMethod(Unused argument) {
                return argument;
            }

        }

        class Constructed {

            final Unused argument;

            Constructed(Unused argument) {
                this.argument = argument;
            }

        }
        """;

    /// <summary>
    /// Compiles Java source code.
    /// </summary>
    /// <param name="name">The name of the source file.</param>
    /// <param name="source">The source code.</param>
    /// <returns>The compiler, from which the test gets the classes. No other test has used them.</returns>
    static InMemoryCompiler Compile(string name, string source)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(name, source)]);
        compiler.Compile();
        return compiler;
    }

    /// <summary>
    /// Looks up the finished .NET method, as reflection and method handles do before they call it.
    /// </summary>
    /// <param name="type">The class of the method.</param>
    /// <param name="name">The name of the method.</param>
    static void Resolve(RuntimeJavaType type, string name)
    {
        var method = type.GetMethods().Single(i => i.Name == name);

        type.Finish();
        method.Link();
        method.ResolveMethod();
    }

    /// <summary>
    /// Checks that the runtime hasn't finished a class yet.
    /// </summary>
    /// <param name="type">The class.</param>
    static void ShouldNotBeFinished(RuntimeJavaType type)
    {
        (type.TypeAsTBD is TypeBuilder).Should().BeTrue("nobody has used the class {0}", type.Name);
    }

    /// <summary>
    /// A method that has been looked up exists twice, and the caller says which one it needs. Before that, there is no baked method to return.
    /// </summary>
    [TestMethod]
    public void GetMethodReturnsWantedVersion()
    {
        var type = RuntimeJavaType.FromClass(Compile("Callee", CalleeSource).GetClass("Callee"));
        var method = type.GetMethods().Single(i => i.Name == "staticMethod");

        type.Finish();
        method.Link();
        method.GetMethod().Should().BeAssignableTo<MethodBuilder>();
        method.GetMethod(baked: false).Should().BeAssignableTo<MethodBuilder>();
        method.Invoking(i => i.GetMethod(baked: true)).Should().Throw<InternalException>();

        method.ResolveMethod();
        method.GetMethod().Should().NotBeAssignableTo<MethodBuilder>();
        method.GetMethod(baked: false).Should().BeAssignableTo<MethodBuilder>();
        method.GetMethod(baked: true).Should().BeSameAs(method.GetMethod());
    }

    /// <summary>
    /// To return the result, the runtime has to compile its class, and that class calls the same method.
    /// </summary>
    [TestMethod]
    public void ReflectionCanBeFirstToUseBuilder()
    {
        var compiler = Compile("Product", ProductSource);
        var builder = compiler.GetClass("Product$Builder");

        var product = builder.getMethod("build").invoke(builder.newInstance());
        compiler.GetClass("Product").isInstance(product).Should().BeTrue();
    }

    /// <summary>
    /// To create the handle, the runtime has to compile the class that the method returns, and that class calls the same method.
    /// </summary>
    [TestMethod]
    public void MethodHandleCanBeFirstToUseBuilder()
    {
        var compiler = Compile("Product", ProductSource);
        var builder = compiler.GetClass("Product$Builder");

        var product = MethodHandles.publicLookup().unreflect(builder.getMethod("build")).invokeWithArguments(builder.newInstance());
        compiler.GetClass("Product").isInstance(product).Should().BeTrue();
    }

    /// <summary>
    /// While the code of a class is written, the runtime must not finish others: another thread may be finishing them, and wait for this one.
    /// </summary>
    /// <param name="className">The class of the method.</param>
    /// <param name="methodName">The name of the method.</param>
    /// <param name="call">The call in Java.</param>
    [TestMethod]
    [DataRow("Callee", "staticMethod", "Callee.staticMethod(argument)")]
    [DataRow("Callee", "virtualMethod", "callee.virtualMethod(argument)")]
    [DataRow("Callee", "abstractMethod", "callee.abstractMethod(argument)")]
    [DataRow("Callee", "defaultMethod", "super.defaultMethod(argument)")]
    [DataRow("Interface", "defaultMethod", "((Interface)callee).defaultMethod(argument)")]
    [DataRow("Constructed", "<init>", "new Constructed(argument).argument")]
    public void CallDoesNotFinishTypesOfSignature(string className, string methodName, string call)
    {
        var compiler = Compile("Caller", CalleeSource + $$"""

            public class Caller extends Callee {

                public Unused abstractMethod(Unused argument) {
                    return argument;
                }

                public boolean call() {
                    Unused argument = new Unused();
                    Callee callee = this;
                    return {{call}} == argument;
                }

            }
            """);

        Resolve(RuntimeJavaType.FromClass(compiler.GetClass(className)), methodName);

        var caller = compiler.GetClass("Caller");
        RuntimeJavaType.FromClass(caller).Finish();
        ShouldNotBeFinished(RuntimeJavaType.FromClass(compiler.GetClass("Unused")));

        caller.getMethod("call").invoke(caller.newInstance()).Should().Be(java.lang.Boolean.TRUE);
    }

    /// <summary>
    /// Code that creates a delegate of a type written in Java refers to the method of its nested interface, although Java doesn't call that method there.
    /// </summary>
    [TestMethod]
    public void NewDelegateDoesNotFinishTypesOfSignature()
    {
        var type = new TestDelegateType(DelegateKind.JavaDynamic, "(LUnused;)V");
        var unused = new TestClassBuilder("Unused").Load(type.Loader);

        var caller = new TestClassBuilder("Caller");
        caller.AddMethod("create", $"(L{type.InterfaceName};)L{type.Name};", 3, 1, (code, handlers) => code
            .New(caller.Class(type.Name))
            .Dup()
            .Aload0()
            .InvokeSpecial(caller.Constants.GetOrAddMethodref(type.Name, "<init>", type.ConstructorSignature))
            .Areturn());

        Resolve(RuntimeJavaType.FromClass(type.DelegateClass), "<init>");
        var create = caller.Load(type.Loader).GetRuntimeType().GetMethod("create");
        ShouldNotBeFinished(unused.Type);

        type.ShouldCallTarget(create.Invoke(null, [type.Target]));
    }

}
