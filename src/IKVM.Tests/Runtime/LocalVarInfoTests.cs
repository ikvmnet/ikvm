using System;
using System.Collections.Generic;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Verification;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    using LocalVarInfo = LocalVarInfo<RuntimeJvmTypeSystem, RuntimeJvmTypeSystem, RuntimeJavaType, RuntimeJavaMember, RuntimeJavaField, RuntimeJavaMethod>;
    using VerificationType = VerificationType<RuntimeJavaType>;

    /// <summary>
    /// Tests for <see cref="LocalVarInfo"/>, which maps each load and store of a Java local to the .NET local the
    /// compiler declares for it.
    /// </summary>
    [TestClass]
    public class LocalVarInfoTests
    {

        static (AnalyzedMethod Method, LocalVarInfo Locals) Analyze(TestClassBuilder builder, string name, string signature)
        {
            var m = builder.Load().GetMethod(name, signature).Analyze();
            return (m, m.AnalyzeLocals());
        }

        [TestMethod]
        public void StoreAndLoadShareLocal()
        {
            var c = new TestClassBuilder("LocalSimple");
            c.AddMethod("m", "()I", 1, 1, (code, handlers) => code.Iconst1().Istore0().Iload0().Ireturn());

            var (m, locals) = Analyze(c, "m", "()I");
            var v = locals.GetLocalVar(1);
            v.Should().NotBeNull();
            v.local.Should().Be(0);
            v.isArg.Should().BeFalse();
            v.type.Should().Be(VerificationType.Int);
            locals.GetLocalVar(2).Should().BeSameAs(v);
            locals.GetAllLocalVars().Should().Equal(v);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void NullIsNotMergedWithObjectUnderConstruction(bool load)
        {
            // with symbols, the locals of one variable are merged, and a store that nothing reads has a local too
            var c = new TestClassBuilder("LocalUnderConstruction");
            var end = 0;
            c.AddMethod(AccessFlag.Static, "m", "()Ljava/lang/Object;", 2, 1, (code, handlers) =>
            {
                code.AconstNull().Astore0();
                code.New(c.Class("java/lang/Object")).Dup().Astore0();
                if (load)
                    code.Aload0().Pop();
                code.InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"));
                code.AconstNull().Areturn();
                end = code.Offset;
            }, attributes => attributes.LocalVariableTable(e => e.LocalVariable(0, (ushort)end, c.Constants.GetOrAddUtf8("x"), c.Constants.GetOrAddUtf8("Ljava/lang/Object;"), 0)));

            var m = c.Load(ClassFileParseOptions.LocalVariableTable).GetMethod("m", "()Ljava/lang/Object;").Analyze();
            var locals = m.AnalyzeLocals(emitSymbols: true);
            locals.GetLocalVar(1).name.Should().Be("x");
            locals.GetLocalVar(1).type.IsNull.Should().BeTrue();
            locals.GetLocalVar(4).name.Should().Be("x");
            locals.GetLocalVar(4).type.IsUninitialized.Should().BeTrue();
        }

        [TestMethod]
        public void ExceptionOfFaultBlockIsNotMerged()
        {
            // try { f(); } finally { f(); } return x;, with the exception in the slot and under the name of x
            var c = new TestClassBuilder("LocalFaultBlock");
            var end = 0;
            var handler = 0;
            c.AddMethod(AccessFlag.Static, "m", "(Ljava/lang/String;)Ljava/lang/Object;", 1, 1, (code, handlers) =>
            {
                code.InvokeStatic(c.F);
                var tryEnd = code.Offset;
                code.Aload0().Areturn();
                handler = code.Offset;
                code.Astore0().InvokeStatic(c.F).Aload0().Athrow();
                end = code.Offset;
                handlers.Add((0, (ushort)tryEnd, (ushort)handler, default));
            }, attributes => attributes.LocalVariableTable(e => e.LocalVariable(0, (ushort)end, c.Constants.GetOrAddUtf8("x"), c.Constants.GetOrAddUtf8("Ljava/lang/String;"), 0)));

            var m = c.Load(ClassFileParseOptions.LocalVariableTable).GetMethod("m", "(Ljava/lang/String;)Ljava/lang/Object;").Analyze();
            var start = m.Exceptions[0].HandlerIndex;
            m.CodeInfo.GetRawStackType(start, 0).IsFaultBlockException.Should().BeTrue();
            m.AnalyzeLocals(emitSymbols: true).GetAllLocalVars().Should().HaveCountGreaterThan(1).And.OnlyContain(i => i.name == "x");
            m.CodeInfo.GetRawStackType(start, 0).IsFaultBlockException.Should().BeTrue("the handler is still a fault block");
        }

        [TestMethod]
        public void LoadOfArgumentIsArgument()
        {
            var c = new TestClassBuilder("LocalArg");
            c.AddMethod("m", "(I)I", 1, 1, (code, handlers) => code.Iload0().Ireturn());

            var (m, locals) = Analyze(c, "m", "(I)I");
            var v = locals.GetLocalVar(0);
            v.local.Should().Be(0);
            v.isArg.Should().BeTrue();
            v.type.Should().Be(VerificationType.Int);
        }

        [TestMethod]
        public void StoreToArgumentThatIsLoadedLaterIsArgument()
        {
            var c = new TestClassBuilder("LocalArgStore");
            c.AddMethod("m", "(I)I", 1, 1, (code, handlers) =>
            {
                var join = code.DefineLabel();
                code.Iload0();
                code.Ifne(join);
                code.Iconst5();
                code.Istore0();
                code.MarkLabel(join);
                code.Iload0();
                code.Ireturn();
            });

            // the load at 4 sees both the incoming argument and the store at 3, so they must be the same local
            var (m, locals) = Analyze(c, "m", "(I)I");
            var v = locals.GetLocalVar(4);
            v.isArg.Should().BeTrue();
            locals.GetLocalVar(3).Should().BeSameAs(v);
        }

        [TestMethod]
        public void SlotReusedWithDifferentTypesGetsSeparateLocals()
        {
            var c = new TestClassBuilder("LocalReuse");
            c.AddMethod("m", "()Ljava/lang/Object;", 1, 1, (code, handlers) =>
            {
                code.Iconst1();
                code.Istore0();
                code.Iload0();
                code.Pop();
                code.Ldc(c.Constants.GetOrAddString("s"));
                code.Astore0();
                code.Aload0();
                code.Areturn();
            });

            var (m, locals) = Analyze(c, "m", "()Ljava/lang/Object;");
            var i = locals.GetLocalVar(1);
            var s = locals.GetLocalVar(5);
            i.Should().NotBeSameAs(s);
            i.type.Should().Be(VerificationType.Int);
            s.type.Type.Name.Should().Be("java.lang.String");
            locals.GetLocalVar(2).Should().BeSameAs(i);
            locals.GetLocalVar(6).Should().BeSameAs(s);
            locals.GetAllLocalVars().Should().HaveCount(2);
        }

        [TestMethod]
        public void SlotReusedWithSameTypeIsMergedUnlessEmittingSymbols()
        {
            var c = new TestClassBuilder("LocalReuseSame");
            c.AddMethod("m", "()I", 1, 1, (code, handlers) =>
            {
                code.Iconst1();
                code.Istore0();
                code.Iload0();
                code.Pop();
                code.Iconst2();
                code.Istore0();
                code.Iload0();
                code.Ireturn();
            });

            var (m, locals) = Analyze(c, "m", "()I");
            if (m.Class.Type.ClassLoader.EmitSymbols)
            {
                locals.GetLocalVar(1).Should().NotBeSameAs(locals.GetLocalVar(5));
                locals.GetAllLocalVars().Should().HaveCount(2);
            }
            else
            {
                locals.GetLocalVar(1).Should().BeSameAs(locals.GetLocalVar(5));
                locals.GetAllLocalVars().Should().HaveCount(1);
            }
        }

        [TestMethod]
        public void StoresOnBothBranchesShareLocalWithLoadAtJoin()
        {
            var c = new TestClassBuilder("LocalJoin");
            c.AddMethod("m", "(I)I", 1, 2, (code, handlers) =>
            {
                var other = code.DefineLabel();
                var join = code.DefineLabel();
                code.Iload0();
                code.Ifeq(other);
                code.Iconst1();
                code.Istore1();
                code.Goto(join);
                code.MarkLabel(other);
                code.Iconst2();
                code.Istore1();
                code.MarkLabel(join);
                code.Iload1();
                code.Ireturn();
            });

            var (m, locals) = Analyze(c, "m", "(I)I");
            var v = locals.GetLocalVar(7);
            v.local.Should().Be(1);
            locals.GetLocalVar(3).Should().BeSameAs(v);
            locals.GetLocalVar(6).Should().BeSameAs(v);
        }

        [TestMethod]
        public void StoreThatIsNeverLoadedIsDeadUnlessEmittingSymbols()
        {
            var c = new TestClassBuilder("LocalDead");
            c.AddMethod("m", "()V", 1, 1, (code, handlers) => code.Iconst1().Istore0().Return());

            var (m, locals) = Analyze(c, "m", "()V");
            if (m.Class.Type.ClassLoader.EmitSymbols)
                locals.GetLocalVar(1).Should().NotBeNull();
            else
                locals.GetLocalVar(1).Should().BeNull();
        }

        [TestMethod]
        public void StoresInsideTryBlockAreVisibleInHandler()
        {
            var c = new TestClassBuilder("LocalHandler");
            c.AddMethod("m", "()I", 1, 1, (code, handlers) =>
            {
                code.Iconst0();
                code.Istore0();
                var start = code.Offset;
                code.Iconst1();
                code.Istore0();
                code.InvokeStatic(c.F);
                var end = code.Offset;
                code.Iload0();
                code.Ireturn();
                var handler = code.Offset;
                code.Pop();
                code.Iload0();
                code.Ireturn();
                handlers.Add((start, end, handler, c.Class("java/lang/Exception")));
            });

            var (m, locals) = Analyze(c, "m", "()I");
            var v = locals.GetLocalVar(8);
            locals.GetLocalVar(1).Should().BeSameAs(v);
            locals.GetLocalVar(3).Should().BeSameAs(v);
            locals.GetLocalVar(5).Should().BeSameAs(v);
        }

        [TestMethod]
        public void StoreAtEndOfTryBlockIsVisibleInHandler()
        {
            var c = new TestClassBuilder("LocalTryEnd");
            c.AddMethod("m", "()I", 1, 1, (code, handlers) =>
            {
                code.Iconst0();
                code.Istore0();
                var start = code.Offset;
                code.InvokeStatic(c.F);
                code.Iconst1();
                code.Istore0();
                var end = code.Offset;
                code.Iload0();
                code.Ireturn();
                var handler = code.Offset;
                code.Pop();
                code.Iload0();
                code.Ireturn();
                handlers.Add((start, end, handler, c.Class("java/lang/Exception")));
            });

            var (m, locals) = Analyze(c, "m", "()I");
            var v = locals.GetLocalVar(8);
            locals.GetLocalVar(1).Should().BeSameAs(v);
            locals.GetLocalVar(4).Should().BeSameAs(v);
        }

        [TestMethod]
        public void LocalsHoldingUninitializedObjectAreReportedForInvokeSpecial()
        {
            var c = new TestClassBuilder("LocalNew");
            c.AddMethod("m", "()Ljava/lang/Object;", 2, 1, (code, handlers) =>
            {
                code.New(c.Class("java/lang/Object"));
                code.Dup();
                code.Astore0();
                code.InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"));
                code.Aload0();
                code.Areturn();
            });

            var (m, locals) = Analyze(c, "m", "()Ljava/lang/Object;");
            var initialized = locals.GetLocalVarsForInvokeSpecial(3);
            initialized.Should().HaveCount(1);
            initialized[0].Should().NotBeNull();
            initialized[0].Should().BeSameAs(locals.GetLocalVar(4));
            initialized[0].type.Should().Be(VerificationType.Reference(JVM.Context.JavaBase.TypeOfJavaLangObject));
        }

        [TestMethod]
        public void LocalsOfTwoConstructorCallsFollowMerge()
        {
            var c = new TestClassBuilder("LocalNewTwiceRead");
            c.AddMethod("m", "()Ljava/lang/Object;", 2, 1, (code, handlers) =>
            {
                for (int i = 0; i < 2; i++)
                {
                    code.New(c.Class("java/lang/Object"));
                    code.Dup();
                    code.Astore0();
                    code.InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"));
                    code.Aload0();
                    if (i == 0)
                        code.Pop();
                }

                code.Areturn();
            });

            // each load reads the local that the call before it initializes, although the two locals are merged
            var (m, locals) = Analyze(c, "m", "()Ljava/lang/Object;");
            locals.GetLocalVarsForInvokeSpecial(3)[0].Should().BeSameAs(locals.GetLocalVar(4));
            locals.GetLocalVarsForInvokeSpecial(9)[0].Should().BeSameAs(locals.GetLocalVar(10));
        }

        [TestMethod]
        public void InvokeSpecialWithoutLocalsReportsNone()
        {
            var c = new TestClassBuilder("LocalNoNew");
            c.AddMethod("m", "()Ljava/lang/Object;", 2, 0, (code, handlers) =>
            {
                code.New(c.Class("java/lang/Object"));
                code.Dup();
                code.InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"));
                code.Areturn();
            });

            var (m, locals) = Analyze(c, "m", "()Ljava/lang/Object;");
            locals.GetLocalVarsForInvokeSpecial(2).Should().BeEmpty();
            locals.GetAllLocalVars().Should().BeEmpty();
        }

        [TestMethod]
        public void ThisIsArgument()
        {
            var c = new TestClassBuilder("LocalThis");
            c.AddMethod(AccessFlag.Public, "m", "()Ljava/lang/Object;", 1, 1, (code, handlers) => code.Aload0().Areturn());

            var (m, locals) = Analyze(c, "m", "()Ljava/lang/Object;");
            var v = locals.GetLocalVar(0);
            v.isArg.Should().BeTrue();
            v.local.Should().Be(0);
            v.type.Should().Be(VerificationType.Reference(m.Class.Type));
        }

        [TestMethod]
        public void WideLocalsAreTracked()
        {
            var c = new TestClassBuilder("LocalWide");
            c.AddMethod("m", "(JD)D", 4, 6, (code, handlers) =>
            {
                code.Lload0();
                code.L2d();
                code.Dload2();
                code.Dadd();
                code.Dstore(4);
                code.Dload(4);
                code.Dreturn();
            });

            var (m, locals) = Analyze(c, "m", "(JD)D");
            locals.GetLocalVar(0).isArg.Should().BeTrue();
            locals.GetLocalVar(0).type.Should().Be(VerificationType.Long);
            locals.GetLocalVar(2).isArg.Should().BeTrue();
            locals.GetLocalVar(2).local.Should().Be(2);
            locals.GetLocalVar(2).type.Should().Be(VerificationType.Double);
            locals.GetLocalVar(4).Should().BeSameAs(locals.GetLocalVar(5));
            locals.GetLocalVar(5).local.Should().Be(4);
            locals.GetLocalVar(5).isArg.Should().BeFalse();
        }

        [TestMethod]
        public void IincIsLoadAndStore()
        {
            var c = new TestClassBuilder("LocalIinc");
            c.AddMethod("m", "(I)I", 1, 1, (code, handlers) => code.Iinc(0, 1).Iload0().Ireturn());

            var (m, locals) = Analyze(c, "m", "(I)I");
            var v = locals.GetLocalVar(0);
            v.isArg.Should().BeTrue();
            locals.GetLocalVar(1).local.Should().Be(0);

            // the load after the iinc reads the iinc's store site, which only becomes the same local through the
            // merge of same-typed locals that happens when symbols are not emitted
            if (m.Class.Type.ClassLoader.EmitSymbols == false)
                locals.GetLocalVar(1).Should().BeSameAs(v);
        }

        [TestMethod]
        public void LoopCarriedLocalIsSingleLocal()
        {
            var c = new TestClassBuilder("LocalLoop");
            c.AddMethod("m", "(I)I", 2, 2, (code, handlers) =>
            {
                var body = code.DefineLabel();
                var test = code.DefineLabel();
                code.Iconst0();
                code.Istore1();
                code.Goto(test);
                code.MarkLabel(body);
                code.Iload1();
                code.Iload0();
                code.Iadd();
                code.Istore1();
                code.Iinc(0, -1);
                code.MarkLabel(test);
                code.Iload0();
                code.Ifne(body);
                code.Iload1();
                code.Ireturn();
            });

            var (m, locals) = Analyze(c, "m", "(I)I");
            var sum = locals.GetLocalVar(1);
            new[] { 3, 6, 10 }.Select(i => locals.GetLocalVar(i)).Should().AllSatisfy(i => i.Should().BeSameAs(sum));

            var n = locals.GetLocalVar(4);
            n.isArg.Should().BeTrue();
            new[] { 7, 8 }.Select(i => locals.GetLocalVar(i)).Should().AllSatisfy(i => i.Should().BeSameAs(n));
        }

        /// <summary>
        /// Gets where the variables of a method are in scope, such as 'x 3-5 V0' for x in the first local from instruction 3 up
        /// to 5. The locals are numbered as the ranges mention them, and 'arg' is an argument that has none.
        /// </summary>
        /// <param name="className"></param>
        /// <param name="signature"></param>
        /// <param name="table">The local variable table, with the offset at which an entry ends in place of its length, and <c>null</c> for a name that is not valid.</param>
        /// <param name="emit"></param>
        /// <param name="emitSymbols"></param>
        static string[] GetRanges(string className, string signature, (string Name, ushort Slot, int Start, int End)[] table, Action<TestClassBuilder, CodeBuilder> emit, bool emitSymbols = true)
        {
            var name = table.Any(i => i.Name == "this") ? "<init>" : "m";
            var c = new TestClassBuilder(className);
            c.AddMethod(name == "m" ? AccessFlag.Static : AccessFlag.Public, name, signature, 2, 3, (code, handlers) => emit(c, code), attributes => attributes.LocalVariableTable(e =>
            {
                foreach (var i in table)
                    e.LocalVariable((ushort)i.Start, (ushort)(i.End - i.Start), i.Name == null ? default : c.Constants.GetOrAddUtf8(i.Name), c.Constants.GetOrAddUtf8("I"), i.Slot);
            }));

            var m = c.Load(ClassFileParseOptions.LocalVariableTable).GetMethod(name, signature);
            if (m.Method.HasJsr)
                JsrInliner.InlineJsrs(m.Class.Type.ClassLoader, m.JavaMethod, m.Class.ClassFile, m.Method);

            var numbers = new Dictionary<object, int>();
            return m.Analyze().AnalyzeLocals(emitSymbols).GetRanges().Select(i =>
            {
                if (i.Local.isArg == false && numbers.ContainsKey(i.Local) == false)
                    numbers.Add(i.Local, numbers.Count);

                return $"{i.Name} {i.StartIndex}-{i.EndIndex} {(i.Local.isArg ? "arg" : "V" + numbers[i.Local])}";
            }).ToArray();
        }

        /// <summary>
        /// A range starts with the store before its entry, and an entry has a range each time its variable moves to another
        /// local. That is after the store that it moves with.
        /// </summary>
        [TestMethod]
        public void RangesFollowVariableFromLocalToLocal()
        {
            // int x; if (a > 0) { x = 1; a = x; } else { x = 2; } a += x; x = 3; return a + x;
            GetRanges("LocalRanges", "(I)I", [("x", 1, 6, 11), ("a", 0, 0, 23), ("x", 1, 13, 23)], (c, code) =>
            {
                var other = code.DefineLabel();
                var end = code.DefineLabel();
                code.Iload0().Ifle(other).Iconst1().Istore1().Iload1().Istore0().Goto(end);
                code.MarkLabel(other).Iconst2().Istore1();
                code.MarkLabel(end).Iload0().Iload1().Iadd().Istore0();
                code.Iconst3().Istore1().Iload0().Iload1().Iadd().Ireturn();
            }).Should().Equal("x 3-7 V0", "a 0-19 arg", "x 8-15 V0", "x 15-19 V1");
        }

        /// <summary>
        /// At the start of the loop, x is in the local of 1 and 2 at first, and later in that of 3. It stays where it is until
        /// it is stored again.
        /// </summary>
        [TestMethod]
        public void RangeKeepsLocalWhereAnotherReachesToo()
        {
            // int x; if (a > 0) { x = 1; a = x; } else { x = 2; } a += x; while (a != 0) { x = 3; a = x; } return a;
            GetRanges("LocalRangesStay", "(I)I", [("x", 1, 6, 11), ("a", 0, 0, 30), ("x", 1, 13, 30)], (c, code) =>
            {
                var other = code.DefineLabel();
                var end = code.DefineLabel();
                var loop = code.DefineLabel();
                var done = code.DefineLabel();
                code.Iload0().Ifle(other).Iconst1().Istore1().Iload1().Istore0().Goto(end);
                code.MarkLabel(other).Iconst2().Istore1();
                code.MarkLabel(end).Iload0().Iload1().Iadd().Istore0();
                code.MarkLabel(loop).Iload0().Ifeq(done).Iconst3().Istore1().Iload1().Istore0().Goto(loop);
                code.MarkLabel(done).Iload0().Ireturn();
            }).Should().Equal("x 3-7 V0", "a 0-22 arg", "x 8-17 V0", "x 17-22 V1");
        }

        /// <summary>
        /// All three locals of x reach the start of the loop. It has an entry of its own, so x is in the local of that entry,
        /// which it stays in for the whole loop.
        /// </summary>
        [TestMethod]
        public void RangeStartsWithLocalOfItsEntry()
        {
            // int x; if (a > 0) { x = 1; a = x; } else { x = 2; a = x; } while (a != 0) { x = 3; a = x; } return a;
            GetRanges("LocalRangesLoop", "(I)I", [("x", 1, 6, 11), ("x", 1, 13, 15), ("x", 1, 15, 28), ("a", 0, 0, 28)], (c, code) =>
            {
                var other = code.DefineLabel();
                var loop = code.DefineLabel();
                var body = code.DefineLabel();
                code.Iload0().Ifle(other).Iconst1().Istore1().Iload1().Istore0().Goto(loop);
                code.MarkLabel(other).Iconst2().Istore1().Iload1().Istore0();
                code.MarkLabel(loop).Iload0().Ifne(body).Iload0().Ireturn();
                code.MarkLabel(body).Iconst3().Istore1().Iload1().Istore0().Goto(loop);
            }).Should().Equal("x 3-7 V0", "x 8-11 V1", "x 11-20 V2", "a 0-20 arg");
        }

        /// <summary>
        /// A null has no local, so x is where the other value is, also after the if statement, and y is nowhere.
        /// </summary>
        [TestMethod]
        public void NullHasNoRange()
        {
            // Object x, y = null; if (a > 0) { x = "s"; x; } else { x = null; } return y;
            GetRanges("LocalRangesNull", "(I)Ljava/lang/Object;", [("x", 1, 10, 15), ("a", 0, 0, 19), ("x", 1, 17, 19), ("y", 2, 2, 19)], (c, code) =>
            {
                var other = code.DefineLabel();
                var end = code.DefineLabel();
                code.AconstNull().Astore2();
                code.Iload0().Ifle(other).LdcW(c.Constants.GetOrAddString("s")).Astore1().Aload1().Pop().Goto(end);
                code.MarkLabel(other).AconstNull().Astore1();
                code.MarkLabel(end).Aload2().Areturn();
            }).Should().Equal("x 5-9 V0", "a 0-13 arg", "x 11-13 V0");
        }

        /// <summary>
        /// The value that an argument has at first gets no local if nothing loads it.
        /// </summary>
        [TestMethod]
        public void RangeOfArgumentThatIsNotLoadedStartsAfterStore()
        {
            // a = 5; return a;
            GetRanges("LocalRangesArgument", "(I)I", [("a", 0, 0, 4)], (c, code) => code.Iconst5().Istore0().Iload0().Ireturn()).Should().Equal("a 2-4 V0");
        }

        /// <summary>
        /// A constructor keeps 'this' in a local once it is initialized, but debuggers show it anyway.
        /// </summary>
        [TestMethod]
        public void ThisHasNoRange()
        {
            GetRanges("LocalRangesThis", "(I)V", [("this", 0, 0, 5), ("a", 1, 0, 5)], (c, code) => code
                .Aload0().InvokeSpecial(c.Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V")).Return()).Should().Equal();
        }

        /// <summary>
        /// The code of a subroutine is copied behind the code of the method, with the offsets that it had. The copy starts and
        /// ends with a jump that has no offset.
        /// </summary>
        [TestMethod]
        public void SubroutineCopyHasRangesOfItsOwn()
        {
            // int x = 1; try { return x; } finally { x++; }, more or less
            GetRanges("LocalRangesSubroutine", "()I", [("x", 0, 2, 13)], (c, code) =>
            {
                var subroutine = code.DefineLabel();
                code.Iconst1().Istore0().Jsr(subroutine).Iload0().Ireturn();
                code.MarkLabel(subroutine).Astore1().Iinc(0, 1).Ret(1);
            }).Should().Equal("x 1-8 V0", "x 9-10 V0", "x 11-13 V0");
        }

        /// <summary>
        /// Without symbols, no variable has a range, because only the names in the debugging symbols need one.
        /// </summary>
        [TestMethod]
        public void NoRangesWithoutSymbols()
        {
            GetRanges("LocalRangesNoSymbols", "()I", [("x", 0, 2, 4)], (c, code) => code.Iconst1().Istore0().Iload0().Ireturn(), emitSymbols: false).Should().BeEmpty();
        }

        /// <summary>
        /// Entries that end before they start or after the code, that name a slot which the method does not have, or that cover
        /// no instruction, have no range. The name of an entry for such a slot need not be valid.
        /// </summary>
        [TestMethod]
        public void EntriesThatCoverNoCodeHaveNoRange()
        {
            GetRanges("LocalRangesInvalid", "()I", [("x", 0, 2, 2), ("x", 0, 4, 9), (null, 9, 0, 4), ("x", 0, 2, 9)], (c, code) => code.Iconst1().Istore0().Iload0().Ireturn()).Should().BeEmpty();
        }

    }

}
