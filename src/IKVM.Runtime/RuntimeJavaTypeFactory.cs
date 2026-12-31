/*
  Copyright (C) 2002-2015 Jeroen Frijters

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
using System.Collections.Generic;

#if IMPORTER || EXPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
using ProtectionDomain = System.Object;
#else
using System.Reflection.Emit;

using ProtectionDomain = java.security.ProtectionDomain;
#endif

namespace IKVM.Runtime
{

#if !EXPORTER

    abstract class RuntimeJavaTypeFactory
    {

        internal abstract ModuleBuilder ModuleBuilder { get; }

        internal abstract RuntimeJavaType DefineClassImpl(Dictionary<string, RuntimeJavaType> types, RuntimeJavaType host, ClassFile f, RuntimeClassLoader classLoader, ProtectionDomain protectionDomain);

        internal abstract bool ReserveName(string name);

        internal abstract string AllocMangledName(RuntimeByteCodeJavaType tw);

#if !IMPORTER

        /// <summary>
        /// Allocates the name of a class that the runtime puts into the class of the given Java type.
        /// </summary>
        /// <param name="name">The name of the class.</param>
        /// <param name="javaType">The Java type that the class is in.</param>
        /// <returns>The name with a number at the end, which no other class has.</returns>
        internal abstract string AllocNestedTypeName(string name, RuntimeByteCodeJavaType javaType);

#endif

        internal abstract Type DefineUnloadable(string name);

        internal abstract Type DefineDelegate(int parameterCount, bool returnVoid);

        internal abstract bool HasInternalAccess { get; }

        /// <summary>
        /// Gets whether the types are in an assembly that can be unloaded.
        /// </summary>
        internal abstract bool IsCollectible { get; }

        /// <summary>
        /// Lets the types use a member of another assembly, whatever assemblies the types in its signature are in.
        /// </summary>
        /// <param name="member">The method or field, or <c>null</c>.</param>
        internal abstract void ReferenceSignature(RuntimeJavaMember member);

    }

#endif

}
