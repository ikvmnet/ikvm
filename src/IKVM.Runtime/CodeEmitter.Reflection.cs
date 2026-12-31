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
using System.Collections.Generic;
using System.Diagnostics.SymbolStore;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// The code emitter of the runtime and the importer: its code refers to the types and members of their reflection library,
/// and is written to an <see cref="ILGenerator"/>.
/// </summary>
sealed class CodeEmitter : CodeEmitter<Type, FieldInfo, MethodBase>
{

    readonly RuntimeContext _context;
    readonly ILGenerator _il;

    /// <summary>
    /// The module that the method belongs to, or <c>null</c> for a dynamic method.
    /// </summary>
    readonly Module _module;

    ISymbolDocumentWriter _symbols;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context">The context of the runtime or the importer.</param>
    /// <param name="il">The generator that <see cref="DoEmit()"/> writes to.</param>
    /// <param name="module">The module that the method belongs to, or <c>null</c> for a dynamic method.</param>
    public CodeEmitter(RuntimeContext context, ILGenerator il, Module module)
    {
        _context = context;
        _il = il;
        _module = module;
    }

    /// <summary>
    /// Gets whether the code belongs to a dynamic method instead of a method in a module.
    /// </summary>
    public bool IsDynamicMethod => _module == null;

    /// <summary>
    /// Gets the <see cref="RuntimeContext"/> that hosts this code emitter.
    /// </summary>
    public RuntimeContext Context => _context;

    /// <inheritdoc />
    internal override Type Int64Type => _context.Types.Int64;

    /// <inheritdoc />
    internal override Type SingleType => _context.Types.Single;

    /// <inheritdoc />
    internal override Type DoubleType => _context.Types.Double;

    /// <inheritdoc />
    internal override MethodBase ObjectToStringMethod => _context.CodeEmitterFactory.ObjectToStringMethod;

    /// <inheritdoc />
    internal override MethodBase MonitorEnterMethod => _context.CodeEmitterFactory.MonitorEnterMethod;

    /// <inheritdoc />
    internal override MethodBase MonitorExitMethod => _context.CodeEmitterFactory.MonitorExitMethod;

    /// <inheritdoc />
    internal override MethodBase MemoryBarrierMethod => _context.CodeEmitterFactory.MemoryBarrierMethod;

    /// <inheritdoc />
    /// <remarks>
    /// This is the operator of the library, not <see cref="object.Equals(object)"/>, for which a type builder of
    /// System.Reflection is also equal to the type it created.
    /// </remarks>
    internal override bool IsSameType(Type a, Type b) => a == b;

    /// <inheritdoc />
    internal override CodeEmitterLabel DefineLabel() => new(_il.DefineLabel());

    /// <summary>
    /// Optimizes the buffered instructions and writes them to this emitter's <see cref="ILGenerator"/>.
    /// </summary>
    internal void DoEmit()
    {
        Optimize();

        // a dynamic method isn't part of a module that others write to
        if (_module == null)
        {
            Write();
            return;
        }

#if !IMPORTER
        if (GetLocks() is { } locks)
        {
            ModuleLock.Hold(locks, Write);
            return;
        }
#endif

        // the members that the code refers to are added to the module, for some of them without a lock of .NET
        lock (ReflectUtil.GetSyncRoot(_module))
            Write();
    }

    /// <summary>
    /// Writes the optimized instructions to this emitter's <see cref="ILGenerator"/>. The caller holds the locks that are needed for that.
    /// </summary>
    void Write()
    {
        var sink = new ILGeneratorSink(_il, _symbols);
        Replay(ref sink);
    }

#if !IMPORTER

    /// <summary>
    /// Gets the locks that are needed to write the code if it refers to members in other dynamic modules. The classes of other class loaders can be there.
    /// </summary>
    /// <returns>The locks, or <c>null</c> if the lock of the method's own module is enough.</returns>
    List<object> GetLocks()
    {
        List<object> locks = null;
        for (int i = 0; i < InstructionCount; i++)
            if (GetMember(i) is MemberInfo member)
                ModuleLock.Add(ref locks, _module, member);

        return locks;
    }

#endif

    /// <summary>
    /// Sets the source file of the code, so that the debugging symbols say which line each instruction comes from.
    /// </summary>
    /// <remarks>
    /// Does nothing in the runtime on .NET, where a dynamic module can't have such symbols.
    /// </remarks>
    /// <param name="module">The module that the method is in.</param>
    /// <param name="url">The path of the source file.</param>
    /// <param name="language">The GUID of the language.</param>
    /// <param name="languageVendor">The GUID of the language's vendor.</param>
    /// <param name="documentType">The GUID of the kind of document.</param>
    internal void DefineSymbolDocument(ModuleBuilder module, string url, Guid language, Guid languageVendor, Guid documentType)
    {
#if NETFRAMEWORK || IMPORTER
        _symbols = module.DefineDocument(url, language, languageVendor, documentType);
#endif
    }

    /// <inheritdoc />
    internal override void SetLineNumber(ushort line)
    {
#if NETFRAMEWORK || IMPORTER
        if (_symbols != null)
            MarkSequencePoint(line);
#endif

        base.SetLineNumber(line);
    }

#if IMPORTER

    /// <summary>
    /// Adds the line numbers of the code to the method as an attribute, from which stack traces get them. A method without
    /// line numbers gets none.
    /// </summary>
    /// <param name="mb">The method.</param>
    internal void EmitLineNumberTable(MethodBuilder mb)
    {
        if (LineNumbers != null)
            _context.AttributeHelper.SetLineNumberTable(mb, LineNumbers);
    }

#endif

    /// <summary>
    /// Emits code that throws a new exception.
    /// </summary>
    /// <param name="excType">The .NET type of the exception, which has a constructor without parameters.</param>
    internal void ThrowException(Type excType)
    {
        Emit(OpCodes.Newobj, excType.GetConstructor(Type.EmptyTypes));
        Emit(OpCodes.Throw);
    }

    /// <inheritdoc />
    internal override void EmitCastclass(Type type)
    {
        // the method is null unless IKVM_VERBOSE_CAST is set
        var verboseCastFailure = _context.CodeEmitterFactory.VerboseCastFailureMethod;
        if (verboseCastFailure == null)
        {
            base.EmitCastclass(type);
            return;
        }

        var lb = DeclareLocal(_context.Types.Object);
        Emit(OpCodes.Stloc, lb);
        Emit(OpCodes.Ldloc, lb);
        Emit(OpCodes.Isinst, type);
        Emit(OpCodes.Dup);
        var ok = DefineLabel();
        EmitBrtrue(ok);
        Emit(OpCodes.Ldloc, lb);
        EmitBrfalse(ok);    // handle null
        Emit(OpCodes.Ldtoken, type);
        Emit(OpCodes.Ldloc, lb);
        Emit(OpCodes.Call, verboseCastFailure);
        MarkLabel(ok);
    }

}
