/*
  Copyright (C) 2007-2015 Jeroen Frijters
  Copyright (C) 2009 Volker Berlin (i-net software)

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
using System;

using IKVM.Runtime;

namespace IKVM.Java.Externs.java.lang.@ref
{

    /// <summary>
    /// Implements the native methods for 'java.lang.ref.Reference'.
    /// </summary>
    static class Reference
    {

        /// <summary>
        /// Implements the native method 'isCollectible'.
        /// </summary>
        /// <param name="c"></param>
        /// <returns></returns>
        public static bool isCollectible(global::java.lang.Class c)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            // a class literal knows its type before the class is loaded, which a reference is no reason to do
            return c.typeWrapper is RuntimeJavaType t ? t.IsCollectible : c.type != null && JVM.Context.DynamicClassLoaderFactory.IsCollectible(c.type);
#endif
        }

        /// <summary>
        /// Implements the native method 'newSoftReference'.
        /// </summary>
        /// <param name="classOrLoader">The class or class loader that the soft reference is for.</param>
        /// <returns>A reference that keeps it for some time after its last use, unless it is in a load context.</returns>
        public static WeakReference newSoftReference(object classOrLoader)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            var loader = classOrLoader is global::java.lang.Class c ? RuntimeJavaType.FromClass(c).ClassLoader : ((global::java.lang.ClassLoader)classOrLoader).wrapper;

            // an assembly in a load context goes away when its host unloads it, and must not wait for a cache
            return loader is RuntimeAssemblyClassLoader or RuntimeGenericClassLoader ? new WeakReference(classOrLoader) : new SoftClassReference(classOrLoader);
#endif
        }

    }

}
