using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Fields and methods that an instruction names. The current class is <see cref="Compiler2.JavaClasses.Derived"/>, whose superclass
/// <see cref="Compiler2.JavaClasses.Base"/> is in another package.
/// </summary>
[TestClass]
public class MemberAccessTests : VerifierTestBase
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public MemberAccessTests()
    {
        ClassName = "Derived";
        Version = ClassFormatVersion.Java8;
    }

    #region Fields

    /// <summary>
    /// An array has no fields. HotSpot only checks that for an instance field.
    /// </summary>
    [TestMethod]
    public void FieldOfArray()
    {
        FluentActions.Invoking(() => Verify("([I)I", code => code.Aload0().GetField(Field("[I", "size", "I")).Ireturn()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad type in constant pool: [I has no fields (offset 1)");

        Verify("()I", code => code.GetStatic(Field("[I", "size", "I")).Ireturn());
    }

    /// <summary>
    /// The current class can use a protected field of its superclass, but only in its own objects and those of its subclasses (JVMS 4.10.1.8).
    /// </summary>
    [TestMethod]
    [DataRow("Derived")]
    [DataRow("Child")]
    public void ProtectedFieldOfThisClass(string className)
    {
        Verify($"(L{className};)V", code => code.Aload0().GetField(Field("other/Base", "secret", "I")).Pop().Return());
        Verify($"(L{className};)V", code => code.Aload0().Iconst1().PutField(Field("other/Base", "secret", "I")).Return());
    }

    /// <summary>
    /// An object of the superclass itself, or of another one of its subclasses, isn't one of the current class.
    /// </summary>
    [TestMethod]
    [DataRow("other/Base", "other.Base")]
    [DataRow("Sibling", "Sibling")]
    public void ProtectedFieldOfOtherClassFails(string className, string displayName)
    {
        FluentActions.Invoking(() => Verify($"(L{className};)V", code => code.Aload0().GetField(Field("other/Base", "secret", "I")).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage($"Bad type on operand stack: expected Derived, found {displayName} (offset 1)");
        FluentActions.Invoking(() => Verify($"(L{className};)V", code => code.Aload0().Iconst1().PutField(Field("other/Base", "secret", "I")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage($"Bad type on operand stack: expected Derived, found {displayName} (offset 2)");
    }

    /// <summary>
    /// The restriction only concerns the superclasses of the current class. If the constant names another class, the instruction throws an error
    /// when it is executed.
    /// </summary>
    [TestMethod]
    public void ProtectedFieldThroughOtherSubclass()
    {
        Verify("(LSibling;)V", code => code.Aload0().GetField(Field("Sibling", "secret", "I")).Pop().Return());
        Verify("(LSibling;)V", code => code.Aload0().Iconst1().PutField(Field("Sibling", "secret", "I")).Return());
    }

    /// <summary>
    /// Everybody can use a public field, in any object that has it.
    /// </summary>
    [TestMethod]
    public void PublicFieldOfOtherClass()
    {
        Verify("(LSibling;)V", code => code.Aload0().Iconst1().PutField(Field("other/Base", "size", "I")).Return());
    }

    #endregion

    #region Methods

    /// <summary>
    /// The same is true for a protected method.
    /// </summary>
    [TestMethod]
    [DataRow("Derived")]
    [DataRow("Child")]
    public void ProtectedMethodOfThisClass(string className)
    {
        Verify($"(L{className};)V", code => code.Aload0().InvokeVirtual(Method("other/Base", "open", "()V")).Return());
    }

    /// <summary>
    /// An object of the superclass itself, or of another one of its subclasses, isn't one of the current class.
    /// </summary>
    [TestMethod]
    [DataRow("other/Base", "other.Base")]
    [DataRow("Sibling", "Sibling")]
    public void ProtectedMethodOfOtherClassFails(string className, string displayName)
    {
        FluentActions.Invoking(() => Verify($"(L{className};)V", code => code.Aload0().InvokeVirtual(Method("other/Base", "open", "()V")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage($"Bad type on operand stack: expected Derived, found {displayName} (offset 1)");
    }

    /// <summary>
    /// The restriction only concerns the superclasses of the current class. If the constant names another class, the instruction throws an error
    /// when it is executed.
    /// </summary>
    [TestMethod]
    public void ProtectedMethodThroughOtherSubclass()
    {
        Verify("(LSibling;)V", code => code.Aload0().InvokeVirtual(Method("Sibling", "open", "()V")).Return());
    }

    /// <summary>
    /// Everybody can invoke a public method, on any object that has it.
    /// </summary>
    [TestMethod]
    public void PublicMethodOfOtherClass()
    {
        Verify("(LSibling;)V", code => code.Aload0().InvokeVirtual(Method("other/Root", "show", "()V")).Return());
    }

    /// <summary>
    /// Null belongs to every class.
    /// </summary>
    [TestMethod]
    public void ProtectedMethodOfNull()
    {
        Verify("()V", code => code.AconstNull().InvokeVirtual(Method("other/Base", "open", "()V")).Return());
    }

    /// <summary>
    /// <c>Object.clone</c> is protected, but every array has a public one.
    /// </summary>
    [TestMethod]
    [DataRow("[LBox;")]
    [DataRow("[I")]
    public void CloneOfArray(string descriptor)
    {
        Verify($"({descriptor})V", code => code.Aload0().InvokeVirtual(Method("java/lang/Object", "clone", "()Ljava/lang/Object;")).Pop().Return());
    }

    /// <summary>
    /// An object of another class can't be cloned.
    /// </summary>
    [TestMethod]
    public void CloneOfOtherObjectFails()
    {
        FluentActions.Invoking(() => Verify("(LBox;)V", code => code.Aload0().InvokeVirtual(Method("java/lang/Object", "clone", "()Ljava/lang/Object;")).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected Derived, found Box (offset 1)");
    }

    #endregion

    #region invokespecial

    /// <summary>
    /// invokespecial can invoke the methods of the current class and of all its superclasses. If the class can't be loaded, the instruction
    /// throws an exception when it is executed.
    /// </summary>
    [TestMethod]
    [DataRow("Derived")]
    [DataRow("other/Base")]
    [DataRow("other/Root")]
    [DataRow("java/lang/Object")]
    [DataRow("Lost")]
    public void InvokeSpecialOfSuperclass(string className)
    {
        Verify(0, "m", "()V", (code, _) => code.Aload0().InvokeSpecial(Method(className, "show", "()V")).Return());
    }

    /// <summary>
    /// It can also invoke those of an interface that the current class implements itself.
    /// </summary>
    [TestMethod]
    public void InvokeSpecialOfDirectSuperinterface()
    {
        Verify(0, "m", "()V", (code, _) => code.Aload0().InvokeSpecial(InterfaceMethod("Named", "name", "()V")).Return());
    }

    /// <summary>
    /// An interface that only a superclass implements doesn't count.
    /// </summary>
    [TestMethod]
    public void InvokeSpecialOfInheritedInterfaceFails()
    {
        FluentActions.Invoking(() => Verify(0, "m", "()V", (code, _) => code.Aload0().InvokeSpecial(InterfaceMethod("Shape", "draw", "()V")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad invokespecial instruction: interface method to invoke is not in a direct superinterface. (offset 1)");
    }

    /// <summary>
    /// Neither a subclass nor any other class is a superclass.
    /// </summary>
    [TestMethod]
    [DataRow("Child")]
    [DataRow("Box")]
    public void InvokeSpecialOfOtherClassFails(string className)
    {
        FluentActions.Invoking(() => Verify(0, "m", "()V", (code, _) => code.Aload0().InvokeSpecial(Method(className, "show", "()V")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad invokespecial instruction: current class isn't assignable to reference class. (offset 1)");
    }

    /// <summary>
    /// The object has to be one of the current class, which includes those of its subclasses.
    /// </summary>
    [TestMethod]
    public void InvokeSpecialNeedsObjectOfThisClass()
    {
        Verify("(LChild;)V", code => code.Aload0().InvokeSpecial(Method("other/Base", "open", "()V")).Return());

        FluentActions.Invoking(() => Verify("(LSibling;)V", code => code.Aload0().InvokeSpecial(Method("other/Base", "open", "()V")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected Derived, found Sibling (offset 1)");
    }

    /// <summary>
    /// A class that <c>Unsafe.defineAnonymousClass</c> creates has the access rights of its host class, but isn't one of its subclasses.
    /// </summary>
    [TestMethod]
    public void PrivateMethodOfHostClass()
    {
        HostClass = TypeSystem.LoadType(TestTypes.Object, "Subject", LoadMode.Link);
        Verify("(LSubject;)V", code => code.Aload0().InvokeSpecial(Method("Subject", "hide", "()V")).Return());

        FluentActions.Invoking(() => Verify(0, "m", "()V", (code, _) => code.Aload0().InvokeSpecial(Method("Subject", "hide", "()V")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected Subject, found Derived (offset 1)");
    }

    /// <summary>
    /// Such a class and its host class both have the methods of java.lang.Object, so it can call them on the objects of both.
    /// </summary>
    [TestMethod]
    public void InheritedMethodOfHostClass()
    {
        HostClass = TypeSystem.LoadType(TestTypes.Object, "Subject", LoadMode.Link);
        Verify("(LSubject;)I", code => code.Aload0().InvokeSpecial(Method("java/lang/Object", "hashCode", "()I")).Ireturn());
        Verify("(LDerived;)I", code => code.Aload0().InvokeSpecial(Method("java/lang/Object", "hashCode", "()I")).Ireturn());

        // the object is below the argument, which could also be one of the current class
        Verify("(LSubject;LDerived;)Z", code => code.Aload0().Aload1().InvokeSpecial(Method("java/lang/Object", "equals", "(Ljava/lang/Object;)Z")).Ireturn());

        FluentActions.Invoking(() => Verify("(LSibling;)I", code => code.Aload0().InvokeSpecial(Method("java/lang/Object", "hashCode", "()I")).Ireturn()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected Subject, found Sibling (offset 1)");
    }

    #endregion

    #region Constructors

    /// <summary>
    /// A protected constructor of another package can only be called by one of a subclass.
    /// </summary>
    [TestMethod]
    public void ProtectedConstructor()
    {
        Verify(0, "<init>", "()V", (code, _) => code.Aload0().InvokeSpecial(Method("other/Base", "<init>", "()V")).Return());

        FluentActions.Invoking(() => Verify("()V", code => code.New(Class("other/Base")).InvokeSpecial(Method("other/Base", "<init>", "()V")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad access to protected <init> method (offset 3)");
    }

    /// <summary>
    /// A constructor has to call one of its own class, or of the direct superclass.
    /// </summary>
    [TestMethod]
    public void ConstructorOfIndirectSuperclassFails()
    {
        FluentActions.Invoking(() => Verify(0, "<init>", "()V", (code, _) => code.Aload0().InvokeSpecial(Method("other/Root", "<init>", "()V")).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Bad <init> method call: it is neither one of this class nor of its superclass (offset 1)");
    }

    #endregion

}
