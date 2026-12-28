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
/// <remarks>
/// It buffers the code until <see cref="DoEmit()"/>, except for a <see cref="DirectCodeEmitter"/>.
/// </remarks>
class CodeEmitter : CodeEmitter<Type, FieldInfo, MethodBase>
{

    readonly RuntimeContext _context;
    readonly ILGenerator _il;
    ISymbolDocumentWriter _symbols;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="il">The generator that <see cref="DoEmit()"/> writes to.</param>
    /// <param name="buffers">Whether the code is buffered until then.</param>
    public CodeEmitter(RuntimeContext context, ILGenerator il, bool buffers = true) :
        base(buffers)
    {
        _context = context;
        _il = il;
    }

    /// <summary>
    /// Gets the <see cref="RuntimeContext"/> that hosts this code emitter.
    /// </summary>
    public RuntimeContext Context => _context;

    /// <summary>
    /// Gets the document that sequence points refer to, or <c>null</c> if there are no debugging symbols.
    /// </summary>
    protected ISymbolDocumentWriter Symbols => _symbols;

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
    public override bool IsSameType(Type first, Type second) => first == second;

    /// <inheritdoc />
    public override CodeEmitterLabel DefineLabel() => new(_il.DefineLabel());

    /// <summary>
    /// Optimizes the buffered instructions and writes them to this emitter's <see cref="ILGenerator"/>.
    /// </summary>
    internal virtual void DoEmit()
    {
        var sink = new ILGeneratorSink(_il, _symbols);
        DoEmit(ref sink);
    }

    internal void DefineSymbolDocument(ModuleBuilder module, string url, Guid language, Guid languageVendor, Guid documentType)
    {
#if NETFRAMEWORK || IMPORTER
        _symbols = module.DefineDocument(url, language, languageVendor, documentType);
#endif
    }

    /// <inheritdoc />
    public override void SetLineNumber(int line)
    {
#if NETFRAMEWORK || IMPORTER
        if (_symbols != null)
            MarkSequencePoint(line);
#endif

        base.SetLineNumber(line);
    }

#if IMPORTER

    internal void EmitLineNumberTable(MethodBuilder mb)
    {
        if (LineNumbers != null)
            _context.AttributeHelper.SetLineNumberTable(mb, LineNumbers);
    }

#endif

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
