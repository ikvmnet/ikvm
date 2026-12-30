using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Interfaces with methods that call a default method, without virtual dispatch, on an object that isn't known to be
/// <c>this</c>. javac doesn't write such calls, but the Kotlin compiler does, in the static methods <c>access$...$jd</c>
/// of an interface.
/// </summary>
[TestClass]
public class InterfaceInvokeSpecialTests
{

    /// <summary>
    /// The access flags of the interfaces.
    /// </summary>
    const AccessFlag PublicInterface = AccessFlag.Public | AccessFlag.Interface | AccessFlag.Abstract;

    /// <summary>
    /// The access flags of a public static method.
    /// </summary>
    const AccessFlag PublicStatic = AccessFlag.Public | AccessFlag.Static;

    /// <summary>
    /// The signature of the methods that tell by their result which of them was called.
    /// </summary>
    const string TextSignature = "()Ljava/lang/String;";

    /// <summary>
    /// Adds a public method that returns the given text and never uses <c>this</c>.
    /// </summary>
    /// <param name="c"></param>
    /// <param name="name"></param>
    /// <param name="text"></param>
    static void AddTextMethod(TestClassBuilder c, string name, string text)
    {
        c.AddMethod(AccessFlag.Public, name, TextSignature, 1, 1, (code, handlers) => code
            .LoadConstant(c.Constants.GetOrAddString(text))
            .Areturn());
    }

    /// <summary>
    /// Adds a method that takes an object of the interface and calls a method on it with invokespecial.
    /// </summary>
    /// <param name="c"></param>
    /// <param name="flags">The access flags of the new method.</param>
    /// <param name="name">The name of the new method.</param>
    /// <param name="owner">The interface that has the method to call.</param>
    /// <param name="target">The name of the method to call.</param>
    static void AddCallingMethod(TestClassBuilder c, AccessFlag flags, string name, string owner, string target)
    {
        c.AddMethod(flags, name, $"(L{c.Name};)Ljava/lang/String;", 1, 2, (code, handlers) => code
            .Aload((ushort)((flags & AccessFlag.Static) != 0 ? 0 : 1))
            .InvokeSpecial(c.Constants.GetOrAddInterfaceMethodref(owner, target, TextSignature))
            .Areturn());
    }

    /// <summary>
    /// Loads the interface <c>Base</c> and an interface or class <c>Derived</c> that overrides its default method. The
    /// static method <c>call</c> of <c>Derived</c> calls the one of <c>Base</c>.
    /// </summary>
    /// <param name="loader"></param>
    /// <param name="flags">The access flags of <c>Derived</c>.</param>
    /// <returns><c>Derived</c></returns>
    static LoadedClass LoadDerived(ByteArrayClassLoader loader, AccessFlag flags)
    {
        var b = new TestClassBuilder("Base", PublicInterface, 52);
        AddTextMethod(b, "name", "base interface");
        b.Load(loader);

        var d = new TestClassBuilder("Derived", flags, 52, "Base");
        AddTextMethod(d, "name", "derived");
        AddCallingMethod(d, PublicStatic, "call", "Base", "name");
        if ((flags & AccessFlag.Interface) == 0)
            d.AddDefaultConstructor();

        return d.Load(loader);
    }

    /// <summary>
    /// Creates an object of a class that implements the given interface and overrides its method <c>name</c>.
    /// </summary>
    /// <param name="loader"></param>
    /// <param name="interfaceName"></param>
    /// <returns></returns>
    static object CreateImplementation(ByteArrayClassLoader loader, string interfaceName)
    {
        var c = new TestClassBuilder("Implementation", AccessFlag.Public, 52, interfaceName);
        c.AddDefaultConstructor();
        AddTextMethod(c, "name", "class");
        return c.Load(loader).JavaClass.newInstance();
    }

    /// <summary>
    /// Calls the method with the given name through Java reflection, which also calls private methods.
    /// </summary>
    /// <param name="clazz"></param>
    /// <param name="name"></param>
    /// <param name="self">The object to call the method on, or <c>null</c> for a static method.</param>
    /// <param name="args"></param>
    /// <returns></returns>
    static object Invoke(LoadedClass clazz, string name, object self, params object[] args)
    {
        var method = clazz.JavaClass.getDeclaredMethods().Single(i => i.getName() == name);
        method.setAccessible(true);
        return method.invoke(self, args);
    }

