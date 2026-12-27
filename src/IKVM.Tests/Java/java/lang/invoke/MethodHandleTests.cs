using FluentAssertions;

using IKVM.ByteCode;
using IKVM.Tests.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using MethodHandles = java.lang.invoke.MethodHandles;
using MethodType = java.lang.invoke.MethodType;

namespace IKVM.Tests.Java.java.lang.invoke
{

    [TestClass]
    public class MethodHandleTests
    {

        static readonly global::java.lang.Class Int = global::java.lang.Integer.TYPE;

        static global::java.lang.Class Class(string name) => global::java.lang.Class.forName(name);

        /// <summary>
        /// A handle for a string constructor calls a static method, and all handles for static methods with the same
        /// erased type share a lambda form. The form must not contain the types of the handle it is created for.
        /// </summary>
        [TestMethod]
        public void StringConstructorDoesNotChangeOtherHandles()
        {
            // the form is cached, so this only checks something as long as no other test uses the same types
            var lookup = MethodHandles.publicLookup();
            lookup.findConstructor(Class("java.lang.String"), MethodType.methodType(global::java.lang.Void.TYPE, Class("[B"), Int, Int, Int));

            const string signature = "(Ljava/lang/Object;III)Ljava/lang/Object;";
            var c = new TestClassBuilder("StaticHandle", AccessFlag.Public, 51);
            c.AddMethod("first", signature, 1, 4, (code, handlers) => code.Aload0().Areturn());
            c.AddMethod("call", "(Ljava/lang/invoke/MethodHandle;Ljava/lang/Object;)Ljava/lang/Object;", 5, 2, (code, handlers) => code
                .Aload0().Aload1().Iconst0().Iconst0().Iconst0()
                .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/invoke/MethodHandle", "invokeExact", signature))
                .Areturn());

            var loaded = c.Load();
            var handle = lookup.findStatic(loaded.JavaClass, "first", MethodType.methodType(Class("java.lang.Object"), Class("java.lang.Object"), Int, Int, Int));
            var argument = new object();
            loaded.GetRuntimeType().GetMethod("call").Invoke(null, [handle, argument]).Should().BeSameAs(argument);
        }

    }

}
