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
using System.Collections.Generic;
using System.Runtime.CompilerServices;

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

#if !IMPORTER && !EXPORTER

        /// <summary>
        /// The locks of the dynamic modules that <see cref="GetSyncRoot"/> was asked for.
        /// </summary>
        static readonly ConditionalWeakTable<Module, object> syncRoots = new();

#endif

        internal static bool IsSameAssembly(Type type1, Type type2)
        {
            return IsSameAssembly(type1.Assembly, type2.Assembly);
        }

        /// <summary>
        /// Gets whether both objects stand for the same assembly.
        /// </summary>
        /// <param name="assembly1">One of them.</param>
        /// <param name="assembly2">The other one.</param>
        /// <returns><c>true</c> if they stand for the same assembly.</returns>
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

        internal static MethodBuilder DefineTypeInitializer(TypeBuilder typeBuilder)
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
        /// Gets the lock that .NET takes when it writes to a dynamic module.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Several threads can compile classes into the same module, so whoever writes to it has to hold this lock. Most methods of Reflection.Emit take it
        /// themselves. Those that don't are called through the methods below, and <c>CodeEmitter</c> takes it while it writes the code of a method.
        /// Without the lock, two things go wrong:
        /// </para>
        /// <list type="bullet">
        /// <item>.NET Framework and .NET before version 10 mix up the names of types, because they add the types in the signature of a constructor of another
        /// assembly to the module without any lock.</item>
        /// <item>Threads wait for each other forever, on every version of .NET. A method gets its token under a lock of its type, for which .NET then takes this
        /// lock, while another thread that already holds this lock waits for the one of the type.</item>
        /// </list>
        /// <para>
        /// Don't load, link or finish classes while holding it, because that takes other locks.
        /// </para>
        /// </remarks>
        /// <param name="module">The module to write to.</param>
        /// <returns>The object to lock.</returns>
        internal static object GetSyncRoot(Module module)
        {
#if IMPORTER || EXPORTER
            // only one thread writes to the module
            return module;
#else
            // the module of finished types has no lock of its own, but its assembly has the one that the builder uses
            return syncRoots.GetValue(module, static m =>
            {
                var owner = m is ModuleBuilder ? (object)m : m.Assembly;
                return owner.GetType().GetProperty("SyncRoot", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(owner) ?? new object();
            });
#endif
        }

        /// <summary>
        /// Creates a type, holding the lock for those who need several modules.
        /// </summary>
        /// <remarks>
        /// .NET can ask the runtime to finish other types meanwhile, which can be in other modules, see <see cref="ModuleLock"/>.
        /// </remarks>
        /// <param name="tb">The type.</param>
        /// <returns>The finished type.</returns>
        internal static Type CreateType(TypeBuilder tb)
        {
#if IMPORTER || EXPORTER
            return tb.CreateType();
#else
            lock (ModuleLock.Several)
                return tb.CreateType();
#endif
        }

        /// <summary>
        /// Lets a method override another one, holding the locks of the modules of both.
        /// </summary>
        /// <param name="tb">The type.</param>
        /// <param name="body">The method of the type.</param>
        /// <param name="declaration">The method that it overrides, which can be in another module.</param>
        internal static void DefineMethodOverride(TypeBuilder tb, MethodInfo body, MethodInfo declaration)
        {
#if !IMPORTER && !EXPORTER
            List<object> locks = null;
            ModuleLock.Add(ref locks, tb.Module, declaration);
            if (locks != null)
            {
                ModuleLock.Hold(locks, () => tb.DefineMethodOverride(body, declaration));
                return;
            }
#endif

            tb.DefineMethodOverride(body, declaration);
        }

        /// <summary>
        /// Sets a custom attribute on a type, holding the lock of its module.
        /// </summary>
        /// <param name="tb">The type.</param>
        /// <param name="cab">The attribute.</param>
        internal static void SetCustomAttribute(TypeBuilder tb, CustomAttributeBuilder cab)
        {
            lock (GetSyncRoot(tb.Module))
                tb.SetCustomAttribute(cab);
        }

        /// <summary>
        /// Sets a custom attribute on a method, holding the lock of its module.
        /// </summary>
        /// <param name="mb">The method.</param>
        /// <param name="cab">The attribute.</param>
        internal static void SetCustomAttribute(MethodBuilder mb, CustomAttributeBuilder cab)
        {
            lock (GetSyncRoot(mb.Module))
                mb.SetCustomAttribute(cab);
        }

        /// <summary>
        /// Sets a custom attribute on a field, holding the lock of its module.
        /// </summary>
        /// <param name="fb">The field.</param>
        /// <param name="cab">The attribute.</param>
        internal static void SetCustomAttribute(FieldBuilder fb, CustomAttributeBuilder cab)
        {
            lock (GetSyncRoot(fb.Module))
                fb.SetCustomAttribute(cab);
        }

        /// <summary>
        /// Sets a custom attribute on a property, holding the lock of its module.
        /// </summary>
        /// <param name="pb">The property.</param>
        /// <param name="cab">The attribute.</param>
        internal static void SetCustomAttribute(PropertyBuilder pb, CustomAttributeBuilder cab)
        {
            lock (GetSyncRoot(pb.Module))
                pb.SetCustomAttribute(cab);
        }

        /// <summary>
        /// Sets a custom attribute on a parameter, holding the lock of its module.
        /// </summary>
        /// <param name="pb">The parameter, which doesn't know its module.</param>
        /// <param name="loader">The class loader of the class that is being compiled.</param>
        /// <param name="cab">The attribute.</param>
        internal static void SetCustomAttribute(ParameterBuilder pb, RuntimeClassLoader loader, CustomAttributeBuilder cab)
        {
#if IMPORTER || EXPORTER
            pb.SetCustomAttribute(cab);
#else
            lock (GetSyncRoot(loader.GetTypeWrapperFactory().ModuleBuilder))
                pb.SetCustomAttribute(cab);
#endif
        }

        /// <summary>
        /// Sets the implementation flags of a method, holding the lock of its module.
        /// </summary>
        /// <param name="mb">The method.</param>
        /// <param name="attributes">The flags.</param>
        internal static void SetImplementationFlags(MethodBuilder mb, MethodImplAttributes attributes)
        {
            lock (GetSyncRoot(mb.Module))
                mb.SetImplementationFlags(attributes);
        }

        /// <summary>
        /// Defines a parameter of a method, holding the lock of its module.
        /// </summary>
        /// <param name="mb">The method.</param>
        /// <param name="position">The number of the parameter, or 0 for the return value.</param>
        /// <param name="attributes">The attributes of the parameter.</param>
        /// <param name="name">The name of the parameter, or <c>null</c>.</param>
        /// <returns>The parameter.</returns>
        internal static ParameterBuilder DefineParameter(MethodBuilder mb, int position, ParameterAttributes attributes, string name)
        {
            lock (GetSyncRoot(mb.Module))
                return mb.DefineParameter(position, attributes, name);
        }

        /// <summary>
        /// Adds an interface to a type, holding the lock of its module.
        /// </summary>
        /// <param name="tb">The type.</param>
        /// <param name="interfaceType">The interface that the type implements.</param>
        internal static void AddInterfaceImplementation(TypeBuilder tb, Type interfaceType)
        {
            lock (GetSyncRoot(tb.Module))
                tb.AddInterfaceImplementation(interfaceType);
        }

        /// <summary>
        /// Sets the value of a constant, holding the lock of its module.
        /// </summary>
        /// <param name="fb">The field.</param>
        /// <param name="value">The value.</param>
        internal static void SetConstant(FieldBuilder fb, object value)
        {
            lock (GetSyncRoot(fb.Module))
                fb.SetConstant(value);
        }

        /// <summary>
        /// Sets the method that gets the value of a property, holding the lock of its module.
        /// </summary>
        /// <param name="pb">The property.</param>
        /// <param name="mb">The method.</param>
        internal static void SetGetMethod(PropertyBuilder pb, MethodBuilder mb)
        {
            lock (GetSyncRoot(pb.Module))
                pb.SetGetMethod(mb);
        }

        /// <summary>
        /// Sets the method that sets the value of a property, holding the lock of its module.
        /// </summary>
        /// <param name="pb">The property.</param>
        /// <param name="mb">The method.</param>
        internal static void SetSetMethod(PropertyBuilder pb, MethodBuilder mb)
        {
            lock (GetSyncRoot(pb.Module))
                pb.SetSetMethod(mb);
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
            // (dotnet/runtime#116953); we don't unload classes there, but a host can do it with assemblies of its own
            if (type != null && type.IsCollectible)
                return false;
#elif NETFRAMEWORK && !IMPORTER && !EXPORTER && !FIRST_PASS
            // .NET Framework never frees an assembly that has owned a dynamic method, although nothing refers to its types any more
            if (type != null && JVM.Context.DynamicClassLoaderFactory.IsCollectible(type))
                return false;
#endif

            return type != null && !type.IsInterface && !type.HasElementType && !type.IsGenericTypeDefinition && !type.IsGenericParameter;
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
