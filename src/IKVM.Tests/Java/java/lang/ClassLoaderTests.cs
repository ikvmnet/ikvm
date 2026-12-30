using System;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang
{

    /// <summary>
    /// Tests how class loaders search for classes and resources.
    /// </summary>
    [TestClass]
    public class ClassLoaderTests
    {

        /// <summary>
        /// An application can keep the resources of an assembly in another one, and has a handler that tells .NET which one it is. Java finds them there, too.
        /// </summary>
        [TestMethod]
        public void FindsResourceThatHandlerProvides()
        {
            const string name = "IKVM.Tests.Runtime.Vfs.VfsTestResource.txt";

            // this assembly has the resource, and the one of FluentAssertions doesn't
            var type = (global::java.lang.Class)typeof(AssertionExtensions);
            type.getResource("/" + name).Should().BeNull();

            ResolveEventHandler handler = (_, args) => args.Name == name ? typeof(ClassLoaderTests).Assembly : null;
            AppDomain.CurrentDomain.ResourceResolve += handler;

            try
            {
                var stream = type.getResourceAsStream("/" + name);
                stream.Should().NotBeNull();
                new global::java.io.BufferedReader(new global::java.io.InputStreamReader(stream, "UTF-8")).readLine().Should().EndWith("TEST");
            }
            finally
            {
                AppDomain.CurrentDomain.ResourceResolve -= handler;
            }
        }

    }

}
