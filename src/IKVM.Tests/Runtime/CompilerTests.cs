using System;
using System.Linq;
using System.Reflection;
using System.Text;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests for the bytecode to IL compiler. The snapshot tests compare the IL the runtime emits for a method against a
    /// recorded listing, so that changes to how the compiler works can be checked to not change what it produces.
    /// </summary>
    [TestClass]
    public class CompilerTests
    {

        const BindingFlags AllDeclared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        const string SnapshotClassName = "CompilerSnapshotTest";
        const string FinalizerClassName = "CompilerSnapshotFinalizer";

        const string SnapshotSource = """
            public class CompilerSnapshotTest {

                static int counter;

                int field;

                long longField;

                public CompilerSnapshotTest() { }

                static void f() { }

                static int g(int x) { return x; }

                static void h(Throwable t) { }

                static int arithmetic(int a, int b) { return ((a + b) * (a - b) / b % 7) << 2 >> 1 >>> 1 ^ a | b & ~a; }

                static long longs(long a, long b, int s) { return (a * b + a / b - a % b) << s >> s >>> s ^ (a | b & ~a); }

                static double doubles(double a, double b) { return a * b / 3.0 + a % b - -a; }

                static float floats(float a, float b) { return a * b / 3.0f + a % b - -a; }

                static int conversions(double d, long l, float f, int i) { return (int) d + (int) l + (int) f + (byte) i + (char) i + (short) i + (int) (long) d + (int) (float) l + (int) (double) f; }

                static int compares(long a, long b, double c, double d, float e, float f) { int r = 0; if (a < b) r++; if (c > d) r += 2; if (c <= d) r += 4; if (e < f) r += 8; if (e >= f) r += 16; return r; }

                static int loop(int n) { int s = 0; for (int i = 0; i < n; i++) s += i; return s; }

                static int whileTrueBreak(int n) { int i = 0; while (true) { if (i > n) break; i += 2; } return i; }

                static int tableSwitch(int x) { switch (x) { case 0: return 10; case 1: return 11; case 2: return 12; default: return -1; } }

                static int lookupSwitch(int x) { switch (x) { case 1: return 1; case 1000: return 2; case -5: return 3; default: return 0; } }

                static int stringSwitch(String s) { switch (s) { case "a": return 1; case "b": return 2; default: return 0; } }

                static int tryCatch(int x) { try { f(); return x; } catch (RuntimeException e) { h(e); return -1; } }

                static int tryCatchUnused(int x) { try { f(); return x; } catch (RuntimeException e) { return -1; } }

                static int tryCatchThrowable(int x) { try { f(); return x; } catch (Throwable t) { return -1; } }

                static int tryFinally(int x) { try { f(); return x; } finally { counter++; } }

                static int tryCatchFinally(int x) { try { f(); } catch (IllegalStateException e) { return 1; } catch (RuntimeException e) { return 2; } finally { counter++; } return x; }

                static int nestedTry(int x) { try { try { f(); } finally { counter++; } } catch (Exception e) { return -1; } finally { counter--; } return x; }

                static int breakContinueInTry(int n) { int i = 0; while (true) { try { if (i++ > n) break; if (i == 2) continue; f(); } catch (RuntimeException e) { continue; } finally { counter++; } } return i; }

                @SuppressWarnings("finally")
                static int returnInFinally(int x) { try { f(); return x; } finally { if (x > 0) return -x; } }

                static void sync(Object o) { synchronized (o) { f(); } }

                static int syncReturn(Object o, int x) { synchronized (o) { if (x > 0) return x; f(); } return 0; }

                static synchronized int staticSync(int x) { f(); return x; }

                synchronized int instanceSync() { return field++; }

                static Object newWithBranch(boolean b) { return new StringBuilder(b ? "a" : "b"); }

                static Object arrays(int n) { int[] a = new int[n]; long[] l = new long[n]; Object[] o = new String[n]; int[][] m = new int[n][n]; a[0] = m.length; l[0] = a[0]; o[0] = "x"; m[0][0] = a.length; return o; }

                static int arrayOps(byte[] b, char[] c, short[] s, boolean[] z, float[] f, double[] d) { b[0] = 1; c[0] = 'c'; s[0] = 2; z[0] = true; f[0] = 1.5f; d[0] = 2.5; return b[0] + c[0] + s[0] + (z[0] ? 1 : 0) + (int) f[0] + (int) d[0]; }

                static boolean instanceOf(Object o) { return o instanceof String && ((String) o).length() > 0; }

                static void throwNew() { throw new IllegalStateException("x"); }

                static void rethrow(RuntimeException e) { throw e; }

                static String concat(String a, int b, long c, Object d) { return a + b + c + d; }

                int instanceField(CompilerSnapshotTest other) { this.field = other.field + 1; return field; }

                static int staticField() { counter += 2; return counter; }

                static int ternaryInCall(boolean b, int x) { return g(b ? x : -x) + g(x); }

                static int dupArray(int[] a, int i) { return a[i]++ + a[i]--; }

                static long dupLongArray(long[] a, int i) { return a[i]++ + --a[i]; }

                static int dupStaticField() { return counter++; }

                long dupLongField() { return longField++; }

                static void interfaceCall(java.util.List<String> l) { l.add("x"); l.size(); }

                static int virtualCall(Object o) { return o.hashCode() + o.toString().length(); }

                static int returnFromLoopWithFinally(int n) { for (int i = 0; i < n; i++) { try { if (i == 3) return i; } finally { counter++; } } return -1; }

                static int manyArgsWithTry(int a, int b, int c, int d, int e) { try { e++; d = g(e); } catch (RuntimeException ex) { a = -1; } return a + b + c + d + e; }

                static long wideLocals(long a, double b) { long c = a; double d = b; c += 1; d *= 2; return c + (long) d; }

            }

            class CompilerSnapshotFinalizer {

                CompilerSnapshotFinalizer(int x) { if (x > 0) throw new IllegalArgumentException(); }

                protected void finalize() { }

            }
            """;

        const string NullOrThisClassName = "CompilerNullOrThis";
        const string NullOrThisFinalClassName = "CompilerNullOrThisFinal";
        const string NullOrThisSequenceClassName = "CompilerNullOrThisSequence";

        /// <summary>
        /// Uses a reference that is null on one path and 'this' on the other, which must not be taken for 'this'.
        /// </summary>
        const string NullOrThisSource = """
            public class CompilerNullOrThis {

                int field;

                long longField;

                public CompilerNullOrThis() { }

                private String privateMethod() { return "called"; }

                final String finalMethod() { return "called"; }

                String virtualMethod() { return "called"; }

                String callPrivate(boolean b) { return (b ? null : this).privateMethod(); }

                String callFinal(boolean b) { return (b ? null : this).finalMethod(); }

                String callVirtual(boolean b) { return (b ? null : this).virtualMethod(); }

                int assignField(boolean b, int v) { return (b ? null : this).field = v; }

                long assignLongField(boolean b, long v) { return (b ? null : this).longField = v; }

                static String take(CharSequence s, Object o) { return o == null ? "null" : "called"; }

                String passAfterGhost(boolean b) { return take("s", b ? null : this); }

            }

            final class CompilerNullOrThisFinal {

                public CompilerNullOrThisFinal() { }

                String method() { return "called"; }

                String call(boolean b) { return (b ? null : this).method(); }

            }

            class CompilerNullOrThisSequence implements CharSequence {

                public CompilerNullOrThisSequence() { }

                public int length() { return 1; }

                public char charAt(int index) { return 's'; }

                public CharSequence subSequence(int start, int end) { return this; }

                static String take(CharSequence s, Object self) { return s == null ? "null" : s == self ? "called" : "another object"; }

                String pass(boolean b) { return take(b ? null : this, this); }

            }
            """;

        static LoadedClass snapshotClass;
        static Type snapshotType;
        static LoadedClass finalizerClass;
        static Type finalizerType;
        static Type nullOrThisType;
        static Type nullOrThisFinalType;
        static Type nullOrThisSequenceType;

        [ClassInitialize]
        public static void ClassInitialize(TestContext context)
        {
            var compiler = new InMemoryCompiler([new InMemoryCodeUnit(SnapshotClassName, SnapshotSource)]);
            compiler.Compile();

            snapshotClass = LoadedClass.Load(SnapshotClassName, compiler.GetClassBytes(SnapshotClassName));
            snapshotType = snapshotClass.GetRuntimeType();
            finalizerClass = LoadedClass.Load(FinalizerClassName, compiler.GetClassBytes(FinalizerClassName));
            finalizerType = finalizerClass.GetRuntimeType();

            var nullOrThis = new InMemoryCompiler([new InMemoryCodeUnit(NullOrThisClassName, NullOrThisSource)]);
            nullOrThis.Compile();
            nullOrThisType = LoadedClass.Load(NullOrThisClassName, nullOrThis.GetClassBytes(NullOrThisClassName)).GetRuntimeType();
            nullOrThisFinalType = LoadedClass.Load(NullOrThisFinalClassName, nullOrThis.GetClassBytes(NullOrThisFinalClassName)).GetRuntimeType();
            nullOrThisSequenceType = LoadedClass.Load(NullOrThisSequenceClassName, nullOrThis.GetClassBytes(NullOrThisSequenceClassName)).GetRuntimeType();
        }

        static void SkipIfEmittingSymbols()
        {
            // emitting symbols changes how locals are allocated, which changes the IL
            if (JVM.EmitSymbols)
                Assert.Inconclusive("Compiler snapshots are recorded without symbols.");
        }

        /// <summary>
        /// Formats every compiled method with the given name.
        /// </summary>
        static string FormatMethods(LoadedClass clazz, Type type, string name)
        {
            var methods = type.GetMethods(AllDeclared).Cast<MethodBase>().Concat(type.GetConstructors(AllDeclared))
                .Where(i => i.Name == name)
                .Select(i => ILFormatter.Format(i, type, offset => clazz.Type.GetSourceLineNumber(i, offset)))
                .OrderBy(i => i, StringComparer.Ordinal)
                .ToArray();

            methods.Should().NotBeEmpty("a method named {0} should have been compiled", name);
            return string.Join("\n", methods);
        }

        [DataTestMethod]
        [DataRow("arithmetic")]
        [DataRow("longs")]
        [DataRow("doubles")]
        [DataRow("floats")]
        [DataRow("conversions")]
        [DataRow("compares")]
        [DataRow("loop")]
        [DataRow("whileTrueBreak")]
        [DataRow("tableSwitch")]
        [DataRow("lookupSwitch")]
        [DataRow("stringSwitch")]
        [DataRow("tryCatch")]
        [DataRow("tryCatchUnused")]
        [DataRow("tryCatchThrowable")]
        [DataRow("tryFinally")]
        [DataRow("tryCatchFinally")]
        [DataRow("nestedTry")]
        [DataRow("breakContinueInTry")]
        [DataRow("returnInFinally")]
        [DataRow("sync")]
        [DataRow("syncReturn")]
        [DataRow("staticSync")]
        [DataRow("instanceSync")]
        [DataRow("newWithBranch")]
        [DataRow("arrays")]
        [DataRow("arrayOps")]
        [DataRow("instanceOf")]
        [DataRow("throwNew")]
        [DataRow("rethrow")]
        [DataRow("concat")]
        [DataRow("instanceField")]
        [DataRow("staticField")]
        [DataRow("ternaryInCall")]
        [DataRow("dupArray")]
        [DataRow("dupLongArray")]
        [DataRow("dupStaticField")]
        [DataRow("dupLongField")]
        [DataRow("interfaceCall")]
        [DataRow("virtualCall")]
        [DataRow("returnFromLoopWithFinally")]
        [DataRow("manyArgsWithTry")]
        [DataRow("wideLocals")]
        public void JavacMethodSnapshot(string name)
        {
            SkipIfEmittingSymbols();
            SnapshotAssert.Match($"{SnapshotClassName}.{name}", FormatMethods(snapshotClass, snapshotType, name));
        }

        [TestMethod]
        public void ConstructorOfClassWithFinalizerSnapshot()
        {
            SkipIfEmittingSymbols();
            SnapshotAssert.Match($"{FinalizerClassName}..ctor", FormatMethods(finalizerClass, finalizerType, ".ctor"));
        }

        static object Invoke(Type type, string name, params object[] args)
        {
            return InvokeInstance(type, null, name, args);
        }

        /// <summary>
        /// Calls the method with the given name on <paramref name="instance"/>, or as a static method if that is null.
        /// An exception of the method is thrown as it is, without the one that reflection wraps it in.
        /// </summary>
        static object InvokeInstance(Type type, object instance, string name, params object[] args)
        {
            try
            {
                return type.GetMethod(name, AllDeclared).Invoke(instance, args);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        /// <summary>
        /// Calling a method on a reference that is null on one path and 'this' on the other throws if it is null,
        /// whether the method is private, final or can be overridden.
        /// </summary>
        [TestMethod]
        [DataRow("callPrivate")]
        [DataRow("callFinal")]
        [DataRow("callVirtual")]
        public void CallOnNullOrThisChecksForNull(string name)
        {
            // a method that cannot be overridden is called on 'this' without a null check, which must not happen to a
            // reference that may be null; the NullReferenceException becomes a NullPointerException once Java code
            // catches it
            var o = Activator.CreateInstance(nullOrThisType);
            InvokeInstance(nullOrThisType, o, name, false).Should().Be("called");
            FluentActions.Invoking(() => InvokeInstance(nullOrThisType, o, name, true)).Should().Throw<NullReferenceException>();
        }

        /// <summary>
        /// Calling a method of a final class, which can't be overridden either, on a reference that is null on one path
        /// and 'this' on the other throws if it is null.
        /// </summary>
        [TestMethod]
        public void CallOnNullOrThisOfFinalClassChecksForNull()
        {
            var o = Activator.CreateInstance(nullOrThisFinalType);
            InvokeInstance(nullOrThisFinalType, o, "call", false).Should().Be("called");
            FluentActions.Invoking(() => InvokeInstance(nullOrThisFinalType, o, "call", true)).Should().Throw<NullReferenceException>();
        }

        /// <summary>
        /// Assigning a field of a reference that is null on one path and 'this' on the other throws if it is null, and
        /// then does not change the field of 'this'.
        /// </summary>
        [TestMethod]
        [DataRow("assignField", "field", 7)]
        [DataRow("assignLongField", "longField", 7L)]
        public void AssigningFieldOfNullOrThisChecksForNull(string name, string field, object value)
        {
            // the assigned value is duplicated below the receiver, which moves the receiver through a temporary; 'this'
            // is not kept there but loaded again from argument 0
            var o = Activator.CreateInstance(nullOrThisType);
            var f = nullOrThisType.GetField(field, AllDeclared);
            FluentActions.Invoking(() => InvokeInstance(nullOrThisType, o, name, true, value)).Should().Throw<NullReferenceException>();
            f.GetValue(o).Should().NotBe(value, "the field must not be assigned");
            InvokeInstance(nullOrThisType, o, name, false, value).Should().Be(value);
            f.GetValue(o).Should().Be(value);
        }

        /// <summary>
        /// A reference that is null on one path and 'this' on the other is passed to a method as it is, also after an
        /// argument of a ghost interface type. That is an interface which the runtime compiles to a value type, here
        /// 'java.lang.CharSequence'.
        /// </summary>
        [TestMethod]
        [DataRow(false, "called")]
        [DataRow(true, "null")]
        public void NullOrThisPassedAfterAGhostArgumentKeepsItsValue(bool b, string expected)
        {
            // the arguments after one of a ghost interface type are moved through temporaries, like the receiver above
            var o = Activator.CreateInstance(nullOrThisType);
            InvokeInstance(nullOrThisType, o, "passAfterGhost", b).Should().Be(expected);
        }

        /// <summary>
        /// A reference that is null on one path and 'this' on the other is passed to a method as it is if the type of
        /// the parameter is a ghost interface, here 'java.lang.CharSequence', which its class implements.
        /// </summary>
        [TestMethod]
        [DataRow(false, "called")]
        [DataRow(true, "null")]
        public void NullOrThisPassedAsAGhostKeepsItsValue(bool b, string expected)
        {
            // a reference passed as a ghost interface is wrapped, but 'this' is taken to point at a wrapper already
            var o = Activator.CreateInstance(nullOrThisSequenceType);
            InvokeInstance(nullOrThisSequenceType, o, "pass", b).Should().Be(expected);
        }

        /// <summary>
        /// Calling a method on local 0 throws if null has been stored there in place of 'this'.
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void CallOnLocalZeroAfterStoringNullChecksForNull(bool isFinal)
        {
            // javac never assigns to 'this', but the JVM allows local 0 to be overwritten, here with null on one path
            var c = new TestClassBuilder(isFinal ? "CompilerNullLocalZeroFinal" : "CompilerNullLocalZeroPrivate");
            c.AddDefaultConstructor();
            c.AddMethod(isFinal ? AccessFlag.Final : AccessFlag.Private, "target", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Ldc(c.Constants.GetOrAddString("called")).Areturn());
            c.AddMethod(AccessFlag.Public, "m", "(Z)Ljava/lang/String;", 1, 2, (code, handlers) =>
            {
                var target = c.Constants.GetOrAddMethodref(c.Name, "target", "()Ljava/lang/String;");
                var join = code.DefineLabel();
                code.Iload1();
                code.Ifeq(join);
                code.AconstNull();
                code.Astore0();
                code.MarkLabel(join);
                code.Aload0();
                if (isFinal)
                    code.InvokeVirtual(target);
                else
                    code.InvokeSpecial(target);
                code.Areturn();
            });

            var type = c.Load().GetRuntimeType();
            var o = Activator.CreateInstance(type);
            InvokeInstance(type, o, "m", false).Should().Be("called");
            FluentActions.Invoking(() => InvokeInstance(type, o, "m", true)).Should().Throw<NullReferenceException>();
        }

        [TestMethod]
        public void BackwardBranchWithValueOnStack()
        {
            // the loop body is only reachable by a backward branch, with the running total on the stack, which the
            // CLR does not allow, so the compiler must move the stack into locals
            var c = new TestClassBuilder("CompilerBackwardStack");
            c.AddMethod("m", "(I)I", 2, 1, (code, handlers) =>
            {
                var body = code.DefineLabel();
                var test = code.DefineLabel();
                code.Iconst0();
                code.Goto(test);
                code.MarkLabel(body);
                code.Iload0();
                code.Iadd();
                code.Iinc(0, -1);
                code.MarkLabel(test);
                code.Iload0();
                code.Ifne(body);
                code.Ireturn();
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "m", 0).Should().Be(0);
            Invoke(type, "m", 4).Should().Be(10);

            SkipIfEmittingSymbols();
            SnapshotAssert.Match("CompilerBackwardStack.m", FormatMethods(clazz, type, "m"));
        }

        [TestMethod]
        public void TwoUninitializedObjectsStoredInOneLocal()
        {
            var c = new TestClassBuilder("CompilerUninitializedLocalTwice");
            c.AddMethod("m", "()Ljava/lang/String;", 3, 1, (code, handlers) =>
            {
                foreach (var text in new[] { "first", "second" })
                {
                    code.New(c.Class("java/lang/StringBuilder"));
                    code.Astore0();
                    code.Aload0();
                    code.LoadConstant(c.Constants.GetOrAddString(text));
                    code.InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/StringBuilder", "<init>", "(Ljava/lang/String;)V"));
                    code.Aload0();
                    code.InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/StringBuilder", "toString", "()Ljava/lang/String;"));
                    if (text == "first")
                        code.Pop();
                }

                code.Areturn();
            });

            Invoke(c.Load().GetRuntimeType(), "m").Should().Be("second");
        }

        [TestMethod]
        public void UninitializedObjectStoredInLocal()
        {
            var c = new TestClassBuilder("CompilerUninitializedLocal");
            c.AddMethod("m", "()Ljava/lang/Object;", 2, 1, (code, handlers) =>
            {
                code.New(c.Class("java/lang/Object"));
                code.Dup();
                code.Astore0();
                code.InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"));
                code.Aload0();
                code.Areturn();
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "m").Should().NotBeNull();

            SkipIfEmittingSymbols();
            SnapshotAssert.Match("CompilerUninitializedLocal.m", FormatMethods(clazz, type, "m"));
        }

        [TestMethod]
        public void BranchIntoMiddleOfTryBlock()
        {
            var c = new TestClassBuilder("CompilerBranchIntoTry");
            c.AddMethod("thrower", "(I)V", 2, 1, (code, handlers) =>
            {
                var ok = code.DefineLabel();
                code.Iload0();
                code.Ifeq(ok);
                code.New(c.Class("java/lang/IllegalStateException"));
                code.Dup();
                code.InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/IllegalStateException", "<init>", "()V"));
                code.Athrow();
                code.MarkLabel(ok);
                code.Return();
            });
            c.AddMethod("m", "(II)I", 1, 2, (code, handlers) =>
            {
                var target = code.DefineLabel();
                code.Iload0();
                code.Ifeq(target);
                var start = code.Offset;
                code.Iconst0();
                code.InvokeStatic(c.Constants.GetOrAddMethodref(c.Name, "thrower", "(I)V"));
                code.MarkLabel(target);
                code.Iload1();
                code.InvokeStatic(c.Constants.GetOrAddMethodref(c.Name, "thrower", "(I)V"));
                var end = code.Offset;
                code.Iconst1();
                code.Ireturn();
                var handler = code.Offset;
                code.Pop();
                code.IconstM1();
                code.Ireturn();
                handlers.Add((start, end, handler, c.Class("java/lang/IllegalStateException")));
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "m", 0, 0).Should().Be(1);
            Invoke(type, "m", 1, 0).Should().Be(1);
            Invoke(type, "m", 0, 1).Should().Be(-1);
            Invoke(type, "m", 1, 1).Should().Be(-1);

            SkipIfEmittingSymbols();
            SnapshotAssert.Match("CompilerBranchIntoTry.m", FormatMethods(clazz, type, "m"));
        }

        [TestMethod]
        public void ReturnWithExtraValuesOnStack()
        {
            var c = new TestClassBuilder("CompilerReturnJunk");
            c.AddMethod("m", "()I", 3, 0, (code, handlers) => code.Iconst5().Iconst4().Iconst1().Ireturn());
            c.AddMethod("v", "()V", 2, 0, (code, handlers) => code.Iconst5().Iconst4().Return());
            c.AddMethod("t", "()I", 3, 0, (code, handlers) =>
            {
                var start = code.Offset;
                code.Iconst5();
                code.InvokeStatic(c.F);
                code.Iconst1();
                code.Ireturn();
                var end = code.Offset;
                code.Pop();
                code.IconstM1();
                code.Ireturn();
                handlers.Add((start, end, end, c.Class("java/lang/Exception")));
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "m").Should().Be(1);
            Invoke(type, "v").Should().BeNull();
            Invoke(type, "t").Should().Be(1);

            SkipIfEmittingSymbols();
            SnapshotAssert.Match("CompilerReturnJunk.m", FormatMethods(clazz, type, "m"));
            SnapshotAssert.Match("CompilerReturnJunk.v", FormatMethods(clazz, type, "v"));
            SnapshotAssert.Match("CompilerReturnJunk.t", FormatMethods(clazz, type, "t"));
        }

        [TestMethod]
        public void ValueOnStackWhenEnteringTryBlock()
        {
            // javac never leaves values on the stack when entering a try block, but the JVM allows it
            var c = new TestClassBuilder("CompilerStackIntoTry");
            c.AddMethod("m", "(I)I", 2, 1, (code, handlers) =>
            {
                code.Iconst5();
                var start = code.Offset;
                code.InvokeStatic(c.F);
                code.Iload0();
                code.Iadd();
                var end = code.Offset;
                code.Ireturn();
                var handler = code.Offset;
                code.Pop();
                code.IconstM1();
                code.Ireturn();
                handlers.Add((start, end, handler, c.Class("java/lang/Exception")));
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "m", 3).Should().Be(8);

            SkipIfEmittingSymbols();
            SnapshotAssert.Match("CompilerStackIntoTry.m", FormatMethods(clazz, type, "m"));
        }

        /// <summary>
        /// Besides the IL of a method, the compiler defines helpers in the class: the type of an invokedynamic call site with
        /// its field, static initializer and bootstrap stub, the type of a method type constant, and the stubs through which
        /// the class uses the members of a class that can't be loaded.
        /// </summary>
        [TestMethod]
        public void HelpersThatTheCompilerDefines()
        {
            const string Lookup = "java/lang/invoke/MethodHandles$Lookup";
            const string BootstrapSignature = "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;)Ljava/lang/invoke/CallSite;";

            // the bootstrap method links the call site to the method of the class that has its name and type
            var c = new TestClassBuilder("CompilerHelpers", AccessFlag.Public, 52);
            c.AddMethod("target", "(I)I", 2, 1, (code, handlers) => code.Iload0().Iconst1().Iadd().Ireturn());
            c.AddMethod("bootstrap", BootstrapSignature, 4, 4, (code, handlers) => code
                .Aload0().Ldc(c.Class(c.Name)).Aload1().Aload2()
                .InvokeVirtual(c.Constants.GetOrAddMethodref(Lookup, "findStatic", "(Ljava/lang/Class;Ljava/lang/String;Ljava/lang/invoke/MethodType;)Ljava/lang/invoke/MethodHandle;"))
                .Astore3()
                .New(c.Class("java/lang/invoke/ConstantCallSite")).Dup().Aload3()
                .InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/invoke/ConstantCallSite", "<init>", "(Ljava/lang/invoke/MethodHandle;)V"))
                .Areturn());
            c.Attributes.BootstrapMethods(e => e.Method(c.Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeStatic, c.Constants.GetOrAddMethodref(c.Name, "bootstrap", BootstrapSignature)), a => { }));
            c.AddMethod("callSite", "(I)I", 1, 1, (code, handlers) => code.Iload0().InvokeDynamic(c.Constants.GetOrAddInvokeDynamic(0, "target", "(I)I"), 0, 0).Ireturn());
            c.AddMethod("methodType", "()Ljava/lang/Object;", 1, 0, (code, handlers) => code.Ldc(c.Constants.GetOrAddMethodType("(I)V")).Areturn());
            c.AddMethod("missing", "(I)V", 1, 1, (code, handlers) => code.Iload0().InvokeStatic(c.Constants.GetOrAddMethodref("missing/Missing", "m", "(I)V")).Return());
            c.AddMethod("missingField", "()I", 1, 0, (code, handlers) => code.GetStatic(c.Constants.GetOrAddFieldref("missing/Missing", "f", "I")).Ireturn());

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "callSite", 1).Should().Be(2);
            Invoke(type, "methodType").ToString().Should().Be("(int)void");
            FluentActions.Invoking(() => Invoke(type, "missing", 1)).Should().Throw<java.lang.NoClassDefFoundError>();
            FluentActions.Invoking(() => Invoke(type, "missingField")).Should().Throw<java.lang.NoClassDefFoundError>();

            SkipIfEmittingSymbols();
            var listing = new StringBuilder();
            foreach (var name in new[] { "callSite", "methodType", "missing", "missingField", "__<>MHC" })
                listing.Append(FormatMethods(clazz, type, name)).Append('\n');

            // in the order in which they are defined; the name of a call site's type also counts the helper types before it
            foreach (var nested in type.GetNestedTypes(BindingFlags.NonPublic).OrderBy(i => i.MetadataToken))
            {
                listing.Append(".class ").Append(nested.Name).Append('\n');
                foreach (var method in nested.GetConstructors(AllDeclared).Cast<MethodBase>().Concat(nested.GetMethods(AllDeclared)))
                    listing.Append(ILFormatter.Format(method, type, offset => -1)).Append('\n');
            }

            SnapshotAssert.Match("CompilerHelpers", listing.ToString());
        }

        /// <summary>
        /// A method type constant loads as the type that it describes, and a method handle constant as a handle to the
        /// method that it refers to.
        /// </summary>
        [TestMethod]
        public void MethodTypeAndMethodHandleConstantsLoad()
        {
            var c = new TestClassBuilder("CompilerMethodConstants", AccessFlag.Public, 52);
            c.AddMethod("type", "()Ljava/lang/invoke/MethodType;", 1, 0, (code, handlers) => code.Ldc(c.Constants.GetOrAddMethodType("(ILjava/lang/String;)J")).Areturn());
            c.AddMethod("handle", "()Ljava/lang/invoke/MethodHandle;", 1, 0, (code, handlers) => code.Ldc(c.Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeStatic, c.F)).Areturn());

            var type = c.Load().GetRuntimeType();
            Invoke(type, "type").ToString().Should().Be("(int,String)long");
            Invoke(type, "handle").ToString().Should().Be("MethodHandle()void");
        }

        /// <summary>
        /// The class keeps a field for each of its method type constants. One that names a class that is missing when the
        /// constant is compiled is looked up when it is first used.
        /// </summary>
        [TestMethod]
        public void MethodTypeConstantsHaveFieldsOfTheirOwn()
        {
            var c = new TestClassBuilder("CompilerMethodTypes", AccessFlag.Public, 52);
            void AddConstant(string name, string descriptor) => c.AddMethod(name, "()Ljava/lang/Object;", 1, 0, (code, handlers) => code.Ldc(c.Constants.GetOrAddMethodType(descriptor)).Areturn());
            AddConstant("ofInt", "(I)V");
            AddConstant("ofLong", "(J)V");
            AddConstant("ofLate", "(LCompilerLateArgument;)V");
            AddConstant("ofLateArray", "([LCompilerLateArgument;)V");

            // the class is there when the methods run
            var loader = new ByteArrayClassLoader();
            var type = c.Load(loader).GetRuntimeType();
            new TestClassBuilder("CompilerLateArgument").Load(loader);

            // the second time from the field
            for (int i = 0; i < 2; i++)
            {
                Invoke(type, "ofInt").ToString().Should().Be("(int)void");
                Invoke(type, "ofLong").ToString().Should().Be("(long)void");
                Invoke(type, "ofLate").ToString().Should().Be("(CompilerLateArgument)void");
                Invoke(type, "ofLateArray").ToString().Should().Be("(CompilerLateArgument[])void");
            }
        }

        /// <summary>
        /// A method handle constant that refers to a method which the class can't access, here a private one of another
        /// class, throws an error when it is loaded.
        /// </summary>
        [TestMethod]
        public void HandleOfInaccessibleMethodThrows()
        {
            // a private method
            var c = new TestClassBuilder("CompilerInaccessibleHandle", AccessFlag.Public, 52);
            c.AddMethod("m", "()Ljava/lang/Object;", 1, 0, (code, handlers) => code
                .Ldc(c.Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeStatic, c.Constants.GetOrAddMethodref("java/lang/Integer", "toUnsignedString0", "(II)Ljava/lang/String;")))
                .Areturn());

            var type = c.Load().GetRuntimeType();
            FluentActions.Invoking(() => Invoke(type, "m")).Should().Throw<java.lang.IncompatibleClassChangeError>().Which.getCause().Should().BeOfType<java.lang.IllegalAccessException>();
        }

        [TestMethod]
        public void FinallyBlockThatNeverCompletes()
        {
            // static int m(int x) { if (x != 0) { try { f(); } finally { throw new RuntimeException(); } } return x; }, but
            // with the code that rethrows the exception after the finally block, which javac leaves out
            var c = new TestClassBuilder("CompilerEndlessFinally");
            c.AddMethod("m", "(I)I", 2, 2, (code, handlers) =>
            {
                void EmitThrow() => code.New(c.Class("java/lang/RuntimeException")).Dup().InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/RuntimeException", "<init>", "()V")).Athrow();

                var after = code.DefineLabel();
                code.Iload0().Ifeq(after);
                var start = code.Offset;
                code.InvokeStatic(c.F);
                var end = code.Offset;
                EmitThrow();
                code.MarkLabel(after).Iload0().Ireturn();
                var handler = code.Offset;
                code.Astore1();
                EmitThrow();
                code.Aload1().Athrow();
                handlers.Add(((ushort)start, (ushort)end, (ushort)handler, default));
            });

            var type = c.Load().GetRuntimeType();
            Invoke(type, "m", 0).Should().Be(0);
            FluentActions.Invoking(() => Invoke(type, "m", 1)).Should().Throw<java.lang.RuntimeException>();
        }

        [TestMethod]
        public void UnreachableCode()
        {
            var c = new TestClassBuilder("CompilerUnreachable");
            c.AddMethod("m", "(I)I", 1, 1, (code, handlers) =>
            {
                var target = code.DefineLabel();
                code.Goto(target);
                code.Iconst5();
                code.Ireturn();
                code.MarkLabel(target);
                code.Iload0();
                code.Ireturn();
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "m", 7).Should().Be(7);

            SkipIfEmittingSymbols();
            SnapshotAssert.Match("CompilerUnreachable.m", FormatMethods(clazz, type, "m"));
        }

        [TestMethod]
        public void VerifyErrorIsThrownWhenMethodIsCalled()
        {
            var c = new TestClassBuilder("CompilerVerifyError");
            c.AddMethod("m", "()V", 1, 0, (code, handlers) => code.Pop().Return());

            using var listener = new WarningListener();
            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            FluentActions.Invoking(() => Invoke(type, "m")).Should().Throw<java.lang.VerifyError>();
            FluentActions.Invoking(() => clazz.JavaClass.getDeclaredMethods()).Should().Throw<java.lang.VerifyError>();
            listener.About("CompilerVerifyError.m()V").Should().Equal("EmittedVerificationError");
        }

        /// <summary>
        /// If a method of a class does not verify, 'getDeclaredMethods' and 'getDeclaredConstructors' throw a
        /// VerifyError whose message is the name of the class.
        /// </summary>
        [TestMethod]
        public void VerifyErrorFromReflectionNamesTheClass()
        {
            var c = new TestClassBuilder("CompilerVerifyErrorReflection");
            c.AddDefaultConstructor();
            c.AddMethod("m", "()V", 1, 0, (code, handlers) => code.Pop().Return());

            var clazz = c.Load().JavaClass;
            FluentActions.Invoking(() => clazz.getDeclaredMethods()).Should().Throw<java.lang.VerifyError>()
                .Which.getMessage().Should().Be("CompilerVerifyErrorReflection");
            FluentActions.Invoking(() => clazz.getDeclaredConstructors()).Should().Throw<java.lang.VerifyError>()
                .Which.getMessage().Should().Be("CompilerVerifyErrorReflection");
        }

        /// <summary>
        /// A catch-any handler can share the code that throws its exception again with a path that throws another
        /// reference, or null. Each of them throws what it has stored.
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void CatchAnyHandlerSharesItsRethrow(bool isNull)
        {
            // the catch-any handler stores its exception and rethrows it, but shares the code that rethrows with a path
            // that stores another reference, so it needs the exception and can't be compiled to a fault block; null
            // merged with the exception can be thrown without a cast
            var c = new TestClassBuilder(isNull ? "CompilerSharedRethrowNull" : "CompilerSharedRethrowObject");
            c.AddMethod("m", "(ZLjava/lang/Object;)V", 1, 3, (code, handlers) =>
            {
                var protect = code.DefineLabel();
                var rethrow = code.DefineLabel();
                code.Iload0();
                code.Ifeq(protect);
                if (isNull)
                    code.AconstNull();
                else
                    code.Aload1();
                code.Astore2();
                code.Goto(rethrow);
                code.MarkLabel(protect);
                var start = code.Offset;
                code.Aload1();
                code.Checkcast(c.Class("java/lang/Throwable"));
                code.Athrow();
                var handler = code.Offset;
                code.Astore2();
                code.MarkLabel(rethrow);
                code.Aload2();
                if (isNull == false)
                    code.Checkcast(c.Class("java/lang/Throwable"));
                code.Athrow();
                handlers.Add((start, handler, handler, default(ClassConstantHandle)));
            });

            var type = c.Load().GetRuntimeType();
            var e = new java.lang.IllegalStateException();
            FluentActions.Invoking(() => Invoke(type, "m", false, e)).Should().Throw<java.lang.IllegalStateException>().Which.Should().BeSameAs(e);

            // throwing null becomes a NullPointerException only once Java code catches it
            if (isNull)
                FluentActions.Invoking(() => Invoke(type, "m", true, e)).Should().Throw<NullReferenceException>();
            else
                FluentActions.Invoking(() => Invoke(type, "m", true, e)).Should().Throw<java.lang.IllegalStateException>().Which.Should().BeSameAs(e);
        }

        /// <summary>
        /// A catch-any handler whose own code gets back to its start can still throw the exception that it has stored
        /// before.
        /// </summary>
        [TestMethod]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public void CatchAnyHandlerGetsBackToItsStart(bool isNull, bool runsIntoIt)
        {
            // the handler gets back to its start once, by a jump or by running into it, and then throws what local 1 holds:
            // null or a String when the exception was caught, and that exception the second time
            var c = new TestClassBuilder($"CompilerHandlerAgain{(isNull ? "Null" : "String")}{(runsIntoIt ? "RunsInto" : "Jumps")}");
            c.AddMethod("m", "(Ljava/lang/Throwable;)V", 2, 4, (code, handlers) =>
            {
                var again = code.DefineLabel();
                var rethrow = code.DefineLabel();
                if (isNull)
                    code.AconstNull();
                else
                    code.Ldc(c.Constants.GetOrAddString("s"));
                code.Astore1();
                code.Iconst0();
                code.Istore2();
                var start = code.Offset;
                code.Aload0();
                code.Athrow();
                var end = code.Offset;
                if (runsIntoIt)
                {
                    code.MarkLabel(again);
                    code.Aload1();
                }
                var handler = code.Offset;
                if (runsIntoIt == false)
                    code.MarkLabel(again);
                code.Iload2();
                code.Ifne(rethrow);
                code.Iconst1();
                code.Istore2();
                code.Astore1();
                if (runsIntoIt == false)
                    code.Aload1();
                code.Goto(again);
                code.MarkLabel(rethrow);
                code.Astore3();
                code.Aload1();
                code.Checkcast(c.Class("java/lang/Throwable"));
                code.Athrow();
                handlers.Add((start, end, handler, default(ClassConstantHandle)));
            });

            var type = c.Load().GetRuntimeType();
            var e = new java.lang.IllegalStateException();
            FluentActions.Invoking(() => Invoke(type, "m", e)).Should().Throw<java.lang.IllegalStateException>().Which.Should().BeSameAs(e);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ClassFormatErrorIsThrownWhenMethodIsCalled(bool jsr)
        {
            // the exception block starts inside the invokestatic, which the parser leaves to the verifier to reject; a
            // method with a subroutine is rejected by the jsr inliner before the verifier sees it
            var c = new TestClassBuilder(jsr ? "CompilerClassFormatErrorJsr" : "CompilerClassFormatError");
            c.AddMethod("m", "()I", 1, 1, (code, handlers) =>
            {
                var start = code.Offset;
                code.InvokeStatic(c.F);
                var end = code.Offset;
                if (jsr)
                {
                    var subroutine = code.DefineLabel();
                    code.Jsr(subroutine);
                    code.Iconst1();
                    code.Ireturn();
                    code.MarkLabel(subroutine);
                    code.Astore0();
                    code.Ret(0);
                }
                else
                {
                    code.Iconst1();
                    code.Ireturn();
                }

                var handler = code.Offset;
                code.Pop();
                code.Iconst0();
                code.Ireturn();
                handlers.Add(((ushort)(start + 1), end, handler, c.Class("java/lang/Exception")));
            });

            using var listener = new WarningListener();
            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "f").Should().BeNull();
            FluentActions.Invoking(() => Invoke(type, "m")).Should().Throw<java.lang.ClassFormatError>()
                .Which.getMessage().Should().StartWith("Illegal exception table");
            FluentActions.Invoking(() => clazz.JavaClass.getDeclaredMethods()).Should().Throw<java.lang.ClassFormatError>();
            listener.About(c.Name + ".m()I").Should().Equal("EmittedClassFormatError");
        }

        [TestMethod]
        public void PrivilegedStaticCallInDemotedFaultBlock()
        {
            // an anonymous class may call the private methods of its host, so the analyzer patches the call to a
            // privileged invokestatic; the catch-all handler stores its exception and then returns, so the analyzer
            // demotes it from a fault block and runs the type flow over the patched call again
            var host = new TestClassBuilder("CompilerPrivilegedHost");
            host.AddMethod(AccessFlag.Private | AccessFlag.Static, "p", "(Ljava/lang/Object;)Ljava/lang/Object;", 1, 1, (code, handlers) => code.Aload0().Areturn());
            var hostClass = host.Load();

            var guest = new TestClassBuilder("CompilerPrivilegedGuest");
            guest.AddMethod("m", "(Ljava/lang/Object;)Ljava/lang/Object;", 1, 2, (code, handlers) =>
            {
                var start = code.Offset;
                code.AconstNull();
                code.Athrow();
                var handler = code.Offset;
                code.Astore1();
                code.Aload0();
                code.InvokeStatic(guest.Constants.GetOrAddMethodref(host.Name, "p", "(Ljava/lang/Object;)Ljava/lang/Object;"));
                code.Areturn();
                handlers.Add((start, handler, handler, default(ClassConstantHandle)));
            });

            Invoke(DefineAnonymousClass(hostClass, guest), "m", "x").Should().Be("x");
        }

        /// <summary>
        /// Defines a class with a host, whose private members it may use, and returns its .NET type.
        /// </summary>
        static Type DefineAnonymousClass(LoadedClass host, TestClassBuilder guest)
        {
            var theUnsafe = ((java.lang.Class)typeof(global::sun.misc.Unsafe)).getDeclaredField("theUnsafe");
            theUnsafe.setAccessible(true);
            var clazz = ((global::sun.misc.Unsafe)theUnsafe.get(null)).defineAnonymousClass(host.JavaClass, guest.ToArray(), null);
            return global::ikvm.runtime.Util.getRuntimeTypeFromClass(clazz);
        }

        [TestMethod]
        [DataRow("OnStack")]
        [DataRow("InUnreadLocal")]
        [DataRow("InReadLocal")]
        public void PrivilegedConstructorCall(string variant)
        {
            // an anonymous class may call the private constructor of its host, so the analyzer patches the call to a
            // privileged invokespecial; the object can be in a local as well while its constructor runs
            var host = new TestClassBuilder("CompilerPrivilegedConstructorHost" + variant);
            host.AddMethod(AccessFlag.Private, "<init>", "()V", 1, 1, (code, handlers) => code
                .Aload0()
                .InvokeSpecial(host.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"))
                .Return());
            var hostClass = host.Load();

            var guest = new TestClassBuilder("CompilerPrivilegedConstructorGuest" + variant);
            guest.AddMethod("m", "()Ljava/lang/Object;", 2, 1, (code, handlers) =>
            {
                code.New(guest.Class(host.Name));
                code.Dup();
                if (variant != "OnStack")
                    code.Astore0();
                code.InvokeSpecial(guest.Constants.GetOrAddMethodref(host.Name, "<init>", "()V"));
                if (variant == "InUnreadLocal")
                    code.AconstNull();
                else if (variant == "InReadLocal")
                    code.Aload0();
                code.Areturn();
            });

            var created = Invoke(DefineAnonymousClass(hostClass, guest), "m");
            if (variant == "InUnreadLocal")
                created.Should().BeNull();
            else
                created.Should().BeOfType(hostClass.GetRuntimeType());
        }

        [TestMethod]
        public void ObjectUnderConstructionInArgument()
        {
            // the argument is read as well, so that its slot has one local
            var c = new TestClassBuilder("CompilerObjectInArgument");
            c.AddMethod("m", "(Ljava/lang/Object;)Ljava/lang/Object;", 2, 1, (code, handlers) => code
                .Aload0().Pop()
                .New(c.Class("java/lang/Object")).Dup().Astore0()
                .InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"))
                .Aload0().Areturn());

            var argument = new object();
            Invoke(c.Load().GetRuntimeType(), "m", argument).Should().NotBeNull().And.NotBeSameAs(argument);
        }

        [TestMethod]
        public void ThisInArgumentBeforeSuperCall()
        {
            // the call of other is there so that the compiler does not know that the last load reads this
            var c = new TestClassBuilder("CompilerThisInArgument");
            c.AddField(AccessFlag.Public, "self", "LCompilerThisInArgument;");
            c.AddMethod("other", "()LCompilerThisInArgument;", 1, 0, (code, handlers) => code.AconstNull().Areturn());
            c.AddMethod(AccessFlag.Public, "<init>", "(LCompilerThisInArgument;I)V", 2, 3, (code, handlers) =>
            {
                var join = code.DefineLabel();
                code.Aload1().Pop();
                code.Aload0().Astore1();
                code.Aload0().InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"));
                code.Iload2().Ifeq(join);
                code.InvokeStatic(c.Constants.GetOrAddMethodref(c.Name, "other", "()LCompilerThisInArgument;")).Astore1();
                code.MarkLabel(join).Aload0().Aload1().PutField(c.Constants.GetOrAddFieldref(c.Name, "self", "LCompilerThisInArgument;"));
                code.Return();
            });

            var type = c.Load().GetRuntimeType();
            var created = type.GetConstructors(AllDeclared).Single().Invoke([null, 0]);
            type.GetField("self", AllDeclared).GetValue(created).Should().BeSameAs(created);
        }

        [TestMethod]
        public void ConstructorOfMissingClassWithObjectInLocal()
        {
            // the constructor is bound at run time; the class with this method could not be compiled at all
            var c = new TestClassBuilder("CompilerMissingConstructor");
            c.AddMethod("m", "()Ljava/lang/Object;", 2, 1, (code, handlers) => code
                .New(c.Class("missing/Missing")).Dup().Astore0()
                .InvokeSpecial(c.Constants.GetOrAddMethodref("missing/Missing", "<init>", "()V"))
                .Aload0().Areturn());

            var type = c.Load().GetRuntimeType();
            FluentActions.Invoking(() => Invoke(type, "m")).Should().Throw<java.lang.NoClassDefFoundError>();
        }

        [TestMethod]
        public void PrivilegedSuperCallThrows()
        {
            // the runtime makes a privileged call to a constructor only to create an object, not to run it on this
            var host = new TestClassBuilder("CompilerPrivilegedSuperHost");
            host.AddMethod(AccessFlag.Private, "<init>", "()V", 1, 1, (code, handlers) => code
                .Aload0()
                .InvokeSpecial(host.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"))
                .Return());
            var hostClass = host.Load();

            var guest = TestClassBuilder.Extending(host.Name, "CompilerPrivilegedSuperGuest");
            guest.AddMethod(AccessFlag.Public, "<init>", "()V", 1, 1, (code, handlers) => code
                .Aload0()
                .InvokeSpecial(guest.Constants.GetOrAddMethodref(host.Name, "<init>", "()V"))
                .Return());

            var type = DefineAnonymousClass(hostClass, guest);
            type.Invoking(t => Activator.CreateInstance(t)).Should().Throw<TargetInvocationException>().WithInnerException<java.lang.IllegalAccessError>();
        }

        [TestMethod]
        public void MissingMethodIsThrownWhenCalled()
        {
            var c = new TestClassBuilder("CompilerMissingMethod");
            c.AddMethod("m", "(I)I", 1, 1, (code, handlers) =>
            {
                var call = code.DefineLabel();
                code.Iload0();
                code.Ifne(call);
                code.Iconst1();
                code.Ireturn();
                code.MarkLabel(call);
                code.InvokeStatic(c.Constants.GetOrAddMethodref(c.Name, "missing", "()V"));
                code.Iconst2();
                code.Ireturn();
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            Invoke(type, "m", 0).Should().Be(1);
            FluentActions.Invoking(() => Invoke(type, "m", 1)).Should().Throw<java.lang.NoSuchMethodError>();

            SkipIfEmittingSymbols();
            SnapshotAssert.Match("CompilerMissingMethod.m", FormatMethods(clazz, type, "m"));
        }

        const string CharSequence = "java/lang/CharSequence";

        static object InvokeOn(object target, Type type, string name, params object[] args)
        {
            try
            {
                return type.GetMethod(name, AllDeclared).Invoke(target, args);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        /// <summary>
        /// Adds the methods of a CharSequence that holds the given text.
        /// </summary>
        static void AddCharSequenceMethods(TestClassBuilder c, string text)
        {
            var value = c.Constants.GetOrAddString(text);
            c.AddMethod(AccessFlag.Public, "length", "()I", 1, 1, (code, handlers) => code
                .LoadConstant(value)
                .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/String", "length", "()I"))
                .Ireturn());
            c.AddMethod(AccessFlag.Public, "charAt", "(I)C", 2, 2, (code, handlers) => code
                .LoadConstant(value)
                .Iload1()
                .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/String", "charAt", "(I)C"))
                .Ireturn());
            c.AddMethod(AccessFlag.Public, "subSequence", "(II)Ljava/lang/CharSequence;", 3, 3, (code, handlers) => code
                .LoadConstant(value)
                .Iload1()
                .Iload2()
                .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/String", "subSequence", "(II)Ljava/lang/CharSequence;"))
                .Areturn());
            c.AddMethod(AccessFlag.Public, "toString", "()Ljava/lang/String;", 1, 1, (code, handlers) => code
                .LoadConstant(value)
                .Areturn());
        }

        /// <summary>
        /// Builds a class that implements the three ghost interfaces: CharSequence, holding the text "abc", Cloneable
        /// and Serializable. Its class file version lets it call the default methods of CharSequence with invokespecial.
        /// </summary>
        static TestClassBuilder GhostImplementer(string name)
        {
            var c = new TestClassBuilder(name, AccessFlag.Public, 52, CharSequence, "java/lang/Cloneable", "java/io/Serializable");
            c.AddDefaultConstructor();
            AddCharSequenceMethods(c, "abc");
            return c;
        }

        /// <summary>
        /// Emits IntStream.sum() on the stream on the stack.
        /// </summary>
        static CodeBuilder Sum(TestClassBuilder c, CodeBuilder code) => code
            .InvokeInterface(c.Constants.GetOrAddInterfaceMethodref("java/util/stream/IntStream", "sum", "()I"), 1, 0);

        /// <summary>
        /// Emits new StringBuilder().append(this).toString(), which calls append(CharSequence).
        /// </summary>
        static CodeBuilder AppendThis(TestClassBuilder c, CodeBuilder code) => code
            .New(c.Class("java/lang/StringBuilder"))
            .Dup()
            .InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/StringBuilder", "<init>", "()V"))
            .Aload0()
            .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/StringBuilder", "append", "(Ljava/lang/CharSequence;)Ljava/lang/StringBuilder;"))
            .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/StringBuilder", "toString", "()Ljava/lang/String;"));

        /// <summary>
        /// Asserts that the compiled method stores a reference in the wrapper value of the given ghost interface, as a
        /// method must when it passes this where the interface is expected: only in the ghost interface's own methods
        /// is this already a pointer to a wrapper. The tests check this before they run the method, because a callee
        /// that is handed the object itself as the wrapper reads the object's method table pointer as the reference,
        /// and the access violation that follows cannot be caught, so it would end the whole test run.
        /// </summary>
        static void ShouldWrapThis(LoadedClass clazz, Type type, string name, string ghost)
        {
            FormatMethods(clazz, type, name).Should().Contain($"stfld System.Object {ghost.Replace('/', '.')}::__<ref>", "{0} passes this as a {1}", name, ghost);
        }

        /// <summary>
        /// Asserts that the compiled method calls the default method of CharSequence with the given name itself, which
        /// takes the wrapper value by reference, as invokespecial does.
        /// </summary>
        static void ShouldCallDefaultMethod(LoadedClass clazz, Type type, string name, string method)
        {
            FormatMethods(clazz, type, name).Should().Contain($"java.lang.CharSequence::<default>{method}()", "{0} calls CharSequence.{1} with invokespecial", name, method);
        }

        [TestMethod]
        [DataRow("java/lang/CharSequence")]
        [DataRow("java/lang/Cloneable")]
        [DataRow("java/io/Serializable")]
        public void ThisIsPassedAsGhostInterface(string ghost)
        {
            // the callee must get the object itself back, whether this is the only argument or follows another one of
            // the ghost type (then the compiler saves it and loads it again from arg 0)
            var c = GhostImplementer("CompilerGhostThis" + ghost.Substring(ghost.LastIndexOf('/') + 1));
            var first = c.Constants.GetOrAddMethodref(c.Name, "first", $"(L{ghost};)Ljava/lang/Object;");
            var second = c.Constants.GetOrAddMethodref(c.Name, "second", $"(L{ghost};L{ghost};)Ljava/lang/Object;");
            c.AddMethod("first", $"(L{ghost};)Ljava/lang/Object;", 1, 1, (code, handlers) => code.Aload0().Areturn());
            c.AddMethod("second", $"(L{ghost};L{ghost};)Ljava/lang/Object;", 1, 2, (code, handlers) => code.Aload1().Areturn());
            c.AddMethod(AccessFlag.Public, "alone", "()Ljava/lang/Object;", 1, 1, (code, handlers) => code.Aload0().InvokeStatic(first).Areturn());
            c.AddMethod(AccessFlag.Public, "twice", "()Ljava/lang/Object;", 2, 1, (code, handlers) => code.Aload0().Aload0().InvokeStatic(second).Areturn());

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            ShouldWrapThis(clazz, type, "alone", ghost);
            ShouldWrapThis(clazz, type, "twice", ghost);

            var instance = Activator.CreateInstance(type);
            ReferenceEquals(InvokeOn(instance, type, "alone"), instance).Should().BeTrue();
            ReferenceEquals(InvokeOn(instance, type, "twice"), instance).Should().BeTrue();
        }

        [TestMethod]
        public void ThisPassedAsCharSequenceCanBeUsed()
        {
            var c = GhostImplementer("CompilerGhostThisUse");
            var length = c.Constants.GetOrAddInterfaceMethodref(CharSequence, "length", "()I");
            var measure = c.Constants.GetOrAddMethodref(c.Name, "measure", "(Ljava/lang/CharSequence;)I");
            c.AddMethod("measure", "(Ljava/lang/CharSequence;)I", 1, 1, (code, handlers) => code.Aload0().InvokeInterface(length, 1, 0).Ireturn());
            c.AddMethod(AccessFlag.Public, "m", "()I", 1, 1, (code, handlers) => code.Aload0().InvokeStatic(measure).Ireturn());

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            ShouldWrapThis(clazz, type, "m", CharSequence);
            InvokeOn(Activator.CreateInstance(type), type, "m").Should().Be(3);
        }

        [TestMethod]
        public void StringBuilderAppendsThis()
        {
            var c = GhostImplementer("CompilerGhostThisAppend");
            c.AddMethod(AccessFlag.Public, "m", "()Ljava/lang/String;", 3, 1, (code, handlers) => AppendThis(c, code).Areturn());

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            ShouldWrapThis(clazz, type, "m", CharSequence);
            InvokeOn(Activator.CreateInstance(type), type, "m").Should().Be("abc");
        }

        [TestMethod]
        public void GhostInterfaceMethodIsCalledOnThis()
        {
            // ((CharSequence)this).length(): the ghost interface's methods take their wrapper by reference
            var c = GhostImplementer("CompilerGhostThisReceiver");
            c.AddMethod(AccessFlag.Public, "m", "()I", 1, 1, (code, handlers) => code
                .Aload0()
                .InvokeInterface(c.Constants.GetOrAddInterfaceMethodref(CharSequence, "length", "()I"), 1, 0)
                .Ireturn());

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            ShouldWrapThis(clazz, type, "m", CharSequence);
            InvokeOn(Activator.CreateInstance(type), type, "m").Should().Be(3);
        }

        [TestMethod]
        [DataRow("chars")]
        [DataRow("codePoints")]
        public void DefaultMethodIsCalledWithSuper(string method)
        {
            // CharSequence.super.chars()
            var c = GhostImplementer("CompilerGhostSuper" + method);
            var target = c.Constants.GetOrAddInterfaceMethodref(CharSequence, method, "()Ljava/util/stream/IntStream;");
            c.AddMethod(AccessFlag.Public, "m", "()I", 1, 1, (code, handlers) => Sum(c, code.Aload0().InvokeSpecial(target)).Ireturn());

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            ShouldWrapThis(clazz, type, "m", CharSequence);
            ShouldCallDefaultMethod(clazz, type, "m", method);
            InvokeOn(Activator.CreateInstance(type), type, "m").Should().Be('a' + 'b' + 'c');
        }

        [TestMethod]
        public void DefaultMethodIsCalledWithSuperOnCopyOfThis()
        {
            // only hand-made code calls invokespecial on another reference than this (here a copy of it)
            var c = GhostImplementer("CompilerGhostSuperCopy");
            var chars = c.Constants.GetOrAddInterfaceMethodref(CharSequence, "chars", "()Ljava/util/stream/IntStream;");
            c.AddMethod(AccessFlag.Public, "m", "()I", 1, 2, (code, handlers) => Sum(c, code.Aload0().Astore1().Aload1().InvokeSpecial(chars)).Ireturn());

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            ShouldWrapThis(clazz, type, "m", CharSequence);
            ShouldCallDefaultMethod(clazz, type, "m", "chars");
            InvokeOn(Activator.CreateInstance(type), type, "m").Should().Be('a' + 'b' + 'c');
        }

        [TestMethod]
        public void SuperCallOnNullThrowsNullPointerException()
        {
            // the verifier lets null be the receiver of invokespecial, and the call itself must throw: chars() would
            // run without touching it, as it only returns a stream
            var c = GhostImplementer("CompilerGhostSuperNull");
            var chars = c.Constants.GetOrAddInterfaceMethodref(CharSequence, "chars", "()Ljava/util/stream/IntStream;");
            c.AddMethod(AccessFlag.Public, "m", "()I", 1, 1, (code, handlers) =>
            {
                var start = code.Offset;
                code.AconstNull().InvokeSpecial(chars);
                var end = code.Offset;
                code.Pop().Iconst0().Ireturn();
                var handler = code.Offset;
                code.Pop().IconstM1().Ireturn();
                handlers.Add((start, end, handler, c.Class("java/lang/NullPointerException")));
            });

            var clazz = c.Load();
            var type = clazz.GetRuntimeType();
            ShouldWrapThis(clazz, type, "m", CharSequence);
            ShouldCallDefaultMethod(clazz, type, "m", "chars");
            InvokeOn(Activator.CreateInstance(type), type, "m").Should().Be(-1);
        }

        [TestMethod]
        public void DefaultMethodOfInterfaceExtendingCharSequenceUsesThis()
        {
            // the default methods of an interface that extends a ghost interface get this as an object reference too
            var loader = new ByteArrayClassLoader();
            var t = new TestClassBuilder("CompilerGhostThisText", AccessFlag.Public | AccessFlag.Interface | AccessFlag.Abstract, 52, CharSequence);
            t.AddMethod(AccessFlag.Public, "copy", "()Ljava/lang/String;", 3, 1, (code, handlers) => AppendThis(t, code).Areturn());
            t.AddMethod(AccessFlag.Public, "twice", "()I", 2, 1, (code, handlers) => code
                .Aload0()
                .InvokeInterface(t.Constants.GetOrAddInterfaceMethodref(t.Name, "length", "()I"), 1, 0)
                .Iconst2()
                .Imul()
                .Ireturn());
            var chars = t.Constants.GetOrAddInterfaceMethodref(CharSequence, "chars", "()Ljava/util/stream/IntStream;");
            t.AddMethod(AccessFlag.Public, "sum", "()I", 1, 1, (code, handlers) => Sum(t, code.Aload0().InvokeSpecial(chars)).Ireturn());

            var text = t.Load(loader);
            var textType = text.GetRuntimeType();
            ShouldWrapThis(text, textType, "<default>copy", CharSequence);
            ShouldWrapThis(text, textType, "<default>twice", CharSequence);
            ShouldWrapThis(text, textType, "<default>sum", CharSequence);
            ShouldCallDefaultMethod(text, textType, "<default>sum", "chars");

            var c = new TestClassBuilder("CompilerGhostThisTextImpl", AccessFlag.Public, 52, t.Name);
            c.AddDefaultConstructor();
            AddCharSequenceMethods(c, "xy");
            var instance = Activator.CreateInstance(c.Load(loader).GetRuntimeType());
            InvokeOn(instance, textType, "copy").Should().Be("xy");
            InvokeOn(instance, textType, "twice").Should().Be(4);
            InvokeOn(instance, textType, "sum").Should().Be('x' + 'y');
        }

    }

}
