using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Java stack traces with methods of interfaces that are compiled at run time.
/// </summary>
[TestClass]
public class InterfaceStackTraceTests
{

    /// <summary>
    /// Interfaces with methods that always throw. .NET never inlines such a method, so each has its own stack frame.
    /// </summary>
    const string Source = """
        public class Lines {

            interface Hidden {
                default void inHidden() {
                    throw new IllegalStateException();
                }
            }

            public interface Visible extends Hidden {
                default void inDefault() {
                    throw new IllegalStateException();
                }

                default void afterAnotherLine() {
                    System.nanoTime();
                    throw new IllegalStateException();
                }

                static void inStatic() {
                    throw new IllegalStateException();
                }

                default void inLambda() {
                    Runnable r = () -> {
                        this.hashCode();
                        throw new IllegalStateException();
                    };
                    r.run();
                }
            }

            public static class Implementation implements Visible {
            }

        }
        """;

    /// <summary>
    /// The method that throws is the first element of the stack trace, with its Java name and the line that throws. A
    /// lambda that uses <c>this</c> is a private instance method of the interface.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="expected">What HotSpot 8 shows for the same source.</param>
    [TestMethod]
    [DataRow("inDefault", "Lines$Visible.inDefault(Lines.java:11)")]
    [DataRow("afterAnotherLine", "Lines$Visible.afterAnotherLine(Lines.java:16)")]
    [DataRow("inHidden", "Lines$Hidden.inHidden(Lines.java:5)")]
    [DataRow("inStatic", "Lines$Visible.inStatic(Lines.java:20)")]
    [DataRow("inLambda", "Lines$Visible.lambda$inLambda$0(Lines.java:26)")]
    public void ShowsLineNumber(string name, string expected)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit("Lines", Source)]);
        compiler.Compile();

        var instance = compiler.GetClass("Lines$Implementation").newInstance();
        var method = compiler.GetClass("Lines$Visible").getMethod(name);
        method.setAccessible(true);
        method.Invoking(i => i.invoke(instance))
            .Should().Throw<java.lang.reflect.InvocationTargetException>().Which.getCause()
            .Should().BeOfType<java.lang.IllegalStateException>().Which.getStackTrace()[0].toString()
            .Should().Be(expected);
    }

}
