using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Tools.Runner.Diagnostics;
using IKVM.Tools.Runner.Importer;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Util;

/// <summary>
/// Compiles Java classes with the ikvmc that was built along with the tests.
/// </summary>
static class TestImporter
{

    /// <summary>
    /// The folder of the tests.
    /// </summary>
    static readonly string BaseDirectory = Path.GetDirectoryName(typeof(TestImporter).Assembly.Location);

    /// <summary>
    /// The framework that ikvmc runs on.
    /// </summary>
#if NETFRAMEWORK
    const string ToolFramework = "net472";
#else
    const string ToolFramework = "net10.0";
#endif

    /// <summary>
    /// The framework of the IKVM libraries to compile against.
    /// </summary>
#if NETFRAMEWORK
    const string LibraryFramework = "net472";
#elif NET8_0_OR_GREATER
    const string LibraryFramework = "net8.0";
#else
    const string LibraryFramework = "net6.0";
#endif

    /// <summary>
    /// Gets the folder of the ikvmc for the platform the tests run on.
    /// </summary>
    static string ToolPath => Path.Combine(BaseDirectory, "ikvmc", ToolFramework, RuntimeIdentifier);

    /// <summary>
    /// Gets the folder of the IKVM libraries to compile against.
    /// </summary>
    static string LibraryPath => Path.Combine(BaseDirectory, "lib", LibraryFramework);

    /// <summary>
    /// Gets the folders of the reference assemblies of the framework the tests run on.
    /// </summary>
#if NETFRAMEWORK
    static IEnumerable<string> ReferencePaths => DotNetSdkUtil.GetPathToReferenceAssemblies("net472", ".NETFramework", "4.7.2");
#elif NET10_0_OR_GREATER
    static IEnumerable<string> ReferencePaths => DotNetSdkUtil.GetPathToReferenceAssemblies("net10.0", ".NET", "10.0");
#elif NET8_0_OR_GREATER
    static IEnumerable<string> ReferencePaths => DotNetSdkUtil.GetPathToReferenceAssemblies("net8.0", ".NET", "8.0");
#else
    static IEnumerable<string> ReferencePaths => DotNetSdkUtil.GetPathToReferenceAssemblies("net6.0", ".NET", "6.0");
#endif

    /// <summary>
    /// Gets the identifier of the platform the tests run on, such as win-x64.
    /// </summary>
    static string RuntimeIdentifier
    {
        get
        {
            var os = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "win" : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "osx" : "linux";
            return $"{os}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}";
        }
    }

    /// <summary>
    /// Gets whether there is an ikvmc for the platform the tests run on.
    /// </summary>
    public static bool IsSupported => Directory.Exists(ToolPath);

    /// <summary>
    /// Compiles a JAR or class file with ikvmc and loads the assembly.
    /// </summary>
    /// <param name="context">Receives the messages of ikvmc.</param>
    /// <param name="input">The path of the JAR or class file. The assembly gets its name and is written next to it.</param>
    /// <param name="classLoader">The class name of the class loader of the assembly, or <c>null</c> for the default.</param>
    /// <returns></returns>
    public static async Task<Assembly> ImportAsync(TestContext context, string input, string classLoader = null)
    {
        // for classes in the values of annotations, the runtime looks for the assembly by its name, and .NET Framework
        // doesn't find one that was loaded from a path on its own
        var assembly = Assembly.LoadFrom(await CompileAsync(context, input, classLoader));
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) => args.Name == assembly.FullName ? assembly : null;
        return assembly;
    }

    /// <summary>
    /// Compiles a JAR or class file with ikvmc.
    /// </summary>
    /// <param name="context">Receives the messages of ikvmc.</param>
    /// <param name="input">The path of the JAR or class file. The assembly gets its name and is written next to it.</param>
    /// <param name="classLoader">The class name of the class loader of the assembly, or <c>null</c> for the default.</param>
    /// <param name="references">The paths of other assemblies that the classes need.</param>
    /// <returns>The path of the assembly.</returns>
    public static async Task<string> CompileAsync(TestContext context, string input, string classLoader = null, params string[] references)
    {
        var output = Path.ChangeExtension(input, ".dll");
        var options = new IkvmImporterOptions()
        {
            Runtime = Path.Combine(LibraryPath, "IKVM.Runtime.dll"),
            ResponseFile = Path.ChangeExtension(input, ".rsp"),
            Input = { input },
            Assembly = Path.GetFileNameWithoutExtension(input),
            Output = output,
            ClassLoader = classLoader,
            NoStdLib = true,
            Lib = [.. ReferencePaths, LibraryPath],
        };

        foreach (var file in ReferencePaths.SelectMany(i => Directory.GetFiles(i, "*.dll")).Where(DotNetSdkUtil.IsAssembly).Concat(references))
            options.References.Add(file);

        var launcher = new IkvmImporterLauncher(ToolPath, new IkvmToolDelegateDiagnosticListener(e =>
        {
            lock (context)
                context.WriteLine(e.Message, e.Args);
        }));

        (await launcher.ExecuteAsync(options)).Should().Be(0);
        return output;
    }

}