    /// <summary>
    /// Every kind of method can make the call. The default method of the interface runs, although the class of the object
    /// overrides it.
    /// </summary>
    /// <param name="flags"></param>
    [TestMethod]
    [DataRow(AccessFlag.Public | AccessFlag.Static)]
    [DataRow(AccessFlag.Private | AccessFlag.Static)]
    [DataRow(AccessFlag.Public)]
    [DataRow(AccessFlag.Private)]
    public void CallsDefaultMethodOnAnotherObject(AccessFlag flags)
    {
        var loader = new ByteArrayClassLoader();
        var c = new TestClassBuilder("Named", PublicInterface, 52);
        AddTextMethod(c, "name", "interface");
        AddCallingMethod(c, flags, "call", "Named", "name");
        var named = c.Load(loader);

        var self = (flags & AccessFlag.Static) != 0 ? null : CreateImplementation(loader, "Named");
        var other = self ?? CreateImplementation(loader, "Named");
        Invoke(named, "call", self, other).Should().Be("interface");
    }

    /// <summary>
    /// An interface can also call the default methods of the interfaces it extends, and a class those of the interfaces it
    /// implements.
    /// </summary>
    /// <param name="flags">The access flags of the calling interface or class.</param>
    [TestMethod]
    [DataRow(PublicInterface)]
    [DataRow(AccessFlag.Public)]
    public void CallsInheritedDefaultMethod(AccessFlag flags)
    {
        var loader = new ByteArrayClassLoader();
        var derived = LoadDerived(loader, flags);
        var o = (flags & AccessFlag.Interface) != 0 ? CreateImplementation(loader, "Derived") : derived.JavaClass.newInstance();
        Invoke(derived, "call", null, o).Should().Be("base interface");
    }

    /// <summary>
    /// Each of the two methods has to run its own target, although both targets have the same signature.
    /// </summary>
    [TestMethod]
    public void CallsDefaultMethodsWithSameSignature()
    {
        var loader = new ByteArrayClassLoader();
        var c = new TestClassBuilder("Named", PublicInterface, 52);
        AddTextMethod(c, "first", "first");
        AddTextMethod(c, "second", "second");
        AddCallingMethod(c, PublicStatic, "callFirst", "Named", "first");
        AddCallingMethod(c, PublicStatic, "callSecond", "Named", "second");
        var named = c.Load(loader);

        var o = CreateImplementation(loader, "Named");
        Invoke(named, "callFirst", null, o).Should().Be("first");
        Invoke(named, "callSecond", null, o).Should().Be("second");
    }

    /// <summary>
    /// The methods of <c>java.lang.Object</c> can be called like that, too.
    /// </summary>
    [TestMethod]
    public void CallsMethodOfObject()
    {
        var loader = new ByteArrayClassLoader();
        var i = new TestClassBuilder("Hashed", PublicInterface, 52);
        i.AddMethod("call", "(LHashed;)I", 1, 1, (code, handlers) => code
            .Aload0()
            .InvokeSpecial(i.Constants.GetOrAddMethodref("java/lang/Object", "hashCode", "()I"))
            .Ireturn());
        var hashed = i.Load(loader);

        // Object.hashCode() is never negative
        var c = new TestClassBuilder("HashedImplementation", AccessFlag.Public, 52, "Hashed");
        c.AddDefaultConstructor();
        c.AddMethod(AccessFlag.Public, "hashCode", "()I", 1, 1, (code, handlers) => code.IconstM1().Ireturn());
        var o = c.Load(loader).JavaClass.newInstance();

        Invoke(hashed, "call", null, o).Should().Be(java.lang.Integer.valueOf(java.lang.System.identityHashCode(o)));
    }

