using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Errors that the JVM throws when an instruction refers to something that it can't use (JVMS 5.4.3). The method throws them when the
/// instruction is executed, and the user of ikvmc gets a warning.
/// </summary>
[TestClass]
public class LinkageErrorTests : CompilerTestBase
{

    /// <summary>
    /// Compiles a method with an instruction that can't be linked. Checks what it throws when it is called, and what the user of ikvmc gets to read.
    /// </summary>
    /// <param name="error">The name of the error without its package.</param>
    /// <param name="message"></param>
    /// <param name="writeCode">Writes the instruction. It can leave a value on the operand stack.</param>
    void CheckLinkageError(string error, string message, Action<CodeBuilder> writeCode)
    {
        var method = Compile("()V", code =>
        {
            writeCode(code);
            code.Return();
        });

        method.Error.Should().BeNull();
        method.Warnings.Should().Equal($"Emitted{error}: {message}");
        method.Invoking(m => m.CreateDelegate<Action>()()).Should().Throw<JavaError>().WithMessage($"java.lang.{error}: {message}");
    }

    #region Fields

    /// <summary>
    /// The class doesn't have the field.
    /// </summary>
    [TestMethod]
    public void MissingField()
    {
        CheckLinkageError("NoSuchFieldError", "Box.missing", code => code.GetStatic(Field("Box", "missing", "I")));
        CheckLinkageError("NoSuchFieldError", "Box.count", code => code.AconstNull().GetField(Field("Box", "count", "J")));
    }

    /// <summary>
    /// The instruction is for a static field, and the field isn't static, or the other way round.
    /// </summary>
    [TestMethod]
    public void InstructionForOtherKindOfField()
    {
        CheckLinkageError("IncompatibleClassChangeError", "Static field access to non-static field (or v.v.)", code => code.GetStatic(Field("Box", "count", "I")));
        CheckLinkageError("IncompatibleClassChangeError", "Static field access to non-static field (or v.v.)", code => code.AconstNull().GetField(Field("Box", "volatileA", "I")));
    }

    /// <summary>
    /// Only the package of the field can use it.
    /// </summary>
    [TestMethod]
    public void InaccessibleField()
    {
        CheckLinkageError("IllegalAccessError", "Try to access field other.Base.hidden from class Subject", code => code.AconstNull().GetField(Field("other/Base", "hidden", "I")));
    }

    /// <summary>
    /// Only the class of a final field can store in it.
    /// </summary>
    [TestMethod]
    public void FinalFieldOfOtherClass()
    {
        ClassName = "Box";
        CheckLinkageError("IllegalAccessError", "Field Subject.size is final", code => code.AconstNull().Iconst1().PutField(Field("Subject", "size", "I")));
    }

    /// <summary>
    /// Since Java 9 only a constructor can store in a final field. In older class files, all methods of its class can.
    /// </summary>
    [TestMethod]
    public void FinalFieldOutsideOfConstructor()
    {
        Compile("()V", code => code.AconstNull().Iconst1().PutField(Field("Subject", "size", "I")).Return()).Warnings.Should().BeEmpty();

        Settings = new() { Options = new() { ChecksFinalStores = true } };
        CheckLinkageError("IllegalAccessError", "Field Subject.size is final", code => code.AconstNull().Iconst1().PutField(Field("Subject", "size", "I")));
        Compile(AccessFlag.Public, "<init>", "()V", (code, _) => code
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"))
            .Aload0().Iconst1().PutField(Field("Subject", "size", "I"))
            .Return()).Warnings.Should().BeEmpty();
    }

    #endregion

    #region Methods

    /// <summary>
    /// The class doesn't have the method.
    /// </summary>
    [TestMethod]
    public void MissingMethod()
    {
        CheckLinkageError("NoSuchMethodError", "Box.missing()V", code => code.InvokeStatic(Method("Box", "missing", "()V")));
        CheckLinkageError("NoSuchMethodError", "Box.<init>(J)V", code => code.New(Class("Box")).Dup().Lconst0().InvokeSpecial(Method("Box", "<init>", "(J)V")));
    }

