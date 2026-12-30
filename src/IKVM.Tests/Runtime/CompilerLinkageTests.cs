using System;
using System.Reflection;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Runs instructions that name something that isn't there, or that may not be used like this. The error comes when the
/// instruction is reached and not before, and it is the one that HotSpot throws.
/// </summary>
[TestClass]
public class CompilerLinkageTests
{

    const string Target = "LinkageTarget";
    const string Abstract = "LinkageAbstract";
    const string Face = "LinkageFace";
    const string Hidden = "linkage/Hidden";
    const string HiddenFace = "linkage/HiddenFace";
    const string HiddenFaceUser = "linkage/HiddenFaceUser";
    const string Missing = "does/not/Exist";

    /// <summary>
    /// Loads the classes that the instructions name.
    /// </summary>
    /// <returns></returns>
    static ByteArrayClassLoader LoadTargets()
    {
        var loader = new ByteArrayClassLoader();

        var target = new TestClassBuilder(Target);
        target.AddDefaultConstructor();
        target.AddMethod(AccessFlag.Private | AccessFlag.Static, "secret", "()V", 0, 0, (code, handlers) => code.Return());
        target.AddMethod(AccessFlag.Public | AccessFlag.Static, "shared", "()V", 0, 0, (code, handlers) => code.Return());
        target.AddMethod(AccessFlag.Public, "instance", "()V", 0, 1, (code, handlers) => code.Return());
        target.AddField(AccessFlag.Private | AccessFlag.Static, "secretField", "I");
        target.AddField(AccessFlag.Public | AccessFlag.Static, "sharedField", "I");
        target.AddField(AccessFlag.Public, "instanceField", "I");
        target.AddField(AccessFlag.Public | AccessFlag.Static | AccessFlag.Final, "sharedFinal", "I");
        target.AddField(AccessFlag.Public | AccessFlag.Final, "instanceFinal", "I");
        target.Load(loader);

        var hidden = new TestClassBuilder(Hidden, AccessFlag.Super, 49);
        hidden.AddDefaultConstructor();
        loader.Define(Hidden.Replace('/', '.'), hidden.ToArray());

        var hiddenFace = new ClassFileBuilder(49, AccessFlag.Interface | AccessFlag.Abstract, HiddenFace, "java/lang/Object");
        hiddenFace.AddMethod(AccessFlag.Public | AccessFlag.Abstract, "instance", "()V", new AttributeTableBuilder(hiddenFace.Constants));
        var hiddenFaceBytes = new IKVM.ByteCode.Buffers.BlobBuilder();
        hiddenFace.Serialize(hiddenFaceBytes);
        loader.Define(HiddenFace.Replace('/', '.'), hiddenFaceBytes.ToArray());

        var hiddenFaceUser = new TestClassBuilder(HiddenFaceUser);
        hiddenFaceUser.AddMethod("use", $"(L{HiddenFace};)V", 1, 1, (code, handlers) => code.Aload0().InvokeInterface(hiddenFaceUser.Constants.GetOrAddInterfaceMethodref(HiddenFace, "instance", "()V"), 1, 0).Return());
        loader.Define(HiddenFaceUser.Replace('/', '.'), hiddenFaceUser.ToArray());

        var isAbstract = new TestClassBuilder(Abstract, AccessFlag.Public | AccessFlag.Super | AccessFlag.Abstract, 49);
        isAbstract.AddDefaultConstructor();
        isAbstract.Load(loader);

        var face = new ClassFileBuilder(49, AccessFlag.Public | AccessFlag.Interface | AccessFlag.Abstract, Face, "java/lang/Object");
        face.AddMethod(AccessFlag.Public | AccessFlag.Abstract, "instance", "()V", new AttributeTableBuilder(face.Constants));
        var bytes = new IKVM.ByteCode.Buffers.BlobBuilder();
        face.Serialize(bytes);
        loader.Define(Face, bytes.ToArray());

        return loader;
    }

