/*
  Copyright (C) 2002-2014 Jeroen Frijters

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
using System.Runtime.CompilerServices;
using System.Collections.Concurrent;
using System.Threading;

using IKVM.CoreLib.Exceptions;

#if IMPORTER
using IKVM.Tools.Importer;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    /// <summary>
    /// Maintains instances of <see cref="DynamicClassLoader"/>.
    /// </summary>
    class DynamicClassLoaderFactory
    {

#if IMPORTER == false

        /// <summary>
        /// The number in the last name from <see cref="NumberedTypeNameImpl"/>.
        /// </summary>
        static int lastNumber;

#endif

        readonly RuntimeContext context;

        /// <summary>
        /// Names in the assemblies that stay for good. An assembly that can be unloaded has its own, which go away with it.
        /// </summary>
        readonly ConcurrentDictionary<string, RuntimeJavaType> dynamicTypes = new();

        DynamicClassLoader instance;

#if IMPORTER == false

        /// <summary>
        /// Finds the class loader for an assembly that can be unloaded. Its entry lives as long as the assembly.
        /// </summary>
        readonly ConditionalWeakTable<Assembly, DynamicClassLoader> collectibleClassLoaders = new();

#endif

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        /// <exception cref="ArgumentNullException"></exception>
        public DynamicClassLoaderFactory(RuntimeContext context)
        {
            this.context = context ?? throw new ArgumentNullException(nameof(context));

#if IMPORTER == false
            // we attach to the AppDomain.TypeResolve event to be notified when the CLR cannot find a type, and we must provide it
            AppDomain.CurrentDomain.TypeResolve += new ResolveEventHandler(OnTypeResolve);

            // exclude '<Module>' as a valid type name, as it overlaps with the pseudo-type for global fields and methods
            dynamicTypes.TryAdd("<Module>", null);
#endif
        }

#if IMPORTER == false

        /// <summary>
        /// Invoked when the runtime cannot load a type.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        Assembly OnTypeResolve(object sender, ResolveEventArgs args)
        {
            if (args.RequestingAssembly != null && collectibleClassLoaders.TryGetValue(args.RequestingAssembly, out var loader))
                return Resolve(loader.DynamicTypes, args.Name);

            return Resolve(dynamicTypes, args.Name);
        }

        /// <summary>
        /// Attempts to resolve the given type name from the specified dictionary.
        /// </summary>
        /// <param name="dict"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        Assembly Resolve(ConcurrentDictionary<string, RuntimeJavaType> dict, string name)
        {
            if (dict.TryGetValue(name, out var type))
            {
                try
                {
                    type.Finish();
                    if (type is RuntimeByteCodeJavaType byteCodeType)
                        byteCodeType.CreateNestedType(name);

                    return type.TypeAsTBD.Assembly;
                }
                catch (TranslatableJavaException e)
                {
                    throw context.ExceptionHelper.MapException<Exception>(e, true, false);
                }
            }

            return null;
        }

#endif

        /// <summary>
        /// Gets the <see cref="DynamicClassLoader"/> instance which should be used for dynamic classes emitted by the given class loader.
        /// </summary>
        /// <param name="loader"></param>
        /// <returns></returns>
        [System.Security.SecuritySafeCritical]
        public DynamicClassLoader GetOrCreate(RuntimeClassLoader loader)
        {
#if IMPORTER
            // importer uses only one class loader, and we can just return a single dynamic class loader
            return new DynamicClassLoader(context, loader.Diagnostics, ((ImportClassLoader)loader).CreateModuleBuilder(), false, false, dynamicTypes);
#else
            var collectible = loader.NeedsCollectibleAssembly && CanUnloadAssemblies;

            // each assembly class loader gets its own dynamic class loader
            if (loader is RuntimeAssemblyClassLoader acl)
            {
                var name = acl.MainAssembly.GetName().Name + context.Options.DynamicAssemblySuffixAndPublicKey;
                foreach (var attr in acl.MainAssembly.GetCustomAttributes<InternalsVisibleToAttribute>())
                {
                    if (attr.AssemblyName == name)
                    {
                        var n = new AssemblyName(name);
#if NETFRAMEWORK
                        n.KeyPair = DynamicClassLoader.ForgedKeyPair.Instance;
#endif
                        return Create(loader, DynamicClassLoader.CreateModuleBuilder(context, n, collectible), true, collectible);
                    }
                }
            }

            // an assembly is unloaded as a whole, so a class loader that can go away doesn't share its assembly with others
            if (collectible)
                return Create(loader, DynamicClassLoader.CreateModuleBuilder(context, true), false, true);

            // the others share one, even if they need it for the first time at the same moment
            lock (this)
                return instance ??= Create(loader, DynamicClassLoader.CreateModuleBuilder(context, false), false, false);
#endif
        }

#if IMPORTER == false

        /// <summary>
        /// Gets whether .NET lets us make assemblies that can be unloaded.
        /// </summary>
        /// <remarks>
        /// Up to .NET 9, the process can crash when several of them go away together and one refers to another only through a
        /// third one (dotnet/runtime#116953). A class loader whose parent has a parent of its own is enough for that.
        /// </remarks>
        static bool CanUnloadAssemblies =>
#if NETFRAMEWORK
            AppDomain.CurrentDomain.IsFullyTrusted;
#else
            Environment.Version.Major >= 10;
#endif

        /// <summary>
        /// Makes a class loader for a new assembly. If the assembly can be unloaded, it is remembered as long as the assembly lives.
        /// </summary>
        /// <param name="loader">The class loader that needs it first.</param>
        /// <param name="moduleBuilder">The module of the assembly.</param>
        /// <param name="hasInternalAccess">Whether the assembly was made for the internals of another one.</param>
        /// <param name="isCollectible">Whether the assembly can be unloaded.</param>
        /// <returns>The class loader.</returns>
        DynamicClassLoader Create(RuntimeClassLoader loader, ModuleBuilder moduleBuilder, bool hasInternalAccess, bool isCollectible)
        {
            if (isCollectible == false)
                return new DynamicClassLoader(context, loader.Diagnostics, moduleBuilder, hasInternalAccess, false, dynamicTypes);

            // the CLR doesn't ask for types with the builder, but with the assembly behind it
            var instance = new DynamicClassLoader(context, loader.Diagnostics, moduleBuilder, hasInternalAccess, true, new() { ["<Module>"] = null });
            collectibleClassLoaders.Add(moduleBuilder.Assembly.ManifestModule.Assembly, instance);
            return instance;
        }

        /// <summary>
        /// Gets whether the type goes away when an assembly is unloaded.
        /// </summary>
        /// <param name="type">The type.</param>
        /// <returns><c>true</c> if its own assembly or that of a type argument can be unloaded.</returns>
        internal bool IsCollectible(Type type)
        {
#if NETFRAMEWORK
            // .NET Framework doesn't tell, but we know the assemblies that can be unloaded because of us
            while (type.HasElementType)
                type = type.GetElementType();

            if (type.IsGenericType && !type.IsGenericTypeDefinition && Array.Exists(type.GetGenericArguments(), IsCollectible))
                return true;

            return collectibleClassLoaders.TryGetValue(type.Assembly.ManifestModule.Assembly, out _);
#else
            return type.IsCollectible;
#endif
        }

#endif

        /// <summary>
        /// Associated the given Java type with the given type name, ensuring the actual stored name is unique.
        /// </summary>
        /// <param name="dict"></param>
        /// <param name="name"></param>
        /// <param name="javaType"></param>
        /// <returns></returns>
        public static string TypeNameMangleImpl(ConcurrentDictionary<string, RuntimeJavaType> dict, string name, RuntimeJavaType javaType)
        {
            // the CLR maximum type name length is 1023 characters, but we need to leave some room for the suffix that we may need to append to make the name unique
            const int MaxLength = 1000;

            if (name.Length > MaxLength)
                name = name.Substring(0, MaxLength) + "/truncated";

            var mangledTypeName = TypeNameUtil.ReplaceIllegalCharacters(name);
            var baseTypeName = mangledTypeName;
            int instanceId = 0;

            // advance through unique type names until we find a free one
            while (dict.TryAdd(mangledTypeName, javaType) == false)
            {
                javaType.ClassLoader.Diagnostics.GenericCompilerWarning($"Class name clash: {mangledTypeName}");
                mangledTypeName = baseTypeName + "/" + (++instanceId);
            }

            return mangledTypeName;
        }

#if IMPORTER == false

        /// <summary>
        /// Gets the Java type of a class that is compiled at run time. Other threads can use the class as soon as .NET has created it, which is a moment before the
        /// type is finished.
        /// </summary>
        /// <param name="type">The .NET type.</param>
        /// <returns>The Java type, or <c>null</c> if the runtime hasn't compiled this type.</returns>
        internal RuntimeJavaType FindJavaType(Type type)
        {
            if (type.Assembly.IsDynamic == false || type.IsNested)
                return null;

            // An assembly that can be unloaded has names of its own. It is known to be ours, so .NET isn't asked for the attribute of its module, which .NET 10 can
            // overlook, see RuntimeAnonymousJavaType.IsAnonymous.
            if (collectibleClassLoaders.TryGetValue(type.Assembly.ManifestModule.Assembly, out var loader) == false && context.AttributeHelper.IsJavaModule(type.Module) == false)
                return null;

            var names = loader?.DynamicTypes ?? dynamicTypes;
            names.TryGetValue(TypeNameUtil.Unescape(type.FullName), out var javaType);
            return javaType;
        }

        /// <summary>
        /// Associates the given Java type with a class that the runtime puts into it. When .NET asks for such a class, it doesn't name the class around it, so each one
        /// gets a number.
        /// </summary>
        /// <param name="dict">The Java types by the names of their classes.</param>
        /// <param name="name">The name of the class.</param>
        /// <param name="javaType">The Java type that the class is in.</param>
        /// <returns>The name with the number.</returns>
        public static string NumberedTypeNameImpl(ConcurrentDictionary<string, RuntimeJavaType> dict, string name, RuntimeJavaType javaType)
        {
            string numberedTypeName;

            do
                numberedTypeName = name + "/" + (uint)Interlocked.Increment(ref lastNumber);
            while (dict.TryAdd(numberedTypeName, javaType) == false);

            return numberedTypeName;
        }

#endif

    }

}
