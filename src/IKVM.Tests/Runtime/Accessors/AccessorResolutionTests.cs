using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using IKVM.Runtime;
using IKVM.Runtime.Accessors;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime.Accessors
{

    /// <summary>
    /// Checks that every member of every accessor resolves against the base library. An accessor only looks its
    /// member up on first use, so a wrong name or signature would otherwise go unnoticed until that call is made.
    /// </summary>
    [TestClass]
    public class AccessorResolutionTests
    {

        /// <summary>
        /// One public method of one accessor.
        /// </summary>
        public static IEnumerable<object[]> AccessorMethods => typeof(Accessor).Assembly.GetTypes()
            .Where(t => t.IsAbstract == false && typeof(Accessor).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.IsSpecialName == false)
            .Select(m => new object[] { m.DeclaringType.FullName, m.ToString() })
            .ToList();

        [TestMethod]
        [DynamicData(nameof(AccessorMethods))]
        public void MemberResolves(string accessorTypeName, string methodSignature)
        {
            var accessorType = typeof(Accessor).Assembly.GetType(accessorTypeName, true);
            var method = accessorType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Single(m => m.ToString() == methodSignature);

            // a fresh accessor, so nothing is cached yet and every call has to build its delegate
            var baseAssembly = JVM.Context.Resolver.ResolveBaseAssembly().AsReflection();
            var accessor = Activator.CreateInstance(accessorType, (AccessorTypeResolver)(n => baseAssembly.GetType(n)));
            var args = method.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();

            AccessorUtil.ResolveOnly = true;
            try
            {
                method.Invoke(accessor, args);
            }
            catch (TargetInvocationException e) when (e.InnerException is AccessorResolvedException)
            {
                // the member resolved and its delegate was built, and nothing ran
                return;
            }
            finally
            {
                AccessorUtil.ResolveOnly = false;
            }

            // the method returned without building a delegate, so it reads only the accessor's own type
            accessor.As<Accessor>().Type.Should().NotBeNull();
        }

    }

}
