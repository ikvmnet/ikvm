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
#elif NETFRAMEWORK
            // only some dynamic assemblies can be unloaded, and the class loader factory holds on to their types
            return false;
#else
            // a class literal knows its type before the class is loaded, which a reference is no reason to do
            return c.typeWrapper is RuntimeJavaType t ? t.IsCollectible : c.type != null && c.type.IsCollectible;
#endif
        }

    }

}
