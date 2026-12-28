using System;

using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Finds the line of the source that an instruction comes from (JVMS 4.7.12).
/// </summary>
/// <remarks>
/// One object finds the lines of one method after the other.
/// </remarks>
sealed class LineNumberLookup : IDisposable
{

    /// <summary>
    /// An entry of the LineNumberTable attribute.
    /// </summary>
    /// <param name="Offset">The bytecode offset at which the code of the line begins.</param>
    /// <param name="Index">
    /// The position in the attribute. Entries with the same offset stay in this order, because the last one of them counts. HotSpot does the same,
    /// except for the instruction at this offset itself, for which it takes the first one.
    /// </param>
    /// <param name="Line"></param>
    readonly record struct Entry(int Offset, int Index, int Line) : IComparable<Entry>
    {

        /// <inheritdoc />
        public int CompareTo(Entry other) => Offset != other.Offset ? Offset.CompareTo(other.Offset) : Index.CompareTo(other.Index);

    }

    readonly ArrayBuilder<Entry> _entries = new();

    /// <summary>
    /// The bytecode offset at which the current line begins.
    /// </summary>
    int _startOffset;

    /// <summary>
    /// Gets the current line, or -1 if it is unknown.
    /// </summary>
    public int Line { get; private set; } = -1;

    /// <summary>
    /// Gets the bytecode offset at which the current line ends.
    /// </summary>
    public int EndOffset { get; private set; }

    /// <summary>
    /// Prepares for another method. No line is known before the first call of <see cref="MoveTo"/>.
    /// </summary>
    /// <param name="table"></param>
    public void Begin(LineNumberTable table)
    {
        _entries.Clear();
        var isSorted = true;
        foreach (var entry in table)
        {
            isSorted &= _entries.Count == 0 || _entries[_entries.Count - 1].Offset <= entry.StartPc;
            _entries.Add(new(entry.StartPc, _entries.Count, entry.LineNumber));
        }

        // the class file may contain them in any order
        if (!isSorted)
            _entries.Sort();

        (_startOffset, Line) = (0, -1);
        EndOffset = _entries.Count == 0 ? int.MaxValue : 0;
    }

    /// <summary>
    /// Goes to an instruction.
    /// </summary>
    /// <param name="offset">Its bytecode offset.</param>
    /// <returns>Whether another entry of the table covers it than the one before.</returns>
    public bool MoveTo(int offset)
    {
        if (offset >= _startOffset && offset < EndOffset)
            return false;

        // the first entry after the instruction
        int low = 0, high = _entries.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_entries[middle].Offset <= offset)
                low = middle + 1;
            else
                high = middle;
        }

        (_startOffset, Line) = low == 0 ? (0, -1) : (_entries[low - 1].Offset, _entries[low - 1].Line);
        EndOffset = low == _entries.Count ? int.MaxValue : _entries[low].Offset;
        return true;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose() => _entries.Dispose();

}
