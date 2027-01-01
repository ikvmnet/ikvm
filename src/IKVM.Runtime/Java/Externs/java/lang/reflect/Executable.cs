/*
  Copyright (C) 2007-2013 Jeroen Frijters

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

using IKVM.CoreLib.Runtime;
using IKVM.Runtime;

namespace IKVM.Java.Externs.java.lang.reflect
{

    static class Executable
    {

        public static object[] getParameters0(global::java.lang.reflect.Executable _this)
        {
#if FIRST_PASS
		    throw new NotImplementedException();
#else
            var mw = RuntimeJavaMethod.FromExecutable(_this);
            var methodParameters = mw.DeclaringType.GetMethodParameters(mw);
            if (methodParameters == null)
                return null;

            if (methodParameters == MethodParametersEntry.Malformed)
                throw new global::java.lang.reflect.MalformedParametersException("Invalid constant pool index");

            var parameters = new global::java.lang.reflect.Parameter[methodParameters.Length];
            for (int i = 0; i < parameters.Length; i++)
                parameters[i] = new global::java.lang.reflect.Parameter(methodParameters[i].name ?? "", (int)(ushort)methodParameters[i].accessFlags, _this, i);

            return parameters;
#endif
        }

        public static byte[] getTypeAnnotationBytes0(global::java.lang.reflect.Executable _this)
        {
            var mw = RuntimeJavaMethod.FromExecutable(_this);
            return mw.DeclaringType.GetMethodRawTypeAnnotations(mw);
        }

    }

}
