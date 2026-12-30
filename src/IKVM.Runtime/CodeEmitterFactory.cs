/*
  Copyright (C) 2002-2012 Jeroen Frijters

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

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

class CodeEmitterFactory
{

    readonly RuntimeContext _context;

    MethodInfo _objectToString;
    MethodInfo _verboseCastFailure;
    MethodInfo _monitorEnter;
    MethodInfo _monitorExit;
    MethodInfo _memoryBarrier;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context"></param>
    public CodeEmitterFactory(RuntimeContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public MethodInfo ObjectToStringMethod => _objectToString ??= _context.Types.Object.GetMethod("ToString", BindingFlags.Public | BindingFlags.Instance, null, [], null);

    // read once, because the method is wanted for every checkcast and is usually null, which the field cannot cache
    readonly bool verboseCast = JVM.SafeGetEnvironmentVariable("IKVM_VERBOSE_CAST") != null;

    public MethodInfo VerboseCastFailureMethod => verboseCast ? _verboseCastFailure ??= _context.ByteCodeHelperMethods.VerboseCastFailure : null;

    public MethodInfo MonitorEnterMethod => _monitorEnter ??= _context.Resolver.ResolveCoreType(typeof(System.Threading.Monitor).FullName).AsReflection().GetMethod("Enter", BindingFlags.Public | BindingFlags.Static, null, [_context.Types.Object], null);

    public MethodInfo MonitorExitMethod => _monitorExit ??= _context.Resolver.ResolveCoreType(typeof(System.Threading.Monitor).FullName).AsReflection().GetMethod("Exit", BindingFlags.Public | BindingFlags.Static, null, [_context.Types.Object], null);

    public MethodInfo MemoryBarrierMethod => _memoryBarrier ??= _context.Resolver.ResolveCoreType(typeof(System.Threading.Thread).FullName).GetMethod("MemoryBarrier", []).AsReflection();

    /// <summary>
    /// Creates a new instance.
    /// </summary>
    /// <param name="mb"></param>
    /// <returns></returns>
    public CodeEmitter Create(MethodBuilder mb)
    {
        return new CodeEmitter(_context, mb.GetILGenerator());
    }

#if IMPORTER

    bool? _isNetFramework;

    /// <summary>
    /// Gets whether the code is for .NET Framework, whose JIT compilers have a few peculiarities. An assembly for .NET Standard can be executed
    /// there, too.
    /// </summary>
    public bool IsNetFramework => _isNetFramework ??= _context.Types.Object.Assembly.GetName().Name is "mscorlib" or "netstandard";

#endif

    /// <summary>
    /// Creates a new instance that doesn't buffer the code.
    /// </summary>
    /// <param name="mb"></param>
    /// <param name="isOptimized">Whether the JIT may optimize the code.</param>
    /// <returns></returns>
    public CodeEmitter CreateDirect(MethodBuilder mb, bool isOptimized)
    {
        return new DirectCodeEmitter(_context, mb.GetILGenerator(), isOptimized);
    }

#if IMPORTER == false

    /// <summary>
    /// Creates a new instance.
    /// </summary>
    /// <param name="dm"></param>
    /// <returns></returns>
    public CodeEmitter Create(DynamicMethod dm)
    {
        return new CodeEmitter(_context, dm.GetILGenerator());
    }

#endif

}
