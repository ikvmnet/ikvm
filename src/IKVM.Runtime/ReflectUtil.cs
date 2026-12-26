/*
  Copyright (C) 2008-2012 Jeroen Frijters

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

#if IMPORTER || EXPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    static class ReflectUtil
    {

        internal static bool IsSameAssembly(Type type1, Type type2)
        {
            return IsSameAssembly(type1.Assembly, type2.Assembly);
        }

        /// <summary>
        /// Gets whether both objects stand for the same assembly.
        /// </summary>
        /// <param name="assembly1"></param>
        /// <param name="assembly2"></param>
        /// <returns></returns>
        internal static bool IsSameAssembly(Assembly assembly1, Assembly assembly2)
        {
#if IMPORTER || EXPORTER
            return assembly1.Equals(assembly2);
#else
            // the builder of a dynamic assembly and the assembly of its finished types are different objects,
            // which are not equal since .NET 8, but both have the same module
            return assembly1.ManifestModule.Equals(assembly2.ManifestModule);
#endif
        }

        internal static bool IsFromAssembly(Type type, Assembly assembly)
        {
            return IsSameAssembly(type.Assembly, assembly);
        }

        internal static Assembly GetAssembly(Type type)
        {
            return type.Assembly;
        }

        internal static bool IsDynamicAssembly(Assembly asm)
        {
#if IMPORTER || EXPORTER
            return false;
#else
            return asm.IsDynamic;
#endif
        }

        internal static bool IsReflectionOnly(Type type)
        {
            while (type.HasElementType)
                type = type.GetElementType();

            var asm = type.Assembly;
            if (asm != null && asm.ReflectionOnly)
                return true;

            if (!type.IsGenericType || type.IsGenericTypeDefinition)
                return false;

            // we have a generic type instantiation, it might have ReflectionOnly type arguments
            foreach (Type arg in type.GetGenericArguments())
                if (IsReflectionOnly(arg))
                    return true;

            return false;
        }

        internal static bool ContainsTypeBuilder(Type type)
        {
            while (type.HasElementType)
                type = type.GetElementType();

            if (!type.IsGenericType || type.IsGenericTypeDefinition)
                return type is TypeBuilder;

            foreach (Type arg in type.GetGenericArguments())
                if (ContainsTypeBuilder(arg))
                    return true;

            return type.GetGenericTypeDefinition() is TypeBuilder;
        }

        internal static bool IsVector(Type type)
        {
#if IMPORTER || EXPORTER
            return type.IsSZArray;
#else
#if NET
            return type.IsSZArray;
#else
            // there's no API to distinguish an array of rank 1 from a vector,
            // so we check if the type name ends in [], which indicates it's a vector
            // (non-vectors will have [*] or [,]).
            return type.IsArray && type.Name.EndsWith("[]");
#endif
#endif
        }

        internal static bool IsDynamicMethod(MethodInfo method)
        {
            // there's no way to distinguish a baked DynamicMethod from a RuntimeMethodInfo and
            // on top of that Mono behaves completely different from .NET
            try
            {
                // on Mono 2.10 the MetadataToken property returns zero instead of throwing InvalidOperationException
                return method.MetadataToken == 0;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

        internal static MethodBuilder DefineTypeInitializer(TypeBuilder typeBuilder, RuntimeClassLoader loader)
        {
            var attr = MethodAttributes.Static | MethodAttributes.RTSpecialName | MethodAttributes.SpecialName | MethodAttributes.Private;
            return typeBuilder.DefineMethod(ConstructorInfo.TypeConstructorName, attr, null, Type.EmptyTypes);
        }

        internal static bool MatchNameAndPublicKeyToken(AssemblyName name1, AssemblyName name2)
        {
            return name1.Name.Equals(name2.Name, StringComparison.OrdinalIgnoreCase) && CompareKeys(name1.GetPublicKeyToken(), name2.GetPublicKeyToken());
        }

        static bool CompareKeys(byte[] b1, byte[] b2)
        {
            int len1 = b1 == null ? 0 : b1.Length;
            int len2 = b2 == null ? 0 : b2.Length;
            if (len1 != len2)
                return false;

            for (int i = 0; i < len1; i++)
                if (b1[i] != b2[i])
                    return false;

            return true;
        }

        internal static bool IsConstructor(MethodBase method)
        {
            return method.IsSpecialName && method.Name == ConstructorInfo.ConstructorName;
        }

        internal static MethodBuilder DefineConstructor(TypeBuilder tb, MethodAttributes attribs, Type[] parameterTypes)
        {
            return tb.DefineMethod(ConstructorInfo.ConstructorName, attribs | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName, null, parameterTypes);
        }

        /// <summary>
        /// Returns <c>true</c> if the type can be the owner of a dynamic method.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        internal static bool CanOwnDynamicMethod(Type type)
        {
#if NET && !IMPORTER && !EXPORTER
            // up to .NET 9, the CLR can crash when it unloads an assembly that owns a dynamic method together with one it refers to
            if (type != null && type.IsCollectible)
                return false;
#endif

            return type != null && !type.IsInterface && !type.HasElementType && !type.IsGenericTypeDefinition && !type.IsGenericParameter;
        }

        internal static bool MatchParameterInfos(ParameterInfo p1, ParameterInfo p2)
        {
            if (p1.ParameterType != p2.ParameterType)
            {
                return false;
            }
            if (!MatchTypes(p1.GetOptionalCustomModifiers(), p2.GetOptionalCustomModifiers()))
            {
                return false;
            }
            if (!MatchTypes(p1.GetRequiredCustomModifiers(), p2.GetRequiredCustomModifiers()))
            {
                return false;
            }
            return true;
        }

        private static bool MatchTypes(Type[] t1, Type[] t2)
        {
            if (t1.Length == t2.Length)
            {
                for (int i = 0; i < t1.Length; i++)
                {
                    if (t1[i] != t2[i])
                    {
                        return false;
                    }
                }
                return true;
            }
            return false;
        }

#if IMPORTER

        internal static Type GetMissingType(Type type)
        {
            while (type.HasElementType)
                type = type.GetElementType();

            if (type.__IsMissing)
            {
                return type;
            }
            else if (type.__ContainsMissingType)
            {
                if (type.IsGenericType)
                {
                    foreach (var arg in type.GetGenericArguments())
                    {
                        var t1 = GetMissingType(arg);
                        if (t1.__IsMissing)
                            return t1;
                    }
                }

                throw new NotImplementedException(type.FullName);
            }
            else
            {
                return type;
            }
        }

#endif

    }

}
