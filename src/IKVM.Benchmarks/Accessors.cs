using System.Threading;

using BenchmarkDotNet.Attributes;

using IKVM.Runtime;
using IKVM.Runtime.Accessors.Java.Lang;

namespace IKVM.Benchmarks
{

    /// <summary>
    /// Warm calls through a runtime accessor, the way the runtime makes them: the accessor is found through
    /// <c>JVM.Internal.BaseAccessors</c> on every call, with the result cached in a static field.
    /// </summary>
    [MemoryDiagnoser]
    public class Accessors
    {

        static ThreadAccessor threadAccessor;

        static ThreadAccessor ThreadAccessor => JVM.Internal.BaseAccessors.Get(ref threadAccessor);

        object thread;

        [GlobalSetup]
        public void Setup()
        {
            thread = ThreadAccessor.InvokeCurrentThread();
            ThreadAccessor.GetNativeThread(thread);
            ThreadAccessor.InvokeIsDaemon(thread);
        }

        /// <summary>
        /// Reads the instance field <c>Thread.nativeThread</c>.
        /// </summary>
        [Benchmark]
        public Thread FieldRead() => ThreadAccessor.GetNativeThread(thread);

        /// <summary>
        /// Calls the static method <c>Thread.currentThread()</c>.
        /// </summary>
        [Benchmark]
        public object StaticCall() => ThreadAccessor.InvokeCurrentThread();

        /// <summary>
        /// Calls the instance method <c>Thread.isDaemon()</c>.
        /// </summary>
        [Benchmark]
        public bool InstanceCall() => ThreadAccessor.InvokeIsDaemon(thread);

    }

}
