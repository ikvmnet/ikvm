using System;
using System.Diagnostics;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The operand stack of a method at one place in the code. It never changes: pushing a value gives a new stack. So the stack before every
/// instruction can still be looked at when the whole method has been verified.
/// </summary>
/// <remarks>
/// A stack is a linked list whose first node is the topmost value, so that stacks share the values that they have in common. All nodes of
/// a method are in one array, and a link is an index in it.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly struct OperandStack<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// A value and the stack below it.
    /// </summary>
    /// <param name="Entry"></param>
    /// <param name="Next">The index of the node of the value below, or 0 if there is none.</param>
    /// <param name="Count">The number of values from this one down.</param>
    /// <param name="Depth">What these values add to the depth of the stack.</param>
    internal readonly record struct Node(OperandStackEntry<TJvmType> Entry, int Next, ushort Count, ushort Depth);

    readonly ArrayBuilder<Node> _nodes;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="nodes"></param>
    /// <param name="topNode"></param>
    internal OperandStack(ArrayBuilder<Node> nodes, int topNode)
    {
        _nodes = nodes;
        TopNode = topNode;
    }

    /// <summary>
    /// Creates an empty stack. All stacks that are made from it use the given memory, whose former content is lost.
    /// </summary>
    /// <param name="nodes"></param>
    /// <returns></returns>
    internal static OperandStack<TJvmType> CreateEmpty(ArrayBuilder<Node> nodes)
    {
        nodes.Clear();
        nodes.Add(default);     // the end of all lists
        return new(nodes, 0);
    }

    /// <summary>
    /// Gets the index of the node of the topmost value, or 0 if the stack is empty.
    /// </summary>
    internal int TopNode { get; }

    /// <summary>
    /// Gets the number of values on the stack.
    /// </summary>
    public int Count => _nodes[TopNode].Count;

    /// <summary>
    /// Gets the depth of the stack as the JVM specification counts it, to which a long or a double contributes two units (JVMS 2.6.2).
    /// </summary>
    public int Depth => _nodes[TopNode].Depth;

    /// <summary>
    /// Gets the topmost value.
    /// </summary>
    public OperandStackEntry<TJvmType> Top => _nodes[TopNode].Entry;

    /// <summary>
    /// Gets a value by how many others are above it. The topmost one has the index 0.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStackEntry<TJvmType> this[int index] => Pop(index).Top;

    /// <summary>
    /// Gets the stack with another value on top.
    /// </summary>
    /// <param name="entry"></param>
    /// <param name="size">What the value adds to the depth of the stack.</param>
    /// <returns></returns>
    public OperandStack<TJvmType> Push(in OperandStackEntry<TJvmType> entry, int size)
    {
        ref readonly var below = ref _nodes[TopNode];
        _nodes.Add(new(entry, TopNode, (ushort)(below.Count + 1), (ushort)(below.Depth + size)));
        return new(_nodes, _nodes.Count - 1);
    }

    /// <summary>
    /// Gets the stack without its topmost values.
    /// </summary>
    /// <param name="count"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> Pop(int count = 1)
    {
        Debug.Assert(count <= Count);

        var node = TopNode;
        for (; count > 0; count--)
            node = _nodes[node].Next;

        return new(_nodes, node);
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

        readonly ArrayBuilder<Node> _nodes;
        int _next;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="stack"></param>
        public Enumerator(OperandStack<TJvmType> stack)
        {
            _nodes = stack._nodes;
            _next = stack.TopNode;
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

            ref readonly var node = ref _nodes[_next];
            Current = node.Entry;
            _next = node.Next;
            return true;
        }

    }

}
