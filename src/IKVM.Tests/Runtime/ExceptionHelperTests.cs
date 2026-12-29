using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    [TestClass]
    public class ExceptionHelperTests
    {

        /// <summary>
        /// Defines a type whose static constructor fails, in an assembly of its own.
        /// </summary>
        /// <param name="typeName"></param>
        /// <returns></returns>
        static Type DefineFailingType(string typeName)
        {
            var name = new AssemblyName("IKVM.Tests.ExceptionHelperTests." + Guid.NewGuid().ToString("N"));
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            var type = assembly.DefineDynamicModule(name.Name).DefineType(typeName);
            type.DefineTypeInitializer().GetILGenerator().ThrowException(typeof(InvalidOperationException));
            return type.CreateType();
        }

        /// <summary>
        /// Uses the type, and returns the error that Java code gets to see.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        static Exception Use(Type type)
        {
            try
            {
                RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                return null;
            }
            catch (Exception e)
            {
                return global::ikvm.runtime.Util.mapException(e);
            }
        }

        /// <summary>
        /// The CLR reports a failed type by its name alone. The runtime has to tell types with the same name apart, and
        /// still has to recognize each of them when it is used again.
        /// </summary>
        [TestMethod]
        public void FailedTypesWithTheSameNameInDifferentAssembliesAreToldApart()
        {
            var type1 = DefineFailingType("ExceptionHelperTests.Failing");
            var type2 = DefineFailingType("ExceptionHelperTests.Failing");

            Use(type1).Should().BeOfType<global::java.lang.ExceptionInInitializerError>();
            Use(type2).Should().BeOfType<global::java.lang.ExceptionInInitializerError>();
            Use(type1).Should().BeOfType<global::java.lang.NoClassDefFoundError>();
            Use(type2).Should().BeOfType<global::java.lang.NoClassDefFoundError>();
        }

        /// <summary>
        /// Java code can catch the same .NET exception twice, and then throw both of the Java exceptions that stood for it.
        /// </summary>
        [TestMethod]
        public void AllJavaExceptionsOfOneDotNetExceptionCanBeRethrown()
        {
            var e = new NullReferenceException();
            var first = global::ikvm.runtime.Util.mapException(e);
            var second = global::ikvm.runtime.Util.mapException(e);
            first.Should().BeOfType<global::java.lang.NullPointerException>();
            second.Should().BeOfType<global::java.lang.NullPointerException>();

            global::ikvm.runtime.Util.unmapException(first).Should().BeSameAs(e);
            global::ikvm.runtime.Util.unmapException(second).Should().BeSameAs(e);
            global::ikvm.runtime.Util.mapException(e).Should().BeSameAs(second);
        }

        /// <summary>
        /// Several threads can throw the same .NET exception. The threads start each round together, so that they map an
        /// exception that none of them has mapped before at the same time.
        /// </summary>
        [TestMethod]
        public void SameExceptionCanBeMappedByManyThreads()
        {
            const int threadCount = 4;
            var errors = new ConcurrentQueue<Exception>();
            var exceptions = Enumerable.Range(0, 4000).Select(i => i % 2 == 0 ? new NullReferenceException() : new Exception()).ToArray();

            using var barrier = new Barrier(threadCount);
            var threads = Enumerable.Range(0, threadCount).Select(_ => new Thread(() =>
            {
                foreach (var e in exceptions)
                {
                    barrier.SignalAndWait();

                    try
                    {
                        global::ikvm.runtime.Util.unmapException(global::ikvm.runtime.Util.mapException(e));
                    }
                    catch (Exception x)
                    {
                        errors.Enqueue(x);
                    }
                }
            })).ToArray();

            foreach (var thread in threads)
                thread.Start();
            foreach (var thread in threads)
                thread.Join();

            errors.Should().BeEmpty();
        }

    }

}
