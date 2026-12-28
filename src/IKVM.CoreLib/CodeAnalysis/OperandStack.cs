using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The operand stack of a method at one place in the code, for those who read what the analyzer has found out.
/// </summary>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly struct OperandStack<TJvmType>
    where TJvmType : notnull
{

    readonly ArrayBuilder<OperandStackEntry<TJvmType>> _entries;

    /// <summary>
    /// The number of the topmost value in the list of all values, or 0 if the stack is empty.
    /// </summary>
    readonly int _top;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="entries">The values of the whole method.</param>
    /// <param name="top">The number of the topmost value, or 0 if the stack is empty.</param>
    public OperandStack(ArrayBuilder<OperandStackEntry<TJvmType>> entries, int top)
    {
        _entries = entries;
        _top = top;
    }

    /// <summary>
    /// Gets the number of values on the stack.
    /// </summary>
    public int Count => _entries[_top].Count;

    /// <summary>
    /// Gets the topmost value.
    /// </summary>
    public OperandStackEntry<TJvmType> Top => _entries[_top];

    /// <summary>
    /// Gets a value by how many others are above it. The topmost one has the index 0.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStackEntry<TJvmType> this[int index] => Pop(index).Top;

    /// <summary>
    /// Gets the stack without its topmost values.
    /// </summary>
    /// <param name="count"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> Pop(int count = 1)
    {
        var top = _top;
        for (; count > 0; count--)
            top = _entries[top].Below;

        return new(_entries, top);
    }

    /// <summary>
    /// Gets an enumerator for the values of the stack, beginning with the topmost one.
    /// </summary>
    /// <returns></returns>
    public Enumerator GetEnumerator() => new(this);

    /// <summary>
    /// Goes through the values of an operand stack, beginning with the topmost one.
    /// </summary>
    public struct Enumerator
    {

        readonly ArrayBuilder<OperandStackEntry<TJvmType>> _entries;
        int _next;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="stack"></param>
        public Enumerator(OperandStack<TJvmType> stack)
        {
            _entries = stack._entries;
            _next = stack._top;
        }

        /// <summary>
        /// Gets the value that the enumerator has reached.
        /// </summary>
        public OperandStackEntry<TJvmType> Current { get; private set; }

        /// <summary>
        /// Goes on to the value below. Returns <c>false</c> if there is none.
        /// </summary>
        /// <returns></returns>
        public bool MoveNext()
        {
            if (_next == 0)
                return false;

            Current = _entries[_next];
            _next = Current.Below;
            return true;
        }

    }

}
