using System;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests for <see cref="RuntimeContext"/>.
    /// </summary>
    [TestClass]
    public class RuntimeContextTests
    {

#if NET

        /// <summary>
        /// The compiler reads some of these properties several times for every instruction, so a read should be free once
        /// the object exists.
        /// </summary>
        [TestMethod]
        public void ReadingPropertiesShouldNotAllocate()
        {
            var context = JVM.Context;
            var properties = typeof(RuntimeContext).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(i => i.PropertyType.IsValueType == false).ToArray();
            properties.Should().Contain(i => i.Name == nameof(RuntimeContext.Types));

            foreach (var property in properties)
            {
                var read = (Func<RuntimeContext, object>)property.GetMethod.CreateDelegate(typeof(Func<RuntimeContext, object>));

                // the first read creates the object
                var value = read(context);
                value.Should().NotBeNull();

                var same = true;
                var start = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                    same &= read(context) == value;

                var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
                allocated.Should().Be(0, "{0} already exists", property.Name);
                same.Should().BeTrue("there is one {0} per context", property.Name);
            }
        }

#endif

    }

}
