using System;

using FluentAssertions;

using IKVM.Runtime;
using IKVM.Runtime.Accessors.Java.Lang;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime.Accessors
{

    /// <summary>
    /// Checks that a call through an accessor allocates nothing once the accessor and its member are initialized.
    /// </summary>
    [TestClass]
    public class AccessorAllocationTests
    {

#if NET

        static ThreadAccessor threadAccessor;

        /// <summary>
        /// Found the way the runtime finds its accessors: through <c>JVM.Internal.BaseAccessors</c> on every call.
        /// </summary>
        static ThreadAccessor ThreadAccessor => JVM.Internal.BaseAccessors.Get(ref threadAccessor);

        [TestMethod]
        public void FieldReadShouldNotAllocate()
        {
            var thread = ThreadAccessor.InvokeCurrentThread();
            ShouldNotAllocate(() => ThreadAccessor.GetNativeThread(thread));
        }

        [TestMethod]
        public void StaticCallShouldNotAllocate()
        {
            ShouldNotAllocate(() => ThreadAccessor.InvokeCurrentThread());
        }

        [TestMethod]
        public void InstanceCallShouldNotAllocate()
        {
            var thread = ThreadAccessor.InvokeCurrentThread();
            ShouldNotAllocate(() => ThreadAccessor.InvokeIsDaemon(thread));
        }

        /// <summary>
        /// Runs the action once to initialize what it uses, then checks that running it again allocates nothing.
        /// </summary>
        /// <param name="action"></param>
        static void ShouldNotAllocate(Action action)
        {
            action();

            var start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                action();

            var allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            allocated.Should().Be(0);
        }

#endif

    }

}
