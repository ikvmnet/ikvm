using System;
using System.Reflection;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Dynamic call sites and host classes. The second compiler does here what HotSpot does, the first one doesn't.
/// </summary>
[TestClass]
public class Compiler2CallSiteTests
{

    /// <summary>
    /// The descriptors of the parameters that every bootstrap method has.
    /// </summary>
    const string FixedParameters = "Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;";

    static UseCompiler2 compiler;

    /// <summary>
    /// Turns the second compiler on.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context) => compiler = new UseCompiler2();

    /// <summary>
    /// Turns it off again.
    /// </summary>
    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup() => compiler.Dispose();

    /// <summary>
    /// Creates a class with a bootstrap method that counts its calls. Every call site that it links returns the text "linked".
    /// </summary>
    /// <param name="name"></param>
    /// <param name="flags">The flags of the bootstrap method, besides public and static.</param>
    /// <param name="parameters">The descriptors of its parameters after those that every bootstrap method has.</param>
    /// <param name="arguments">The strings that it gets in addition.</param>
    /// <returns></returns>
    static TestClassBuilder CreateClass(string name, AccessFlag flags, string parameters, params string[] arguments)
    {
        var c = new TestClassBuilder(name, AccessFlag.Public | AccessFlag.Super, 52);
        c.AddField(AccessFlag.Public | AccessFlag.Static, "calls", "I");

        var calls = c.Constants.GetOrAddFieldref(name, "calls", "I");
        var descriptor = $"({FixedParameters}{parameters})Ljava/lang/invoke/CallSite;";
        c.AddMethod(AccessFlag.Public | AccessFlag.Static | flags, "bootstrap", descriptor, 4, 8, (code, handlers) => code
            .GetStatic(calls).Iconst1().Iadd().PutStatic(calls)
            .New(c.Class("java/lang/invoke/ConstantCallSite")).Dup()
            .Ldc(c.Class("java/lang/String")).Ldc(c.Constants.GetOrAddString("linked"))
            .InvokeStatic(c.Constants.GetOrAddMethodref("java/lang/invoke/MethodHandles", "constant", "(Ljava/lang/Class;Ljava/lang/Object;)Ljava/lang/invoke/MethodHandle;"))
            .InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/invoke/ConstantCallSite", "<init>", "(Ljava/lang/invoke/MethodHandle;)V"))
            .Areturn());

        c.Attributes.BootstrapMethods(e => e.Method(c.Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeStatic, c.Constants.GetOrAddMethodref(name, "bootstrap", descriptor)), a =>
        {
            foreach (var argument in arguments)
                a.Constant(c.Constants.GetOrAddString(argument));
        }));

