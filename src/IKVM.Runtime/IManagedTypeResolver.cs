#if IMPORTER || EXPORTER
using IKVM.Reflection;

using Type = IKVM.Reflection.Type;
#else
using System;
using System.Reflection;
#endif

namespace IKVM.Runtime;

/// <summary>
/// Resolves the managed assemblies and types a <see cref="RuntimeContext"/> needs.
/// </summary>
interface IManagedTypeResolver
{

    /// <summary>
    /// Resolves the named type from the IKVM runtime assembly.
    /// </summary>
    /// <param name="typeName"></param>
    /// <returns>The type, or <c>null</c> if it cannot be found.</returns>
    Type ResolveRuntimeType(string typeName);

    /// <summary>
    /// Resolves the named assembly from any reference source.
    /// </summary>
    /// <param name="assemblyName"></param>
    /// <returns></returns>
    Assembly ResolveAssembly(string assemblyName);

    /// <summary>
    /// Resolves the named type from any reference source.
    /// </summary>
    /// <param name="typeName"></param>
    /// <returns>The type, or <c>null</c> if it cannot be found.</returns>
    Type ResolveCoreType(string typeName);

    /// <summary>
    /// Resolves the known Java base assembly.
    /// </summary>
    /// <returns>The assembly, or <c>null</c> if there is none.</returns>
    Assembly ResolveBaseAssembly();

}