    /// <summary>
    /// The default method returns the argument in the middle, which moves if one is lost or added on the way.
    /// </summary>
    /// <param name="type">The type of that argument.</param>
    [TestMethod]
    [DataRow("I")]
    [DataRow("J")]
    [DataRow("D")]
    [DataRow("[I")]
    [DataRow("Ljava/lang/CharSequence;")]
    public void PassesArguments(string type)
    {
        CodeBuilder Load(CodeBuilder code, ushort slot) => type switch
        {
            "I" => code.Iload(slot),
            "J" => code.Lload(slot),
            "D" => code.Dload(slot),
            _ => code.Aload(slot),
        };

        CodeBuilder Return(CodeBuilder code) => type switch
        {
            "I" => code.Ireturn(),
            "J" => code.Lreturn(),
            "D" => code.Dreturn(),
            _ => code.Areturn(),
        };

        object value = type switch
        {
            "I" => java.lang.Integer.valueOf(1),
            "J" => java.lang.Long.valueOf(2),
            "D" => java.lang.Double.valueOf(3),
            "[I" => new int[] { 4 },
            "Ljava/lang/CharSequence;" => "5",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

        var size = type is "J" or "D" ? 2 : 1;
        var c = new TestClassBuilder("Middle", PublicInterface, 52);
        c.AddMethod(AccessFlag.Public, "middle", $"(Ljava/lang/Object;{type}J){type}", 2, 6, (code, handlers) => Return(Load(code, 2)));
        c.AddMethod("call", $"(LMiddle;Ljava/lang/Object;{type}J){type}", 6, 6, (code, handlers) => Return(Load(code.Aload0().Aload1(), 2)
            .Lload((ushort)(2 + size))
            .InvokeSpecial(c.Constants.GetOrAddInterfaceMethodref("Middle", "middle", $"(Ljava/lang/Object;{type}J){type}"))));

        var loader = new ByteArrayClassLoader();
        var middle = c.Load(loader);
        Invoke(middle, "call", null, CreateImplementation(loader, "Middle"), "first", value, java.lang.Long.valueOf(6)).Should().Be(value);
    }

    /// <summary>
    /// The default method doesn't use <c>this</c>, so it would run without an exception if nothing checked the object.
    /// </summary>
    /// <param name="flags">The access flags of the calling interface or class.</param>
    [TestMethod]
    [DataRow(PublicInterface)]
    [DataRow(AccessFlag.Public)]
    public void ThrowsNullPointerExceptionForNull(AccessFlag flags)
    {
        LoadDerived(new ByteArrayClassLoader(), flags)
            .Invoking(i => Invoke(i, "call", null, new object[] { null }))
            .Should().Throw<java.lang.reflect.InvocationTargetException>().Which.getCause()
            .Should().BeOfType<java.lang.NullPointerException>();
    }

    /// <summary>
    /// The check for null is in a method that IKVM adds to the interface. In the stack trace that Java code sees, the
    /// exception comes from the method that makes the call.
    /// </summary>
    [TestMethod]
    public void NullPointerExceptionComesFromCallingMethod()
    {
        // .NET doesn't inline methods with that many parameters, so each of them has its own stack frame
        const int Count = 40;
        var signature = $"({new string('I', Count)})V";

        var c = new TestClassBuilder("Named", PublicInterface, 52);
        c.AddMethod(AccessFlag.Public, "name", signature, 0, Count + 1, (code, handlers) => code.Return());
        c.AddMethod("call", signature.Replace("(", "(LNamed;"), Count + 1, Count + 1, (code, handlers) =>
        {
            code.Aload0();
            for (ushort i = 1; i <= Count; i++)
                code.Iload(i);

            code.InvokeSpecial(c.Constants.GetOrAddInterfaceMethodref("Named", "name", signature)).Return();
        });

        var args = new object[] { null }.Concat(Enumerable.Repeat<object>(java.lang.Integer.valueOf(0), Count)).ToArray();
        c.Load().Invoking(i => Invoke(i, "call", null, args))
            .Should().Throw<java.lang.reflect.InvocationTargetException>().Which.getCause()
            .Should().BeOfType<java.lang.NullPointerException>().Which.getStackTrace()[0].getMethodName().Should().Be("call");
    }

}