    /// <summary>
    /// Puts an instruction into a method that only reaches it if its parameter isn't 0. Checks that it throws an error each time, and that nothing happens
    /// if it isn't reached.
    /// </summary>
    /// <typeparam name="TError">The class of the error.</typeparam>
    /// <param name="className">The name of the class with the method.</param>
    /// <param name="emit">Writes the instruction.</param>
    /// <param name="loader">What <see cref="LoadTargets"/> has returned, or null to load the classes that the instruction names anew.</param>
    static void Throws<TError>(string className, Action<TestClassBuilder, CodeBuilder> emit, ByteArrayClassLoader loader = null)
        where TError : java.lang.Throwable
    {
        var c = new TestClassBuilder(className);
        c.AddMethod("m", "(I)V", 4, 1, (code, handlers) =>
        {
            var end = code.DefineLabel();
            code.Iload0().Ifeq(end);
            emit(c, code);
            code.MarkLabel(end);
            code.Return();
        });

        var method = c.Load(loader ?? LoadTargets()).GetRuntimeType().GetMethod("m", [typeof(int)]);
        FluentActions.Invoking(() => method.Invoke(null, [0])).Should().NotThrow();
        for (int i = 0; i < 2; i++)
            FluentActions.Invoking(() => method.Invoke(null, [1])).Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeOfType<TError>();
    }

    /// <summary>
    /// Three classes are missing. The second one is only the type of a parameter that isn't used.
    /// </summary>
    [TestMethod]
    public void MissingClassesAreNotMixedUp()
    {
        var c = new TestClassBuilder("LinkageMixedUp");
        addTest("first", "does/not/Exist1");
        c.AddMethod("unused", "(Ldoes/not/Exist2;)V", 0, 1, (code, handlers) => code.Return());
        addTest("second", "does/not/Exist3");

        var type = c.Load().GetRuntimeType();
        errorOf("first").Should().Contain("Exist1");
        errorOf("second").Should().Contain("Exist3");

        void addTest(string name, string missing) =>
            c.AddMethod(name, "(Ljava/lang/Object;)Z", 1, 1, (code, handlers) => code.Aload0().InstanceOf(c.Class(missing)).Ireturn());

        string errorOf(string name) =>
            FluentActions.Invoking(() => type.GetMethod(name).Invoke(null, ["text"])).Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeOfType<java.lang.NoClassDefFoundError>().Which.Message;
    }

    /// <summary>
    /// The class has no method with this name, or none with this descriptor. The error comes even if the object is null.
    /// </summary>
    [TestMethod]
    [DataRow(Target, "missing", "()V")]
    [DataRow(Target, "shared", "(I)V")]
    [DataRow(Target, "shared", "()I")]
    [DataRow("java/lang/String", "missing", "()V")]
    public void MissingMethod(string owner, string name, string signature)
    {
        void Pass(CodeBuilder code)
        {
            if (signature.StartsWith("(I"))
                code.Iconst0();
        }

        void Pop(CodeBuilder code)
        {
            if (signature.EndsWith("I"))
                code.Pop();
        }

        Throws<java.lang.NoSuchMethodError>("LinkageMissingStatic", (c, code) =>
        {
            Pass(code);
            code.InvokeStatic(c.Constants.GetOrAddMethodref(owner, name, signature));
            Pop(code);
        });

        // the method is looked for before the object is
        Throws<java.lang.NoSuchMethodError>("LinkageMissingVirtual", (c, code) =>
        {
            code.AconstNull();
            Pass(code);
            code.InvokeVirtual(c.Constants.GetOrAddMethodref(owner, name, signature));
            Pop(code);
        });
    }

    /// <summary>
    /// The class has no constructor with these parameters.
    /// </summary>
    [TestMethod]
    public void MissingConstructor()
    {
        Throws<java.lang.NoSuchMethodError>("LinkageMissingConstructor", (c, code) => code
            .New(c.Class(Target))
            .Dup()
            .Iconst0()
            .InvokeSpecial(c.Constants.GetOrAddMethodref(Target, "<init>", "(I)V"))
            .Pop());
    }

    /// <summary>
    /// The interface has no method with this name.
    /// </summary>
    [TestMethod]
    public void MissingInterfaceMethod()
    {
        Throws<java.lang.NoSuchMethodError>("LinkageMissingInterface", (c, code) => code
            .AconstNull()
            .InvokeInterface(c.Constants.GetOrAddInterfaceMethodref(Face, "missing", "()V"), 1, 0));
    }

