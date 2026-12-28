using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests for the classes the runtime defines to implement the functional interface of a LambdaMetafactory call site.
    /// </summary>
    [TestClass]
    public class LambdaMetafactoryTests
    {

        const BindingFlags AllDeclared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        const string ClassName = "LambdaMetafactoryTest";

        const string Source = """
            import java.io.Serializable;
            import java.util.ArrayList;
            import java.util.Arrays;
            import java.util.function.BiFunction;
            import java.util.function.Function;
            import java.util.function.IntSupplier;
            import java.util.function.Predicate;
            import java.util.function.Supplier;
            import java.util.function.ToIntFunction;
            import java.util.stream.IntStream;

            public class LambdaMetafactoryTest {

                interface Measure {
                    int apply(CharSequence cs);
                }

                interface Text extends CharSequence {
                }

                static final class Chars implements Text {

                    final String s;

                    Chars(String s) { this.s = s; }

                    public int length() { return s.length(); }

                    public char charAt(int index) { return s.charAt(index); }

                    public CharSequence subSequence(int start, int end) { return s.subSequence(start, end); }

                    public String toString() { return s; }

                }

                // each case returns its method reference when run is false, so that the test can check the class that
                // implements it before calling it, and the result of calling it when run is true

                public static Object unboundGhostMethod(boolean run) {
                    Function<CharSequence, Integer> f = CharSequence::length;
                    return run ? f.apply("abc") : f;
                }

                public static Object unboundGhostMethodOfGhostParameter(boolean run) {
                    Measure f = CharSequence::length;
                    return run ? f.apply(new StringBuilder("abcd")) : f;
                }

                public static Object unboundGhostDefaultMethod(boolean run) {
                    Function<CharSequence, IntStream> f = CharSequence::chars;
                    return run ? f.apply("ab").sum() : f;
                }

                public static Object unboundGhostMethodWithArgument(boolean run) {
                    BiFunction<CharSequence, Integer, Character> f = CharSequence::charAt;
                    return run ? f.apply("xyz", 1) : f;
                }

                public static Object unboundGhostMethodOfClass(boolean run) {
                    Function<String, Integer> f = CharSequence::length;
                    return run ? f.apply("hello") : f;
                }

                public static Object unboundGhostMethodOfSubinterface(boolean run) {
                    // javac 8 refers to the method as CharSequence.length, where it is declared
                    Function<Text, Integer> f = Text::length;
                    return run ? f.apply(new Chars("hi")) : f;
                }

                public static Object unboundObjectMethod(boolean run) {
                    ToIntFunction<CharSequence> f = CharSequence::hashCode;
                    return run ? f.applyAsInt("x") : f;
                }

                public static Object boundGhostMethod(boolean run) {
                    CharSequence cs = new StringBuilder("four");
                    IntSupplier f = cs::length;
                    return run ? f.getAsInt() : f;
                }

                public static Object boundGhostMethodOfSubinterface(boolean run) {
                    Text t = new Chars("abc");
                    IntSupplier f = t::length;
                    return run ? f.getAsInt() : f;
                }

                public static Object boundObjectMethod(boolean run) {
                    CharSequence cs = "x";
                    IntSupplier f = cs::hashCode;
                    return run ? f.getAsInt() : f;
                }

                public static Object boundObjectMethodWithArgument(boolean run) {
                    CharSequence cs = "x";
                    Predicate<Object> f = cs::equals;
                    return run ? f.test("x") : f;
                }

                public static Object boundObjectMethodOfSerializable(boolean run) {
                    Serializable s = 42;
                    Supplier<String> f = s::toString;
                    return run ? f.get() : f;
                }

                public static Object boundObjectMethodOfCloneable(boolean run) {
                    Cloneable c = new ArrayList<>(Arrays.asList(3, 4));
                    Supplier<String> f = c::toString;
                    return run ? f.get() : f;
                }

            }
            """;

        static readonly Dictionary<short, OpCode> opcodes = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(i => (OpCode)i.GetValue(null))
            .ToDictionary(i => i.Value);

        static Type type;

        [ClassInitialize]
        public static void ClassInitialize(TestContext context)
        {
            var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
            compiler.Compile();
            type = global::ikvm.runtime.Util.getRuntimeTypeFromClass(compiler.GetClass(ClassName));
        }

        static object Invoke(string name, bool run)
        {
            try
            {
                return type.GetMethod(name, AllDeclared).Invoke(null, [run]);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        /// <summary>
        /// Asserts that the methods of the given class pass an address exactly where the method they call takes one: as
        /// the receiver of an instance method of a value type, such as the wrapper value of a ghost interface, and for a
        /// by-reference parameter. The CLR doesn't verify the IL, so a ghost interface's method that gets its wrapper
        /// value or an object instead of an address reads the object's method table pointer as the reference, and the
        /// crash that follows cannot be caught. The tests check this before they call the method reference, so that a
        /// failure doesn't end the whole test run. The methods of these classes have no branches, so the stack is simply
        /// followed from the first instruction to the return.
        /// </summary>
        static void ShouldPassAddressesWhereTaken(Type lambda)
        {
            var errors = new List<string>();
            foreach (var method in lambda.GetMethods(AllDeclared))
            {
                var il = method.GetMethodBody().GetILAsByteArray();

                // whether each value on the stack is an address
                var stack = new Stack<bool>();

                for (int pos = 0; pos < il.Length;)
                {
                    var b = il[pos++];
                    var opcode = b == 0xFE ? opcodes[unchecked((short)(0xFE00 | il[pos++]))] : opcodes[b];
                    var operand = pos;
                    pos += opcode.OperandType switch
                    {
                        OperandType.InlineNone => 0,
                        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                        OperandType.InlineVar => 2,
                        OperandType.InlineI8 or OperandType.InlineR => 8,
                        OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, pos),
                        _ => 4,
                    };

                    opcode.FlowControl.Should().BeOneOf([FlowControl.Next, FlowControl.Call, FlowControl.Return], "{0} should have no branches", method);
                    if (opcode == OpCodes.Ret)
                        break;

                    if (opcode == OpCodes.Dup)
                    {
                        stack.Push(stack.Peek());
                    }
                    else if (opcode == OpCodes.Call || opcode == OpCodes.Callvirt || opcode == OpCodes.Newobj)
                    {
                        var callee = method.Module.ResolveMethod(BitConverter.ToInt32(il, operand));
                        var parameters = callee.GetParameters();
                        for (int i = parameters.Length - 1; i >= 0; i--)
                        {
                            var address = stack.Pop();
                            if (address != parameters[i].ParameterType.IsByRef)
                                errors.Add($"{lambda.Name}.{method.Name} passes {(address ? "an address" : "a value")} as argument {i} of {callee.DeclaringType}.{callee.Name}");
                        }

                        if (callee.IsStatic == false && opcode != OpCodes.Newobj)
                        {
                            var address = stack.Pop();
                            if (address != callee.DeclaringType.IsValueType)
                                errors.Add($"{lambda.Name}.{method.Name} passes {(address ? "an address" : "a value")} as the receiver of {callee.DeclaringType}.{callee.Name}");
                        }

                        if (opcode == OpCodes.Newobj)
                            stack.Push(false);
                        else if (callee is MethodInfo m && m.ReturnType != typeof(void))
                            stack.Push(m.ReturnType.IsByRef);
                    }
                    else
                    {
                        for (int i = Pops(opcode.StackBehaviourPop); i > 0; i--)
                            stack.Pop();

                        var address = opcode == OpCodes.Ldloca || opcode == OpCodes.Ldloca_S || opcode == OpCodes.Ldarga || opcode == OpCodes.Ldarga_S || opcode == OpCodes.Ldflda || opcode == OpCodes.Ldsflda || opcode == OpCodes.Ldelema;
                        for (int i = Pushes(opcode.StackBehaviourPush); i > 0; i--)
                            stack.Push(address);
                    }
                }
            }

            errors.Should().BeEmpty();
        }

        static int Pops(StackBehaviour behaviour) => behaviour switch
        {
            StackBehaviour.Pop0 => 0,
            StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
            StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi => 2,
            StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8 or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref or StackBehaviour.Popref_popi_pop1 => 3,
            _ => throw new NotSupportedException(behaviour.ToString()),
        };

        static int Pushes(StackBehaviour behaviour) => behaviour switch
        {
            StackBehaviour.Push0 => 0,
            StackBehaviour.Push1 or StackBehaviour.Pushi or StackBehaviour.Pushi8 or StackBehaviour.Pushr4 or StackBehaviour.Pushr8 or StackBehaviour.Pushref => 1,
            StackBehaviour.Push1_push1 => 2,
            _ => throw new NotSupportedException(behaviour.ToString()),
        };

        [TestMethod]
        [DataRow("unboundGhostMethod", "3")]
        [DataRow("unboundGhostMethodOfGhostParameter", "4")]
        [DataRow("unboundGhostDefaultMethod", "195")]
        [DataRow("unboundGhostMethodWithArgument", "y")]
        [DataRow("unboundGhostMethodOfClass", "5")]
        [DataRow("unboundGhostMethodOfSubinterface", "2")]
        [DataRow("unboundObjectMethod", "120")]
        [DataRow("boundGhostMethod", "4")]
        [DataRow("boundGhostMethodOfSubinterface", "3")]
        [DataRow("boundObjectMethod", "120")]
        [DataRow("boundObjectMethodWithArgument", "true")]
        [DataRow("boundObjectMethodOfSerializable", "42")]
        [DataRow("boundObjectMethodOfCloneable", "[3, 4]")]
        public void MethodReferenceWithGhostInterfaceReceiver(string name, string expected)
        {
            // the methods of a ghost interface take their wrapper value by reference, and the methods of
            // java.lang.Object the object itself
            ShouldPassAddressesWhereTaken(Invoke(name, false).GetType());
            global::java.lang.String.valueOf(Invoke(name, true)).Should().Be(expected);
        }

    }

}