    /// <summary>
    /// invokestatic needs a static method, and the other instructions don't take one.
    /// </summary>
    [TestMethod]
    public void InstructionForOtherKindOfMethod()
    {
        CheckLinkageError("IncompatibleClassChangeError", "static call to non-static method (or v.v.)", code => code.InvokeStatic(Method("Box", "size", "()I")));
        CheckLinkageError("IncompatibleClassChangeError", "static call to non-static method (or v.v.)", code => code.AconstNull().InvokeVirtual(Method("Lib", "work", "()V")));
    }

    /// <summary>
    /// invokeinterface needs an interface, and invokevirtual needs a class. Since Java 8 there are other instructions for the methods of an interface as
    /// well.
    /// </summary>
    [TestMethod]
    public void InstructionForOtherKindOfClass()
    {
        CheckLinkageError("IncompatibleClassChangeError", "invokeinterface on non-interface", code => code.AconstNull().InvokeInterface(InterfaceMethod("Box", "size", "()I"), 1, 0));
        CheckLinkageError("IncompatibleClassChangeError", "interface method must be invoked using invokeinterface", code => code.AconstNull().InvokeVirtual(Method("Shape", "draw", "()V")));

        Version = ClassFormatVersion.Java8;
        CheckLinkageError("IncompatibleClassChangeError", "interface method must be invoked using invokeinterface, invokespecial or invokestatic", code => code.AconstNull().InvokeVirtual(Method("Shape", "draw", "()V")));
    }

    /// <summary>
    /// invokespecial calls exactly the method that it names, so that has to have code.
    /// </summary>
    [TestMethod]
    public void AbstractMethod()
    {
        ClassName = "Derived";
        Version = ClassFormatVersion.Java8;
        CheckLinkageError("AbstractMethodError", "Named.name()V", code => code.AconstNull().InvokeSpecial(InterfaceMethod("Named", "name", "()V")));
    }

    /// <summary>
    /// invokeinterface can't call a private method of an interface.
    /// </summary>
    [TestMethod]
    public void PrivateMethodOfInterface()
    {
        CheckLinkageError("IncompatibleClassChangeError", "private interface method requires invokespecial, not invokeinterface: method Named.secret()V", code => code.AconstNull().InvokeInterface(InterfaceMethod("Named", "secret", "()V"), 1, 0));
    }

    /// <summary>
    /// Only the package of the method can call it.
    /// </summary>
    [TestMethod]
    public void InaccessibleMethod()
    {
        CheckLinkageError("IllegalAccessError", "tried to access method other/Base.hide()V from class Subject", code => code.AconstNull().InvokeVirtual(Method("other/Base", "hide", "()V")));
    }

    /// <summary>
    /// A protected field or method is used through another subclass of the class that declares it. That is only allowed through the current class
    /// and its own subclasses and superclasses.
    /// </summary>
    [TestMethod]
    public void ProtectedMemberThroughOtherSubclass()
    {
        ClassName = "Derived";
        CheckLinkageError("IllegalAccessError", "Try to access field other.Base.secret from class Derived", code => code.AconstNull().GetField(Field("Sibling", "secret", "I")));
        CheckLinkageError("IllegalAccessError", "tried to access method other/Base.open()V from class Derived", code => code.AconstNull().InvokeVirtual(Method("Sibling", "open", "()V")));
    }

    /// <summary>
    /// The class loaders of the two classes find different classes for a name in the signature (JVMS 5.3.4).
    /// </summary>
    [TestMethod]
    public void ViolatedLoaderConstraint()
    {
        Settings = new() { LoaderConstraintViolation = "two classes with the same name" };
        CheckLinkageError("LinkageError", "two classes with the same name", code => code.InvokeStatic(Method("Lib", "work", "()V")));
    }

    #endregion

    #region Classes

