using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;

namespace IKVM.Tests.Runtime;

/// <summary>
/// A delegate type without result, and an object to create a delegate of that type from. A type of the
/// kind <see cref="DelegateKind.JavaDynamic"/> is defined anew for every instance, so nothing has used it before.
/// </summary>
sealed class TestDelegateType
{

    readonly string signature;
    object target;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="signature">The signature of the method, with at most one parameter. Only for the kind <see cref="DelegateKind.JavaDynamic"/>.</param>
    public TestDelegateType(DelegateKind kind, string signature = "()V")
    {
        this.signature = signature;
        Name = kind switch
        {
            DelegateKind.DotNet => "cli/System/Action",
            DelegateKind.JavaCompiled => "ikvm/runtime/Delegates$RunnableDelegate",
            DelegateKind.JavaDynamic => "TestDelegate",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        if (kind == DelegateKind.JavaDynamic)
            DefineClasses();

        DelegateClass = java.lang.Class.forName(Name.Replace('/', '.'), false, Loader);
        InterfaceClass = java.lang.Class.forName(InterfaceName.Replace('/', '.'), false, Loader);
    }

    /// <summary>
    /// Gets a class loader that finds the classes of the delegate type.
    /// </summary>
    public ByteArrayClassLoader Loader { get; } = new();

    /// <summary>
    /// Gets the name of the delegate type, as it is written in class files.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the name of the nested interface, as it is written in class files.
    /// </summary>
    public string InterfaceName => Name + "$Method";

    /// <summary>
    /// Gets the signature of the constructor, as it is written in class files.
    /// </summary>
    public string ConstructorSignature => $"(L{InterfaceName};)V";

    /// <summary>
    /// Gets the delegate type.
    /// </summary>
    public java.lang.Class DelegateClass { get; }

    /// <summary>
    /// Gets the nested interface.
    /// </summary>
    public java.lang.Class InterfaceClass { get; }

    /// <summary>
    /// Gets the object to create the delegate from. It implements the nested interface and counts the calls.
    /// </summary>
    public object Target => target ??= CreateTarget();

    /// <summary>
    /// Defines the classes that javac writes for a delegate type: a final class that extends
    /// cli.System.MulticastDelegate and has a native method, and its nested interface with the same method.
    /// </summary>
    void DefineClasses()
    {
        var i = new ClassFileBuilder(49, AccessFlag.Public | AccessFlag.Interface | AccessFlag.Abstract, InterfaceName, "java/lang/Object");
        i.AddMethod(AccessFlag.Public | AccessFlag.Abstract, "Invoke", signature, new AttributeTableBuilder(i.Constants));
        Define(i, InterfaceName);

        var d = new ClassFileBuilder(49, AccessFlag.Public | AccessFlag.Final | AccessFlag.Super, Name, "cli/System/MulticastDelegate");
        var code = new BlobBuilder();
        new CodeBuilder(code)
            .Aload0()
            .InvokeSpecial(d.Constants.GetOrAddMethodref("cli/System/MulticastDelegate", "<init>", "()V"))
            .Return();
        d.AddMethod(AccessFlag.Public, "<init>", ConstructorSignature, new AttributeTableBuilder(d.Constants).Code(1, 2, code, e => { }, null));
        d.AddMethod(AccessFlag.Public | AccessFlag.Native, "Invoke", signature, new AttributeTableBuilder(d.Constants));
        Define(d, Name);
    }

    /// <summary>
    /// Defines the class with the given name that <paramref name="builder"/> builds, in <see cref="Loader"/>.
    /// </summary>
    void Define(ClassFileBuilder builder, string name)
    {
        var buffer = new BlobBuilder();
        builder.Serialize(buffer);
        Loader.Define(name, buffer.ToArray());
    }

    /// <summary>
    /// Defines a class that implements the nested interface, and creates an object of it. Its 'Invoke' method counts
    /// the calls in the field 'calls'.
    /// </summary>
    object CreateTarget()
    {
        var c = new TestClassBuilder("DelegateTarget", InterfaceName);
        c.AddDefaultConstructor();
        c.AddField(AccessFlag.Public, "calls", "I");
        c.AddMethod(AccessFlag.Public, "Invoke", signature, 3, 3, (code, handlers) =>
        {
            var calls = c.Constants.GetOrAddFieldref("DelegateTarget", "calls", "I");
            code.Aload0().Dup().GetField(calls).Iconst1().Iadd().PutField(calls).Return();
        });

        return Activator.CreateInstance(c.Load(Loader).GetRuntimeType());
    }

    /// <summary>
    /// Checks that the object is a new delegate of this type that calls the target.
    /// </summary>
    /// <param name="o"></param>
    public void ShouldCallTarget(object o)
    {
        o.Should().BeOfType(global::ikvm.runtime.Util.getRuntimeTypeFromClass(DelegateClass));

        var d = (Delegate)o;
        d.Target.Should().BeSameAs(Target);

        d.DynamicInvoke(new object[d.Method.GetParameters().Length]);
        Target.GetType().GetField("calls").GetValue(Target).Should().Be(1);
    }

}