    /// <summary>
    /// The class has no field with this name, or none with this type.
    /// </summary>
    [TestMethod]
    public void MissingField()
    {
        Throws<java.lang.NoSuchFieldError>("LinkageMissingGetStatic", (c, code) => code.GetStatic(c.Constants.GetOrAddFieldref(Target, "missing", "I")).Pop());
        Throws<java.lang.NoSuchFieldError>("LinkageMissingPutStatic", (c, code) => code.Iconst0().PutStatic(c.Constants.GetOrAddFieldref(Target, "missing", "I")));
        Throws<java.lang.NoSuchFieldError>("LinkageMissingGetField", (c, code) => code.AconstNull().GetField(c.Constants.GetOrAddFieldref(Target, "missing", "I")).Pop());
        Throws<java.lang.NoSuchFieldError>("LinkageMissingPutField", (c, code) => code.AconstNull().Iconst0().PutField(c.Constants.GetOrAddFieldref(Target, "missing", "I")));
        Throws<java.lang.NoSuchFieldError>("LinkageOtherType", (c, code) => code.GetStatic(c.Constants.GetOrAddFieldref(Target, "sharedField", "J")).Pop2());
    }

    /// <summary>
    /// An instruction for static members names one of an object, or the other way round.
    /// </summary>
    [TestMethod]
    public void StaticAndInstanceAreMixedUp()
    {
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedInvokeStatic", (c, code) => code.InvokeStatic(c.Constants.GetOrAddMethodref(Target, "instance", "()V")));
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedInvokeVirtual", (c, code) => code.AconstNull().InvokeVirtual(c.Constants.GetOrAddMethodref(Target, "shared", "()V")));
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedGetStatic", (c, code) => code.GetStatic(c.Constants.GetOrAddFieldref(Target, "instanceField", "I")).Pop());
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedPutStatic", (c, code) => code.Iconst0().PutStatic(c.Constants.GetOrAddFieldref(Target, "instanceField", "I")));
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedGetField", (c, code) => code.AconstNull().GetField(c.Constants.GetOrAddFieldref(Target, "sharedField", "I")).Pop());
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedPutField", (c, code) => code.AconstNull().Iconst0().PutField(c.Constants.GetOrAddFieldref(Target, "sharedField", "I")));
    }

    /// <summary>
    /// invokeinterface names a class, or invokevirtual an interface.
    /// </summary>
    [TestMethod]
    public void ClassAndInterfaceAreMixedUp()
    {
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedInvokeInterface", (c, code) => code.AconstNull().InvokeInterface(c.Constants.GetOrAddInterfaceMethodref(Target, "instance", "()V"), 1, 0));
        Throws<java.lang.IncompatibleClassChangeError>("LinkageMixedInterface", (c, code) => code.AconstNull().InvokeVirtual(c.Constants.GetOrAddMethodref(Face, "instance", "()V")));
    }

    /// <summary>
    /// Another class can't use a private member, and it can't store into a final field.
    /// </summary>
    [TestMethod]
    public void MemberCannotBeAccessed()
    {
        Throws<java.lang.IllegalAccessError>("LinkagePrivateMethod", (c, code) => code.InvokeStatic(c.Constants.GetOrAddMethodref(Target, "secret", "()V")));
        Throws<java.lang.IllegalAccessError>("LinkagePrivateGet", (c, code) => code.GetStatic(c.Constants.GetOrAddFieldref(Target, "secretField", "I")).Pop());
        Throws<java.lang.IllegalAccessError>("LinkagePrivatePut", (c, code) => code.Iconst0().PutStatic(c.Constants.GetOrAddFieldref(Target, "secretField", "I")));
        Throws<java.lang.IllegalAccessError>("LinkageFinalStatic", (c, code) => code.Iconst0().PutStatic(c.Constants.GetOrAddFieldref(Target, "sharedFinal", "I")));
        Throws<java.lang.IllegalAccessError>("LinkageFinalInstance", (c, code) => code.AconstNull().Iconst0().PutField(c.Constants.GetOrAddFieldref(Target, "instanceFinal", "I")));
    }

