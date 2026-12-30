using System.Runtime.InteropServices;

using FluentAssertions;

using java.lang;
using java.lang.management;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.management;

/// <summary>
/// Tests for <see cref="ManagementFactory"/>.
/// </summary>
[TestClass]
public class ManagementFactoryTests
{

    /// <summary>
    /// The bean for the operating system can be found by the interface of com.sun.management, too, which has more than the one of java.lang.management.
    /// </summary>
    [TestMethod]
    public void CanGetOperatingSystemBeanByInterface()
    {
        var bean = ManagementFactory.getPlatformMXBean((Class)typeof(global::com.sun.management.OperatingSystemMXBean));
        bean.Should().BeSameAs(ManagementFactory.getOperatingSystemMXBean());
    }

    /// <summary>
    /// Only on Unix does the bean for the operating system have the interface for Unix. Elsewhere the interface is known, but no bean has it.
    /// </summary>
    [TestMethod]
    public void CanGetUnixOperatingSystemBeanByInterface()
    {
        var beans = ManagementFactory.getPlatformMXBeans((Class)typeof(global::com.sun.management.UnixOperatingSystemMXBean));
        beans.size().Should().Be(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? 0 : 1);
    }

    /// <summary>
    /// Asking for the beans of the garbage collectors isn't an error if there are none.
    /// </summary>
    [TestMethod]
    public void CanGetGarbageCollectorBeansByInterface()
    {
        var beans = ManagementFactory.getPlatformMXBeans((Class)typeof(global::com.sun.management.GarbageCollectorMXBean));
        beans.size().Should().Be(ManagementFactory.getGarbageCollectorMXBeans().size());
    }

}
