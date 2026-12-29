using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace IKVM.CoreLib.Collections;

/// <summary>
/// A list that gives access to its elements by reference and as spans.
/// </summary>
/// <remarks>
/// A <see cref="List{T}"/> can do neither on .NET Framework. Clearing the list keeps the array, so that one instance can be used again and again.
/// </remarks>
/// <typeparam name="T"></typeparam>
sealed class ArrayBuilder<T>
{

    /// <summary>
    /// The size of the smallest array. It is enough for many lists, so that they needn't grow.
    /// </summary>
    const int MinCapacity = 16;

    T[] _items = [];
    int _count;

    /// <summary>
    /// Gets the number of elements.
    /// </summary>
    public int Count => _count;

    /// <summary>
    /// Gets a reference to an element.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public ref T this[int index]
    {
        get
        {
            Debug.Assert((uint)index < (uint)_count);
            return ref _items[index];
        }
    }

    /// <summary>
    /// Makes sure that the array has room for a number of elements. A new array is at least twice as large as the one before, so that a list
    /// which grows again and again isn't copied each time.
    /// </summary>
    /// <param name="capacity">The number of all elements, with those that the list already has.</param>
    public void EnsureCapacity(int capacity)
    {
        if (capacity > _items.Length)
            Array.Resize(ref _items, Math.Max(Math.Max(_items.Length * 2, capacity), MinCapacity));
    }

    /// <summary>
    /// Appends an element.
    /// </summary>
    /// <param name="item"></param>
    public void Add(in T item)
    {
        if (_count == _items.Length)
            EnsureCapacity(_count + 1);

        _items[_count++] = item;
    }

    /// <summary>
    /// Appends a number of elements with their default value, and gets them.
    /// </summary>
    /// <param name="count"></param>
    /// <returns></returns>
    public Span<T> AddDefault(int count)
    {
        EnsureCapacity(_count + count);
        var added = new Span<T>(_items, _count, count);
        added.Clear();
        _count += count;
        return added;
    }

    /// <summary>
    /// Gets all elements.
    /// </summary>
    /// <returns></returns>
    public Span<T> AsSpan() => new(_items, 0, _count);

    /// <summary>
    /// Gets a range of elements.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="length"></param>
    /// <returns></returns>
    public Span<T> AsSpan(int start, int length)
    {
        Debug.Assert(start + length <= _count);
        return new(_items, start, length);
    }

    /// <summary>
    /// Gets a copy of all elements, in an array that has just the right size.
    /// </summary>
    /// <returns></returns>
    public T[] ToArray() => AsSpan().ToArray();

    /// <summary>
    /// Sorts the elements in the order that their type defines.
    /// </summary>
    public void Sort() => Array.Sort(_items, 0, _count);

    /// <summary>
    /// Removes a number of elements from the end.
    /// </summary>
    /// <param name="count"></param>
    public void RemoveLast(int count) => _count -= count;

    /// <summary>
    /// Removes all elements.
    /// </summary>
    public void Clear() => _count = 0;

}
