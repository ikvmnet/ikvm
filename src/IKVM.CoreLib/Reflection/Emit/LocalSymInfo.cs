using System.Collections.Generic;
using System.Diagnostics.SymbolStore;

namespace IKVM.Reflection.Emit
{

    /// <summary>
    /// Tracks the debugging information of the local variables within one lexical scope of a method body, and emits it
    /// to a symbol writer.
    /// </summary>
    sealed class LocalSymInfo
    {

        /// <summary>
        /// The local variables recorded so far.
        /// </summary>
        /// <remarks>
        /// They are kept until the module is written. Nearly every scope that declares a local declares exactly one, so
        /// the list starts with room for one.
        /// </remarks>
        readonly List<(string Name, int Slot, int StartOffset, int EndOffset)> _locals = new(1);

        /// <summary>
        /// Records the debugging information of a local variable.
        /// </summary>
        /// <param name="name">The name of the local variable.</param>
        /// <param name="slot">The index of the local variable in the method's local variable signature.</param>
        /// <param name="startOffset">The IL offset at which the variable's scope begins.</param>
        /// <param name="endOffset">The IL offset at which the variable's scope ends.</param>
        internal void AddLocalSymInfo(string name, int slot, int startOffset, int endOffset) => _locals.Add((name, slot, startOffset, endOffset));

        /// <summary>
        /// Writes the recorded local variables to the symbol writer. No signatures are recorded, so the writer gets an
        /// empty one for each local; the Portable PDB writer ignores them.
        /// </summary>
        /// <param name="symWriter">The symbol writer to write to.</param>
        internal void EmitLocalSymInfo(ISymbolWriter symWriter)
        {
            foreach (var (name, slot, startOffset, endOffset) in _locals)
                symWriter.DefineLocalVariable(name, System.Reflection.FieldAttributes.PrivateScope, [], SymAddressKind.ILOffset, slot, 0, 0, startOffset, endOffset);
        }

    }

}
