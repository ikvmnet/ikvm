using System;

namespace IKVM.Runtime.Accessors.Java.Lang
{

#if FIRST_PASS == false && EXPORTER == false && IMPORTER == false

    /// <summary>
    /// Provides runtime access to the 'java.lang.ThreadGroup' type.
    /// </summary>
    internal sealed class ThreadGroupAccessor : Accessor<object>
    {

        Type javaLangVoid;
        Type javaLangThreadGroup;
        Type javaLangThread;

        MethodAccessor<Func<object, object, string, object>> init1;
        MethodAccessor<Func<object, string, object>> init2;
        MethodAccessor<Func<object>> init3;
        MethodAccessor<Func<object, object[], int, bool, int>> enumerate;
        MethodAccessor<Action<object, object, object>> uncaughtException;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="resolver"></param>
        public ThreadGroupAccessor(AccessorTypeResolver resolver) :
            base(resolver, "java.lang.ThreadGroup")
        {

        }

        Type JavaLangVoid => Resolve(ref javaLangVoid, "java.lang.Void");

        Type JavaLangThread => Resolve(ref javaLangThread, "java.lang.Thread");

        Type JavaLangThreadGroup => Resolve(ref javaLangThreadGroup, "java.lang.ThreadGroup");

        /// <summary>
        /// Invokes the constructor.
        /// </summary>
        /// <returns></returns>
        public object Init(object unused, object parent, string name) => GetConstructor(ref init1, JavaLangVoid, JavaLangThreadGroup, typeof(string)).Invoker(unused, parent, name);

        /// <summary>
        /// Invokes the constructor.
        /// </summary>
        /// <returns></returns>
        public object Init(object parent, string name) => GetConstructor(ref init2, JavaLangThreadGroup, typeof(string)).Invoker(parent, name);

        /// <summary>
        /// Invokes the constructor.
        /// </summary>
        /// <returns></returns>
        public object Init() => GetConstructor(ref init3).Invoker();

        /// <summary>
        /// Invokes the private 'enumerate' method for threads. Unlike the public ones it doesn't check access.
        /// </summary>
        public int InvokeEnumerate(object self, object[] list, int n, bool recurse) => GetMethod(ref enumerate, nameof(enumerate), typeof(int), JavaLangThread.MakeArrayType(), typeof(int), typeof(bool)).Invoker(self, list, n, recurse);

        /// <summary>
        /// Invokes the 'uncaughtException' method.
        /// </summary>
        public void InvokeUncaughtException(object self, object t, object e) => GetMethod(ref uncaughtException, nameof(uncaughtException), typeof(void), JavaLangThread, typeof(Exception)).Invoker(self, t, e);

    }

#endif

}