    /// <summary>
    /// Only the package of the class can use it.
    /// </summary>
    [TestMethod]
    public void InaccessibleClass()
    {
        const string Message = "Try to access class other.Hidden from class Subject";
        CheckLinkageError("IllegalAccessError", Message, code => code.New(Class("other/Hidden")).Pop());
        CheckLinkageError("IllegalAccessError", Message, code => code.AconstNull().Checkcast(Class("other/Hidden")));
        CheckLinkageError("IllegalAccessError", Message, code => code.AconstNull().InstanceOf(Class("other/Hidden")));
        CheckLinkageError("IllegalAccessError", Message, code => code.Iconst1().Anewarray(Class("other/Hidden")));
        CheckLinkageError("IllegalAccessError", "Try to access class [[Lother.Hidden; from class Subject", code => code.Iconst1().Iconst1().Multianewarray(Class("[[Lother/Hidden;"), 2));
    }

    /// <summary>
    /// If the user doesn't want classes to be looked for when the code is executed, everything that needs a missing one throws an error.
    /// </summary>
    [TestMethod]
    public void MissingClassWithoutDynamicBinding()
    {
        Version = ClassFormatVersion.Java8;
        Settings = new() { Options = new() { BindsDynamically = false } };
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.New(Class("Lost")).Pop());
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.Iconst1().Anewarray(Class("Lost")));
        CheckLinkageError("NoClassDefFoundError", "[[LLost;", code => code.Iconst1().Iconst1().Multianewarray(Class("[[LLost;"), 2));
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.GetStatic(Field("Lost", "total", "I")));
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.InvokeStatic(Method("Lost", "run", "()V")));
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.Ldc(Class("Lost")));
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.Ldc(Constants.GetOrAddMethodType("(I)LLost;")));
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.Ldc(Constants.GetOrAddMethodType("(LLost;)V")));
        CheckLinkageError("NoClassDefFoundError", "Lost", code => code.Ldc(StaticMethodHandle("Lost", "run", "()V")));
    }

    #endregion

    #region Method handles

    /// <summary>
    /// A constant for a method handle names something that doesn't exist.
    /// </summary>
    [TestMethod]
    public void MethodHandleForMissingMember()
    {
        Version = ClassFormatVersion.Java8;
        CheckLinkageError("NoSuchMethodError", "Box.missing()V", code => code.Ldc(StaticMethodHandle("Box", "missing", "()V")));
        CheckLinkageError("NoSuchMethodError", "Box.size()I", code => code.Ldc(StaticMethodHandle("Box", "size", "()I")));
        CheckLinkageError("NoSuchFieldError", "missing", code => code.Ldc(Constants.GetOrAddMethodHandle(MethodHandleKind.GetField, Field("Box", "missing", "I"))));
    }

    /// <summary>
    /// The class of the method isn't accessible.
    /// </summary>
    [TestMethod]
    public void MethodHandleForInaccessibleClass()
    {
        Version = ClassFormatVersion.Java8;
        CheckLinkageError("IllegalAccessError", "tried to access class other.Hidden from class Subject", code => code.Ldc(StaticMethodHandle("other/Hidden", "run", "()V")));
    }

    /// <summary>
    /// For a member that isn't accessible, the JDK throws an error with an exception as its cause. That names the types as the Java language does.
    /// </summary>
    [TestMethod]
    public void MethodHandleForInaccessibleMember()
    {
        Version = ClassFormatVersion.Java8;
        var method = Compile("()V", code => code.Ldc(Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeVirtual, Method("other/Base", "hide", "()V"))).Pop().Return());

        method.Warnings.Should().Equal("EmittedIllegalAccessError: member is private: other.Base.hide/()void/InvokeVirtual, from Subject");
        method.Invoking(m => m.CreateDelegate<Action>()()).Should().Throw<IncompatibleClassChangeError>()
            .Which.Cause.Should().BeOfType<IllegalAccessException>().Which.Message.Should().Be("member is private: other.Base.hide/()void/InvokeVirtual, from Subject");
    }

    #endregion

}
