using System;
using System.Reflection;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.Java.Tests.Util;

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

    /// <summary>
    /// A class with a protected method.
    /// </summary>
    const string AnimalSource = """
        package other;

        public class Animal {

            protected String sound() { return "a sound"; }

        }
        """;

    /// <summary>
    /// A class of another package that creates a lambda for the method of its superclass, although it overrides it.
    /// </summary>
    const string DogSource = """
        import java.lang.invoke.*;
        import java.util.function.Supplier;

        public class Dog extends other.Animal {

            @Override
            protected String sound() { return "a bark"; }

            public static Object callSuper() throws Throwable {
                MethodHandles.Lookup lookup = MethodHandles.lookup();
                MethodType type = MethodType.methodType(String.class);
                MethodHandle method = lookup.findSpecial(other.Animal.class, "sound", type, Dog.class);
                CallSite site = LambdaMetafactory.metafactory(lookup, "get", MethodType.methodType(Supplier.class, Dog.class), MethodType.methodType(Object.class), method, type);
                return ((Supplier<?>) site.getTarget().invoke(new Dog())).get();
            }

        }
        """;

    /// <summary>
    /// The same for a method of java.lang.Object. That has to be the direct superclass, or the method handle names the class in between instead.
    /// </summary>
    const string CatSource = """
        import java.lang.invoke.*;
        import java.util.function.Supplier;

        public class Cat {

            @Override
            public String toString() { return "a cat"; }

            public static Object callSuper() throws Throwable {
                MethodHandles.Lookup lookup = MethodHandles.lookup();
                MethodType type = MethodType.methodType(String.class);
                MethodHandle method = lookup.findSpecial(Object.class, "toString", type, Cat.class);
                CallSite site = LambdaMetafactory.metafactory(lookup, "get", MethodType.methodType(Supplier.class, Cat.class), MethodType.methodType(Object.class), method, type);
                return ((Supplier<?>) site.getTarget().invoke(new Cat())).get();
            }

        }
        """;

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
    /// Creates a public class that extends another one and has a constructor.
    /// </summary>
    /// <param name="superclass"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    static TestClassBuilder CreateSubclass(string superclass, string name)
    {
        var c = TestClassBuilder.Extending(superclass, name);
        c.AddMethod(AccessFlag.Public, "<init>", "()V", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(c.Constants.GetOrAddMethodref(superclass, "<init>", "()V")).Return());
        return c;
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

        var guestType = hostClass.DefineAnonymousClass(guest);
        var o = hostClass.JavaClass.newInstance();
        Invoke(guestType, "set", o, 19);
        Invoke(guestType, "get", o).Should().Be(19);
        Invoke(guestType, "setTotal", 5L);
        Invoke(guestType, "getTotal").Should().Be(5L);
    }

    /// <summary>
    /// It can also use the protected members that its host class inherits from another package, if the constant names the class that declares them. What
    /// the host class can't use stays forbidden.
    /// </summary>
    /// <param name="objectType">The type of the object in the anonymous class. It is always an object of the host class.</param>
    [TestMethod]
    [DataRow("ProtectedHost")]
    [DataRow("other/ProtectedBase")]
    public void ProtectedMembersThatHostClassInherits(string objectType)
    {
        var loader = new ByteArrayClassLoader();
        var superclass = new TestClassBuilder("other/ProtectedBase");
        superclass.AddDefaultConstructor();
        superclass.AddField(AccessFlag.Protected, "value", "I");
        superclass.AddField(AccessFlag.Protected, "text", "Ljava/lang/CharSequence;");
        superclass.AddField(0, "hidden", "I");
        superclass.AddMethod(AccessFlag.Protected, "name", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Ldc(superclass.Constants.GetOrAddString("superclass")).Areturn());
        LoadedClass.Load(loader, "other.ProtectedBase", superclass.ToArray());

        var host = CreateSubclass(superclass.Name, "ProtectedHost");
        host.AddMethod(AccessFlag.Protected, "name", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Ldc(host.Constants.GetOrAddString("host")).Areturn());
        var hostClass = host.Load(loader);

        var guest = new TestClassBuilder("ProtectedGuest", AccessFlag.Public | AccessFlag.Super, 52);
        var value = guest.Constants.GetOrAddFieldref(superclass.Name, "value", "I");
        var text = guest.Constants.GetOrAddFieldref(superclass.Name, "text", "Ljava/lang/CharSequence;");
        var hidden = guest.Constants.GetOrAddFieldref(superclass.Name, "hidden", "I");
        var name = guest.Constants.GetOrAddMethodref(superclass.Name, "name", "()Ljava/lang/String;");
        guest.AddMethod("set", $"(L{objectType};I)V", 2, 2, (code, handlers) => code.Aload0().Iload1().PutField(value).Return());
        guest.AddMethod("get", $"(L{objectType};)I", 1, 1, (code, handlers) => code.Aload0().GetField(value).Ireturn());
        guest.AddMethod("setText", $"(L{objectType};Ljava/lang/String;)V", 2, 2, (code, handlers) => code.Aload0().Aload1().PutField(text).Return());
        guest.AddMethod("getText", $"(L{objectType};)Ljava/lang/Object;", 1, 1, (code, handlers) => code.Aload0().GetField(text).Areturn());
        guest.AddMethod("getHidden", $"(L{objectType};)I", 1, 1, (code, handlers) => code.Aload0().GetField(hidden).Ireturn());
        guest.AddMethod("call", $"(L{objectType};)Ljava/lang/String;", 1, 1, (code, handlers) => code.Aload0().InvokeVirtual(name).Areturn());

        // invokespecial is only allowed for an object of the host class
        guest.AddMethod("callSuper", "(LProtectedHost;)Ljava/lang/String;", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(name).Areturn());

        var guestType = hostClass.DefineAnonymousClass(guest);
        var o = hostClass.JavaClass.newInstance();
        Invoke(guestType, "set", o, 19);
        Invoke(guestType, "get", o).Should().Be(19);
        Invoke(guestType, "setText", o, "a text");
        Invoke(guestType, "getText", o).Should().Be("a text");
        Invoke(guestType, "call", o).Should().Be("host");
        Invoke(guestType, "callSuper", o).Should().Be("superclass");
        FluentActions.Invoking(() => Invoke(guestType, "getHidden", o)).Should().Throw<java.lang.IllegalAccessError>();
    }

    /// <summary>
    /// invokespecial calls the method that the superclass of the anonymous class has, on an object of the host class as well. If the object doesn't have that
    /// one, it is the method that the constant names. HotSpot would call the other one all the same, with an object of the wrong class.
    /// </summary>
    /// <param name="superclassName">The superclass of the anonymous class.</param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("java/lang/Object", "superclass")]
    [DataRow("SpecialHost", "host")]
    [DataRow("SpecialSibling", "superclass")]
    public void SuperclassOfAnonymousClassOverridesMethod(string superclassName, string expected)
    {
        var loader = new ByteArrayClassLoader();
        var superclass = CreateSubclass("java/lang/Object", "SpecialSuperclass");
        AddName(superclass, "superclass").Load(loader);
        AddName(CreateSubclass(superclass.Name, "SpecialSibling"), "sibling").Load(loader);
        var hostClass = AddName(CreateSubclass(superclass.Name, "SpecialHost"), "host").Load(loader);

        var guest = TestClassBuilder.Extending(superclassName, "SpecialGuest");
        guest.AddMethod("callSuper", "(LSpecialHost;)Ljava/lang/String;", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(guest.Constants.GetOrAddMethodref(superclass.Name, "name", "()Ljava/lang/String;")).Areturn());
        Invoke(hostClass.DefineAnonymousClass(guest), "callSuper", hostClass.JavaClass.newInstance()).Should().Be(expected);
    }

    /// <summary>
    /// On an object of its own, the anonymous class calls the method of its superclass, whether its host class has that one or not.
    /// </summary>
    [TestMethod]
    public void SuperclassOfAnonymousClassOverridesMethodOfOwnObject()
    {
        var loader = new ByteArrayClassLoader();
        var superclass = CreateSubclass("java/lang/Object", "SpecialSuperclass");
        AddName(superclass, "superclass").Load(loader);
        AddName(CreateSubclass(superclass.Name, "SpecialSibling"), "sibling").Load(loader);
        var hostClass = AddName(CreateSubclass(superclass.Name, "SpecialHost"), "host").Load(loader);

        var guest = CreateSubclass("SpecialSibling", "SpecialGuest");
        guest.AddMethod(AccessFlag.Public, "callSuper", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(guest.Constants.GetOrAddMethodref(superclass.Name, "name", "()Ljava/lang/String;")).Areturn());
        var type = hostClass.DefineAnonymousClass(guest);
        type.GetMethod("callSuper").Invoke(Activator.CreateInstance(type), []).Should().Be("sibling");
    }

    /// <summary>
    /// Adds a method that returns a text.
    /// </summary>
    /// <param name="builder"></param>
    /// <param name="text"></param>
    /// <returns>The builder.</returns>
    static TestClassBuilder AddName(TestClassBuilder builder, string text)
    {
        builder.AddMethod(AccessFlag.Public, "name", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Ldc(builder.Constants.GetOrAddString(text)).Areturn());
        return builder;
    }

    /// <summary>
    /// java.lang.Throwable has a clone and a finalize method of its own in .NET. The anonymous class can only call those of its own superclass, whether its
    /// host class is an exception or not.
    /// </summary>
    /// <param name="superclassName">The superclass of the anonymous class.</param>
    /// <param name="hostSuperclassName">The superclass of the host class.</param>
    [TestMethod]
    [DataRow("java/lang/Object", "java/lang/Exception")]
    [DataRow("java/lang/Exception", "java/lang/Object")]
    public void CloneAndFinalizeOfHostClass(string superclassName, string hostSuperclassName)
    {
        var hostClass = CreateSubclass(hostSuperclassName, "CloneHost").Load();
        var guest = TestClassBuilder.Extending(superclassName, "CloneGuest");
        guest.AddMethod("callClone", "(LCloneHost;)Ljava/lang/Object;", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(guest.Constants.GetOrAddMethodref("java/lang/Object", "clone", "()Ljava/lang/Object;")).Areturn());
        guest.AddMethod("callFinalize", "(LCloneHost;)V", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(guest.Constants.GetOrAddMethodref("java/lang/Object", "finalize", "()V")).Return());

        // the host class isn't Cloneable, so this comes from the method itself
        var guestType = hostClass.DefineAnonymousClass(guest);
        var o = hostClass.JavaClass.newInstance();
        FluentActions.Invoking(() => Invoke(guestType, "callClone", o)).Should().Throw<java.lang.CloneNotSupportedException>();
        Invoke(guestType, "callFinalize", o);
    }

    /// <summary>
    /// The JDK defines such a class for a lambda that a program creates with <c>LambdaMetafactory</c>. The class itself doesn't have the method of the
    /// superclass, but it has the one of java.lang.Object.
    /// </summary>
    [TestMethod]
    public void LambdaForMethodOfSuperclass()
    {
        var javac = new InMemoryCompiler([new InMemoryCodeUnit("other.Animal", AnimalSource), new InMemoryCodeUnit("Dog", DogSource), new InMemoryCodeUnit("Cat", CatSource)]);
        javac.Compile();

        Invoke(global::ikvm.runtime.Util.getRuntimeTypeFromClass(javac.GetClass("Dog")), "callSuper").Should().Be("a sound");
        Invoke(global::ikvm.runtime.Util.getRuntimeTypeFromClass(javac.GetClass("Cat")), "callSuper").Should().BeOfType<string>().Which.Should().StartWith("Cat@");
    }

    /// <summary>
    /// The host class can also inherit them from a class of the class library, which is in another .NET assembly.
    /// </summary>
    [TestMethod]
    public void ProtectedMembersThatHostClassInheritsFromClassLibrary()
    {
        const string ClassName = "java/util/Vector";

        var hostClass = CreateSubclass(ClassName, "ProtectedVectorHost").Load();
        var guest = new TestClassBuilder("ProtectedVectorGuest");
        var elementCount = guest.Constants.GetOrAddFieldref(ClassName, "elementCount", "I");
        var removeRange = guest.Constants.GetOrAddMethodref(ClassName, "removeRange", "(II)V");
        guest.AddMethod("count", "(LProtectedVectorHost;)I", 1, 1, (code, handlers) => code.Aload0().GetField(elementCount).Ireturn());
        guest.AddMethod("removeFirst", "(LProtectedVectorHost;)V", 3, 1, (code, handlers) => code.Aload0().Iconst0().Iconst1().InvokeVirtual(removeRange).Return());

        var guestType = hostClass.DefineAnonymousClass(guest);
        var vector = (java.util.Vector)hostClass.JavaClass.newInstance();
        vector.add("first");
        vector.add("second");
        Invoke(guestType, "count", vector).Should().Be(2);
        Invoke(guestType, "removeFirst", vector);
        vector.get(0).Should().Be("second");
        Invoke(guestType, "count", vector).Should().Be(1);
    }

}
