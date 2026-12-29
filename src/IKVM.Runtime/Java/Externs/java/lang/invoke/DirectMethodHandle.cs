/*
  Copyright (C) 2011-2015 Jeroen Frijters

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

namespace IKVM.Java.Externs.java.lang.invoke
{

    static class DirectMethodHandle
	{

		// this is called from DirectMethodHandle.makeAllocator() via a map.xml prologue patch
		public static global::java.lang.invoke.DirectMethodHandle makeStringAllocator(global::java.lang.invoke.MemberName member)
		{
#if FIRST_PASS
			throw new NotImplementedException();
#else
			// we cannot construct strings and delegates via the standard two-pass approach (allocateInstance followed by constructor invocation),
			// so we special case their construction here (MethodHandleNatives gives these members a target that returns the new object)
			if (MethodHandleUtil.RequiresNewobj(RuntimeJavaType.FromClass(member.getDeclaringClass())))
			{
				global::java.lang.invoke.MethodType mt = member.getMethodType().changeReturnType(member.getDeclaringClass());
				// the form is shared by all static handles with the same basic type, so it must not be created for the exact type
				return new global::java.lang.invoke.DirectMethodHandle(mt, global::java.lang.invoke.DirectMethodHandle._preparedLambdaForm(mt.basicType(), global::java.lang.invoke.MethodTypeForm.LF_INVSTATIC), member, null);
			}

			return null;
#endif
		}

	}

}