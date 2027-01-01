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

/// <summary>
/// Creates the instances of <see cref="CodeEmitter"/> for a <see cref="RuntimeContext"/>, and looks up the methods that an
/// emitter uses by itself, such as <see cref="System.Threading.Monitor.Enter(object)"/>.
/// </summary>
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

    /// <summary>
    /// Gets the method <see cref="object.ToString"/>.
    /// </summary>
    public MethodInfo ObjectToStringMethod => _objectToString ??= _context.Types.Object.GetMethod("ToString", BindingFlags.Public | BindingFlags.Instance, null, [], null);

    /// <summary>
    /// Whether the environment variable IKVM_VERBOSE_CAST is set.
    /// </summary>
    /// <remarks>
    /// Read once, because <see cref="VerboseCastFailureMethod"/> is wanted for every checkcast and is usually <c>null</c>, which
    /// its field cannot cache.
    /// </remarks>
    readonly bool verboseCast = JVM.SafeGetEnvironmentVariable("IKVM_VERBOSE_CAST") != null;

    /// <summary>
    /// Gets the method of the runtime that throws the exception for a failed cast, with a message that tells more than that of
    /// .NET, or <c>null</c> unless the environment variable IKVM_VERBOSE_CAST is set.
    /// </summary>
    public MethodInfo VerboseCastFailureMethod => verboseCast ? _verboseCastFailure ??= _context.ByteCodeHelperMethods.VerboseCastFailure : null;

    /// <summary>
    /// Gets the method <see cref="System.Threading.Monitor.Enter(object)"/>.
    /// </summary>
    public MethodInfo MonitorEnterMethod => _monitorEnter ??= _context.Resolver.ResolveCoreType(typeof(System.Threading.Monitor).FullName).GetMethod("Enter", BindingFlags.Public | BindingFlags.Static, null, [_context.Types.Object], null);

    /// <summary>
    /// Gets the method <see cref="System.Threading.Monitor.Exit(object)"/>.
    /// </summary>
    public MethodInfo MonitorExitMethod => _monitorExit ??= _context.Resolver.ResolveCoreType(typeof(System.Threading.Monitor).FullName).GetMethod("Exit", BindingFlags.Public | BindingFlags.Static, null, [_context.Types.Object], null);

    /// <summary>
    /// Gets the method <see cref="System.Threading.Thread.MemoryBarrier"/>.
    /// </summary>
    public MethodInfo MemoryBarrierMethod => _memoryBarrier ??= _context.Resolver.ResolveCoreType(typeof(System.Threading.Thread).FullName).GetMethod("MemoryBarrier", []);

    /// <summary>
    /// Creates a new instance.
    /// </summary>
    /// <param name="mb"></param>
    /// <returns></returns>
    public CodeEmitter Create(MethodBuilder mb)
    {
        return new CodeEmitter(_context, mb.GetILGenerator(), false, ReflectUtil.GetSyncRoot(mb.Module));
    }

#if IMPORTER == false

    /// <summary>
    /// Creates a new instance.
    /// </summary>
    /// <param name="dm"></param>
    /// <returns></returns>
    public CodeEmitter Create(DynamicMethod dm)
    {
        // a dynamic method isn't part of a module that others write to, so any object does
        return new CodeEmitter(_context, dm.GetILGenerator(), true, dm);
    }

#endif

}
