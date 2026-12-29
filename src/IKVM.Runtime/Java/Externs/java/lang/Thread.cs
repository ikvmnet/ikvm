/*
  Copyright (C) 2007-2014 Jeroen Frijters

  This software is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.

  Jeroen Frijters
  jeroen@frijters.net
  
*/

#pragma warning disable CS0618 // Type or member is obsolete

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

using IKVM.Runtime;
using IKVM.Runtime.Accessors.Java.Lang;
using IKVM.Runtime.Util.Java.Security;

namespace IKVM.Java.Externs.java.lang
{

    /// <summary>
    /// Implements the native mthods of 'java.lang.Thread'.
    /// </summary>
    static class Thread
    {

#if FIRST_PASS == false

        static AccessControllerAccessor accessControllerAccessor;
        static ThreadAccessor threadAccessor;

        static AccessControllerAccessor AccessControllerAccessor => JVM.Internal.BaseAccessors.Get(ref accessControllerAccessor);

        static ThreadAccessor ThreadAccessor => JVM.Internal.BaseAccessors.Get(ref threadAccessor);

#endif

        /// <summary>
        /// Implements the native method 'getMainThreadGroup'.
        /// </summary>
        /// <returns></returns>
        public static object getMainThreadGroup()
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            return JVM.MainThreadGroup;
#endif
        }

        // this is called from JniInterface.cs
        internal static void WaitUntilLastJniThread()
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            int count = ThreadAccessor.InvokeIsDaemon(ThreadAccessor.InvokeCurrentThread()) ? 0 : 1;
            while (Interlocked.CompareExchange(ref global::java.lang.Thread.nonDaemonCount[0], 0, 0) > count)
                global::System.Threading.Thread.Sleep(1);
#endif
        }

        // this is called from JniInterface.cs
        internal static void AttachThreadFromJni(object threadGroup)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            if (ThreadAccessor.GetCurrent() == null)
                ThreadAccessor.Init(threadGroup ?? JVM.MainThreadGroup);
#endif
        }

        /// <summary>
        /// Implements the native method 'getStackTrace'.
        /// </summary>
        /// <param name="stack"></param>
        /// <returns></returns>
        public static global::java.lang.StackTraceElement[] getStackTrace(StackTrace stack)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            var stackTrace = new List<global::java.lang.StackTraceElement>();
            ExceptionHelper.ExceptionInfoHelper.Append(JVM.Context.ExceptionHelper, stackTrace, stack, 0, true);
            return stackTrace.ToArray();
#endif
        }

        /// <summary>
        /// Implements the native method 'getThreads'.
        /// </summary>
        /// <returns></returns>
        public static object getThreads()
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            return AccessControllerAccessor.InvokeDoPrivileged(new FuncPrivilegedAction<object[]>(() =>
            {
                var root = (global::java.lang.ThreadGroup)JVM.MainThreadGroup;

                // activeCount also counts threads that aren't alive, which enumerate leaves out, and threads can start
                // or end between the two calls. So allow for a few more, and only try again, with twice the room, if
                // enumerate used all of it, because then it may have left out live threads.
                var threads = new global::java.lang.Thread[root.activeCount() + 8];
                int count;
                while ((count = root.enumerate(threads)) == threads.Length)
                    threads = new global::java.lang.Thread[threads.Length * 2];

                // return a thread that its groups hold more than once only once
                var length = 0;
                for (var i = 0; i < count; i++)
                    if (Array.FindIndex(threads, 0, length, t => t == threads[i]) == -1)
                        threads[length++] = threads[i];

                Array.Resize(ref threads, length);
                return threads;
            }));
#endif
        }

        /// <summary>
        /// Implements the native method 'dumpThreads'.
        /// </summary>
        /// <param name="threads"></param>
        /// <returns></returns>
        public static object dumpThreads(object[] threads)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            var stacks = new global::java.lang.StackTraceElement[threads.Length][];
            for (int i = 0; i < threads.Length; i++)
            {
                var nativeThread = ThreadAccessor.GetNativeThread(threads[i]);
                if (nativeThread == null)
                {
                    stacks[i] = Array.Empty<global::java.lang.StackTraceElement>();
                }
                else
                {
#if NETFRAMEWORK
                    try
                    {
                        var suspended = false;
                        if ((nativeThread.ThreadState & global::System.Threading.ThreadState.Suspended) == 0 && nativeThread != global::System.Threading.Thread.CurrentThread)
                        {
                            suspended = true;
                            nativeThread.Suspend();
                        }

                        StackTrace stack;
                        try
                        {
                            stack = new StackTrace(nativeThread, true);
                        }
                        finally
                        {
                            if (suspended)
                                nativeThread.Resume();
                        }

                        stacks[i] = getStackTrace(stack);
                    }
                    catch (ThreadStateException)
                    {
                        stacks[i] = Array.Empty<global::java.lang.StackTraceElement>();
                    }
#else
                    if (nativeThread == global::System.Threading.Thread.CurrentThread)
                    {
                        stacks[i] = getStackTrace(new StackTrace(true));
                    }
                    else
                    {
                        stacks[i] = Array.Empty<global::java.lang.StackTraceElement>();
                    }
#endif
                }
            }

            return stacks;
#endif
        }

    }

}
