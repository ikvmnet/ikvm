using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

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

    }

}