    /// <summary>
    /// A class can use what its superclass in another package declares as protected, but only for its own objects. So the constant may name the superclass, but
    /// not another subclass (JVMS 5.4.4).
    /// </summary>
    [TestMethod]
    public void ProtectedMemberOfSuperclass()
    {
        const string Superclass = "linkage/Protected";
        const string Sibling = "linkage/Sibling";

        var loader = new ByteArrayClassLoader();
        var superclass = new TestClassBuilder(Superclass);
        superclass.AddMethod(AccessFlag.Protected, "<init>", "()V", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(superclass.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V")).Return());
        superclass.AddField(AccessFlag.Protected, "value", "I");
        superclass.AddMethod(AccessFlag.Protected, "getName", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Ldc(superclass.Constants.GetOrAddString("superclass")).Areturn());
        loader.Define(Superclass.Replace('/', '.'), superclass.ToArray());
        loader.Define(Sibling.Replace('/', '.'), TestClassBuilder.Extending(Superclass, Sibling).ToArray());

        var c = TestClassBuilder.Extending(Superclass, "LinkageSubclass");
        var value = c.Constants.GetOrAddFieldref(Superclass, "value", "I");
        c.AddMethod(AccessFlag.Public, "<init>", "()V", 2, 1, (code, handlers) => code.Aload0().InvokeSpecial(c.Constants.GetOrAddMethodref(Superclass, "<init>", "()V")).Aload0().Iconst5().PutField(value).Return());
        c.AddMethod(AccessFlag.Public, "getName", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Aload0().InvokeSpecial(c.Constants.GetOrAddMethodref(Superclass, "getName", "()Ljava/lang/String;")).Areturn());
        c.AddMethod("getValue", "(LLinkageSubclass;)I", 1, 1, (code, handlers) => code.Aload0().GetField(value).Ireturn());
        c.AddMethod("getValueOfSibling", "(Llinkage/Sibling;)I", 1, 1, (code, handlers) => code.Aload0().GetField(c.Constants.GetOrAddFieldref(Sibling, "value", "I")).Ireturn());
        c.AddMethod("getNameOfSibling", "(Llinkage/Sibling;)Ljava/lang/String;", 1, 1, (code, handlers) => code.Aload0().InvokeVirtual(c.Constants.GetOrAddMethodref(Sibling, "getName", "()Ljava/lang/String;")).Areturn());

        var type = c.Load(loader).GetRuntimeType();
        var o = Activator.CreateInstance(type);
        type.GetMethod("getValue").Invoke(null, [o]).Should().Be(5);
        type.GetMethod("getName").Invoke(o, []).Should().Be("superclass");

        foreach (var name in new[] { "getValueOfSibling", "getNameOfSibling" })
            FluentActions.Invoking(() => type.GetMethod(name).Invoke(null, [null])).Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeOfType<java.lang.IllegalAccessError>();
    }

    /// <summary>
    /// A class that isn't public can't be used from another package.
    /// </summary>
    [TestMethod]
    public void ClassCannotBeAccessed()
    {
        Throws<java.lang.IllegalAccessError>("LinkageHiddenNew", (c, code) => code.New(c.Class(Hidden)).Pop());
        Throws<java.lang.IllegalAccessError>("LinkageHiddenArray", (c, code) => code.Iconst0().Anewarray(c.Class(Hidden)).Pop());
        Throws<java.lang.IllegalAccessError>("LinkageHiddenCast", (c, code) => code.Ldc(c.Constants.GetOrAddString("x")).Checkcast(c.Class(Hidden)).Pop());
        Throws<java.lang.IllegalAccessError>("LinkageHiddenTest", (c, code) => code.Ldc(c.Constants.GetOrAddString("x")).InstanceOf(c.Class(Hidden)).Pop());
        Throws<java.lang.IllegalAccessError>("LinkageHiddenCall", (c, code) => code.InvokeStatic(c.Constants.GetOrAddMethodref(Hidden, "f", "()V")));
    }

    /// <summary>
    /// A method takes an object of an interface that only its package can use. The verifier accepts every object for an interface, so the error only comes
    /// when the interface is used.
    /// </summary>
    /// <param name="isFinished">Whether the interface has been used before.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ArgumentDoesNotImplementHiddenInterface(bool isFinished)
    {
        var loader = LoadTargets();
        if (isFinished)
            RuntimeJavaType.FromClass(loader.loadClass(HiddenFace.Replace('/', '.'))).Finish();

        Throws<java.lang.IncompatibleClassChangeError>("LinkageHiddenFaceArgument", (c, code) => code.Ldc(c.Constants.GetOrAddString("x")).InvokeStatic(c.Constants.GetOrAddMethodref(HiddenFaceUser, "use", $"(L{HiddenFace};)V")), loader);
    }

    /// <summary>
    /// There are no objects of an abstract class or an interface itself.
    /// </summary>
    [TestMethod]
    [DataRow(Abstract)]
    [DataRow(Face)]
    public void NoObjectCanBeMade(string name)
    {
        Throws<java.lang.InstantiationError>("LinkageInstantiation", (c, code) => code.New(c.Class(name)).Pop());
    }

    /// <summary>
    /// An interface in a class file older than Java 5 doesn't have to be marked as abstract.
    /// </summary>
    [TestMethod]
    public void NoObjectOfInterfaceCanBeMadeInOldClassFile()
    {
        var loader = new ByteArrayClassLoader();
        var face = new ClassFileBuilder(48, AccessFlag.Public | AccessFlag.Interface, "LinkageUnmarkedInterface", "java/lang/Object");
        var bytes = new IKVM.ByteCode.Buffers.BlobBuilder();
        face.Serialize(bytes);
        loader.Define("LinkageUnmarkedInterface", bytes.ToArray());

        var c = new TestClassBuilder("LinkageUnmarkedInstantiation");
        c.AddMethod("m", "()V", 1, 0, (code, handlers) => code.New(c.Class("LinkageUnmarkedInterface")).Pop().Return());
        var method = c.Load(loader).GetRuntimeType().GetMethod("m");
        FluentActions.Invoking(() => method.Invoke(null, [])).Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeOfType<java.lang.InstantiationError>();
    }

    /// <summary>
    /// The class is initialized before the error for the missing constructor is thrown.
    /// </summary>
    [TestMethod]
    public void ClassWithoutConstructorIsInitialized()
    {
        var loader = new ByteArrayClassLoader();
        var watched = new TestClassBuilder("LinkageWatched");
        watched.AddMethod(AccessFlag.Static, "<clinit>", "()V", 2, 0, (code, handlers) => code
            .Ldc(watched.Constants.GetOrAddString("linkage.watched")).Ldc(watched.Constants.GetOrAddString("initialized"))
            .InvokeStatic(watched.Constants.GetOrAddMethodref("java/lang/System", "setProperty", "(Ljava/lang/String;Ljava/lang/String;)Ljava/lang/String;")).Pop()
            .Return());
        watched.Load(loader);

        var c = new TestClassBuilder("LinkageMissingConstructor");
        c.AddMethod("m", "()V", 3, 0, (code, handlers) => code
            .New(c.Class("LinkageWatched")).Dup().Iconst5().InvokeSpecial(c.Constants.GetOrAddMethodref("LinkageWatched", "<init>", "(I)V")).Pop()
            .Return());
        java.lang.System.clearProperty("linkage.watched");
        var method = c.Load(loader).GetRuntimeType().GetMethod("m");
        FluentActions.Invoking(() => method.Invoke(null, [])).Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeOfType<java.lang.NoSuchMethodError>();
        java.lang.System.getProperty("linkage.watched").Should().Be("initialized");
    }

    /// <summary>
    /// Every instruction that needs a class looks for it when it is executed. The class isn't there then, either.
    /// </summary>
    [TestMethod]
    public void MissingClass()
    {
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassNew", (c, code) => code.New(c.Class(Missing)).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassArray", (c, code) => code.Iconst0().Anewarray(c.Class(Missing)).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassArrays", (c, code) => code.Iconst0().Iconst0().Multianewarray(c.Class("[[L" + Missing + ";"), 2).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassClass", (c, code) => code.Ldc(c.Class(Missing)).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassCast", (c, code) => code.Ldc(c.Constants.GetOrAddString("x")).Checkcast(c.Class(Missing)).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassTest", (c, code) => code.Ldc(c.Constants.GetOrAddString("x")).InstanceOf(c.Class(Missing)).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassStatic", (c, code) => code.InvokeStatic(c.Constants.GetOrAddMethodref(Missing, "m", "()V")));
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassVirtual", (c, code) => code.AconstNull().InvokeVirtual(c.Constants.GetOrAddMethodref(Missing, "m", "()V")));
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassInterface", (c, code) => code.AconstNull().InvokeInterface(c.Constants.GetOrAddInterfaceMethodref(Missing, "m", "()V"), 1, 0));
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassGetStatic", (c, code) => code.GetStatic(c.Constants.GetOrAddFieldref(Missing, "f", "I")).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassPutStatic", (c, code) => code.Iconst0().PutStatic(c.Constants.GetOrAddFieldref(Missing, "f", "I")));
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassGetField", (c, code) => code.AconstNull().GetField(c.Constants.GetOrAddFieldref(Missing, "f", "I")).Pop());
        Throws<java.lang.NoClassDefFoundError>("LinkageNoClassPutField", (c, code) => code.AconstNull().Iconst0().PutField(c.Constants.GetOrAddFieldref(Missing, "f", "I")));
    }

    /// <summary>
    /// Nothing has to be known about a class to see that null passes for it.
    /// </summary>
    [TestMethod]
    public void MissingClassIsNotLookedForToTestNull()
    {
        var c = new TestClassBuilder("LinkageNull");
        c.AddMethod("m", "()Z", 1, 0, (code, handlers) => code
            .AconstNull()
            .Checkcast(c.Class(Missing))
            .InstanceOf(c.Class(Missing))
            .Ireturn());

        c.Load().GetRuntimeType().GetMethod("m").Invoke(null, []).Should().Be(false);
    }

    const string ThrowsQuietly = """
        public class ThrowsQuietly {

            public static int one() { return 1; }

            public static void fail() { throw new Quiet(); }

        }

        class Quiet extends RuntimeException {

            @Override public Throwable fillInStackTrace() { return this; }

        }
        """;

    /// <summary>
    /// The compiler finds out whether an exception that is thrown at once looks for its stack trace. No class may be loaded for that, not even
    /// Throwable: this class loader uses the class that is being compiled then.
    /// </summary>
    [TestMethod]
    public void NoClassIsLoadedToFindMethod()
    {
        var javac = new InMemoryCompiler([new InMemoryCodeUnit(nameof(ThrowsQuietly), ThrowsQuietly)]);
        javac.Compile();
        var loader = new CallbackClassLoader("java.lang.Throwable");
        loader.Define("Quiet", javac.GetClassBytes("Quiet"));
        var clazz = loader.Define(nameof(ThrowsQuietly), javac.GetClassBytes(nameof(ThrowsQuietly)));

        object result = null;
        loader.Callback = () => result = getMethod("one").Invoke(null, []);

        FluentActions.Invoking(() => getMethod("fail").Invoke(null, [])).Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeAssignableTo<java.lang.RuntimeException>();
        result.Should().Be(1);

        MethodInfo getMethod(string name) => global::ikvm.runtime.Util.getRuntimeTypeFromClass(clazz).GetMethod(name);
    }

    /// <summary>
    /// HotSpot refuses a class whose static initializer has no code. Here the other classes can still be used, and this one can't be initialized.
    /// </summary>
    [TestMethod]
    public void StaticInitializerWithoutCode()
    {
        var c = new ClassFileBuilder(49, AccessFlag.Public | AccessFlag.Super, "LinkageNoInitializer", "java/lang/Object");
        c.AddMethod(AccessFlag.Static, "<clinit>", "()V", new AttributeTableBuilder(c.Constants));
        var bytes = new IKVM.ByteCode.Buffers.BlobBuilder();
        c.Serialize(bytes);
        var type = LoadedClass.Load("LinkageNoInitializer", bytes.ToArray()).GetRuntimeType();

        FluentActions.Invoking(() => System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle)).Should()
            .Throw<TypeInitializationException>().Which.InnerException.Should().BeOfType<java.lang.VerifyError>().Which.getMessage().Should().Contain("No Code attribute");
    }

    /// <summary>
    /// An instruction that doesn't exist only concerns the method that contains it.
    /// </summary>
    [TestMethod]
    public void MethodWithUnknownInstruction()
    {
        var c = new TestClassBuilder("LinkageUnknownInstruction");
        c.AddMethod("wrong", "()V", 1, 0, (code, handlers) => code.Nop().OpCode((OpCode)0xe5).Return());
        c.AddMethod("right", "()I", 1, 0, (code, handlers) => code.Iconst5().Ireturn());
        var type = c.Load().GetRuntimeType();

        type.GetMethod("right").Invoke(null, []).Should().Be(5);
        FluentActions.Invoking(() => type.GetMethod("wrong").Invoke(null, [])).Should().Throw<TargetInvocationException>().Which.InnerException.Should().BeOfType<java.lang.VerifyError>();
    }

}