        c.AddMethod("call", "()Ljava/lang/String;", 1, 0, (code, handlers) => code.InvokeDynamic(c.Constants.GetOrAddInvokeDynamic(0, "site", "()Ljava/lang/String;"), 0, 0).Areturn());
        c.AddMethod("other", "()I", 1, 0, (code, handlers) => code.Iconst5().Ireturn());
        return c;
    }

    /// <summary>
    /// Calls a static method, and throws what it throws.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="arguments"></param>
    /// <returns></returns>
    static object Invoke(Type type, string name, params object[] arguments)
    {
        try
        {
            return type.GetMethod(name).Invoke(null, arguments);
        }
        catch (TargetInvocationException e)
        {
            throw e.InnerException;
        }
    }

    /// <summary>
    /// A bootstrap method that is declared with a variable number of arguments gets them in an array.
    /// </summary>
    /// <param name="number"></param>
    /// <param name="parameters"></param>
    /// <param name="arguments"></param>
    [TestMethod]
    [DataRow(0, "[Ljava/lang/String;", new string[0])]
    [DataRow(1, "[Ljava/lang/String;", new[] { "a", "b" })]
    [DataRow(2, "[Ljava/lang/Object;", new[] { "a", "b" })]
    [DataRow(3, "Ljava/lang/String;[Ljava/lang/String;", new[] { "a", "b", "c" })]
    public void VariableNumberOfArguments(int number, string parameters, string[] arguments)
    {
        Invoke(CreateClass("CallSiteVarArgs" + number, AccessFlag.VarArgs, parameters, arguments).Load().GetRuntimeType(), "call").Should().Be("linked");
    }

    /// <summary>
    /// Without the declaration the number of arguments has to be right, also if the last parameter is an array.
    /// </summary>
    /// <param name="number"></param>
    /// <param name="parameters"></param>
    /// <param name="arguments"></param>
    [TestMethod]
    [DataRow(0, "[Ljava/lang/String;", new string[0])]
    [DataRow(1, "[Ljava/lang/String;", new[] { "a", "b" })]
    [DataRow(2, "[Ljava/lang/Object;", new[] { "a", "b" })]
    [DataRow(3, "Ljava/lang/String;[Ljava/lang/String;", new[] { "a", "b", "c" })]
    public void ArrayWithoutVariableNumberOfArguments(int number, string parameters, string[] arguments)
    {
        var type = CreateClass("CallSiteArray" + number, 0, parameters, arguments).Load().GetRuntimeType();

        FluentActions.Invoking(() => Invoke(type, "call")).Should().Throw<java.lang.BootstrapMethodError>().Which.getCause().Should().BeOfType<java.lang.invoke.WrongMethodTypeException>();
    }

    /// <summary>
    /// The array for the arguments of a ghost interface is an array of this interface for Java, although it is one of objects for .NET.
    /// </summary>
    [TestMethod]
    public void VariableNumberOfArgumentsOfGhostInterface()
    {
        const string Descriptor = $"({FixedParameters}[Ljava/lang/CharSequence;)Ljava/lang/invoke/CallSite;";

        var c = new TestClassBuilder("CallSiteGhostArray", AccessFlag.Public | AccessFlag.Super, 52);
        c.AddMethod(AccessFlag.Public | AccessFlag.Static | AccessFlag.VarArgs, "bootstrap", Descriptor, 4, 4, (code, handlers) => code
            .New(c.Class("java/lang/invoke/ConstantCallSite")).Dup()
            .Ldc(c.Class("java/lang/Class")).Aload3().InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/Object", "getClass", "()Ljava/lang/Class;"))
            .InvokeStatic(c.Constants.GetOrAddMethodref("java/lang/invoke/MethodHandles", "constant", "(Ljava/lang/Class;Ljava/lang/Object;)Ljava/lang/invoke/MethodHandle;"))
            .InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/invoke/ConstantCallSite", "<init>", "(Ljava/lang/invoke/MethodHandle;)V"))
            .Areturn());
        c.Attributes.BootstrapMethods(e => e.Method(c.Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeStatic, c.Constants.GetOrAddMethodref(c.Name, "bootstrap", Descriptor)), a => a.Constant(c.Constants.GetOrAddString("text"))));
        c.AddMethod("call", "()Ljava/lang/Class;", 1, 0, (code, handlers) => code.InvokeDynamic(c.Constants.GetOrAddInvokeDynamic(0, "site", "()Ljava/lang/Class;"), 0, 0).Areturn());

        ((java.lang.Class)Invoke(c.Load().GetRuntimeType(), "call")).getName().Should().Be("[Ljava.lang.CharSequence;");
    }

    /// <summary>
    /// What the bootstrap method returns is no call site.
    /// </summary>
    /// <param name="returnType"></param>
    [TestMethod]
    [DataRow("V")]
    [DataRow("I")]
    [DataRow("J")]
    [DataRow("Ljava/lang/CharSequence;")]
    [DataRow("Ljava/lang/Object;")]
    public void ResultIsNoCallSite(string returnType)
    {
        var c = new TestClassBuilder("CallSiteResult" + returnType[0] + returnType.Length, AccessFlag.Public | AccessFlag.Super, 52);
        var descriptor = $"({FixedParameters}){returnType}";
        c.AddMethod("bootstrap", descriptor, 2, 3, (code, handlers) =>
        {
            switch (returnType[0])
            {
                case 'V':
                    code.Return();
                    break;
                case 'I':
                    code.Iconst5().Ireturn();
                    break;
                case 'J':
                    code.Lconst1().Lreturn();
                    break;
                default:
                    code.Aload1().Areturn();
                    break;
            }
        });
        c.Attributes.BootstrapMethods(e => e.Method(c.Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeStatic, c.Constants.GetOrAddMethodref(c.Name, "bootstrap", descriptor)), a => { }));
        c.AddMethod("call", "()V", 1, 0, (code, handlers) => code.InvokeDynamic(c.Constants.GetOrAddInvokeDynamic(0, "site", "()V"), 0, 0).Return());

        FluentActions.Invoking(() => Invoke(c.Load().GetRuntimeType(), "call")).Should().Throw<java.lang.BootstrapMethodError>().Which.getCause().Should().BeOfType<java.lang.ClassCastException>();
    }

    /// <summary>
    /// A class that is missing in the signature of the bootstrap method only matters when the call site is linked.
    /// </summary>
    [TestMethod]
    public void BootstrapMethodWithArrayOfMissingClass()
    {
        var type = CreateClass("CallSiteMissingClass", AccessFlag.VarArgs, "[Lmissing/Missing;").Load().GetRuntimeType();

        Invoke(type, "other").Should().Be(5);
        FluentActions.Invoking(() => Invoke(type, "call")).Should().Throw<java.lang.BootstrapMethodError>().Which.getCause().Should().BeOfType<java.lang.NoClassDefFoundError>();
    }

    /// <summary>
    /// The handler is copied after both try blocks, but the instruction in it has only one call site.
    /// </summary>
    [TestMethod]
    public void BootstrapMethodIsCalledOnceForCopiedHandler()
    {
        var c = CreateClass("CallSiteInHandler", 0, "");
        c.AddMethod("run", "(I)V", 2, 2, (code, handlers) =>
        {
            // the first block throws if the argument is 0, the second one always. Between them there is a call that isn't protected
            var first = code.Offset;
            code.Iconst1().Iload0().Idiv().Pop();
            var firstEnd = code.Offset;
            code.InvokeStatic(c.Constants.GetOrAddMethodref(c.Name, "other", "()I")).Pop();
            var second = code.Offset;
            code.Ldc(c.Constants.GetOrAddString("no number")).InvokeStatic(c.Constants.GetOrAddMethodref("java/lang/Integer", "parseInt", "(Ljava/lang/String;)I")).Pop();
            var secondEnd = code.Offset;
            code.Return();

            var handler = code.Offset;
            code.Astore1().InvokeDynamic(c.Constants.GetOrAddInvokeDynamic(0, "site", "()Ljava/lang/String;"), 0, 0).Pop().Aload1().Athrow();
            handlers.Add(((ushort)first, (ushort)firstEnd, (ushort)handler, ClassConstantHandle.Nil));
            handlers.Add(((ushort)second, (ushort)secondEnd, (ushort)handler, ClassConstantHandle.Nil));
        });

        var type = c.Load().GetRuntimeType();
        for (var i = 0; i < 2; i++)
        {
            FluentActions.Invoking(() => Invoke(type, "run", 0)).Should().Throw<DivideByZeroException>();
            FluentActions.Invoking(() => Invoke(type, "run", 1)).Should().Throw<java.lang.NumberFormatException>();
        }

        type.GetField("calls").GetValue(null).Should().Be(1);
    }

    /// <summary>
    /// A class from <c>Unsafe.defineAnonymousClass</c> can use the private fields of its host class.
    /// </summary>
    [TestMethod]
    public void PrivateFieldsOfHostClass()
    {
        var host = new TestClassBuilder("CallSiteFieldHost");
        host.AddDefaultConstructor();
        host.AddField(AccessFlag.Private, "value", "I");
        host.AddField(AccessFlag.Private | AccessFlag.Static, "total", "J");
        var hostClass = host.Load();

        var guest = new TestClassBuilder("CallSiteFieldGuest");
        var value = guest.Constants.GetOrAddFieldref(host.Name, "value", "I");
        var total = guest.Constants.GetOrAddFieldref(host.Name, "total", "J");
        guest.AddMethod("set", "(LCallSiteFieldHost;I)V", 2, 2, (code, handlers) => code.Aload0().Iload1().PutField(value).Return());
        guest.AddMethod("get", "(LCallSiteFieldHost;)I", 1, 1, (code, handlers) => code.Aload0().GetField(value).Ireturn());
        guest.AddMethod("setTotal", "(J)V", 2, 2, (code, handlers) => code.Lload0().PutStatic(total).Return());
        guest.AddMethod("getTotal", "()J", 2, 0, (code, handlers) => code.GetStatic(total).Lreturn());

        var theUnsafe = ((java.lang.Class)typeof(global::sun.misc.Unsafe)).getDeclaredField("theUnsafe");
        theUnsafe.setAccessible(true);
        var guestType = global::ikvm.runtime.Util.getRuntimeTypeFromClass(((global::sun.misc.Unsafe)theUnsafe.get(null)).defineAnonymousClass(hostClass.JavaClass, guest.ToArray(), null));

        var o = hostClass.JavaClass.newInstance();
        Invoke(guestType, "set", o, 19);
        Invoke(guestType, "get", o).Should().Be(19);
        Invoke(guestType, "setTotal", 5L);
        Invoke(guestType, "getTotal").Should().Be(5L);
    }

}
