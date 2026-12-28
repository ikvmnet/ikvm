using System;
using System.Buffers;
using System.Diagnostics;

namespace IKVM.CoreLib.Collections;

/// <summary>
/// A list that gives access to its elements by reference and as spans. Its array comes from the shared <see cref="ArrayPool{T}"/>.
/// </summary>
/// <remarks>
/// Clearing the list keeps the array, so that one instance can be used again and again. <see cref="Dispose"/> gives the array back, and
/// clears it before, so that the pool doesn't keep anything alive that the elements refer to. Without it the garbage collector frees the
/// array like any other.
/// </remarks>
/// <typeparam name="T"></typeparam>
sealed class ArrayBuilder<T> : IDisposable
{

    /// <summary>
    /// The smallest array that the pool is asked for. It is enough for most lists, so that they needn't grow.
    /// </summary>
    const int MinCapacity = 256;

    T[] _items = [];
    int _count;

    /// <summary>
    /// The highest number of elements since the array has come from the pool. Behind them the array doesn't have to be cleared.
    /// </summary>
    int _usedCount;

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
    /// Appends an element.
    /// </summary>
    /// <param name="item"></param>
    public void Add(in T item)
    {
        if (_count == _items.Length)
        {
            // the element may be one of this list, whose array goes back to the pool
            var copy = item;
            SetCapacity(_count + 1);
            _items[_count++] = copy;
            return;
        }

        _items[_count++] = item;
    }

    /// <summary>
    /// Appends a number of elements with their default value, and gets them.
    /// </summary>
    /// <param name="count"></param>
    /// <returns></returns>
    public Span<T> AddDefault(int count)
    {
        if (_count + count > _items.Length)
            SetCapacity(_count + count);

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
    public void RemoveLast(int count)
    {
        _usedCount = Math.Max(_usedCount, _count);
        _count -= count;
    }

    /// <summary>
    /// Removes all elements.
    /// </summary>
    public void Clear() => RemoveLast(_count);

    /// <summary>
    /// Removes all elements and gives the array back to the pool. The list can still be used afterwards.
    /// </summary>
    public void Dispose()
    {
        Clear();
        Return(_items, _usedCount);
        (_items, _usedCount) = ([], 0);
    }

    /// <summary>
    /// Replaces the array with a larger one.
    /// </summary>
    /// <param name="count">The number of elements that must fit in.</param>
    void SetCapacity(int count)
    {
        var items = ArrayPool<T>.Shared.Rent(Math.Max(Math.Max(_items.Length * 2, count), MinCapacity));
        Array.Copy(_items, items, _count);
        Return(_items, Math.Max(_usedCount, _count));
        (_items, _usedCount) = (items, _count);
    }

    /// <summary>
    /// Gives an array back to the pool.
    /// </summary>
    /// <param name="items"></param>
    /// <param name="usedCount">The number of elements that may have to be cleared.</param>
    static void Return(T[] items, int usedCount)
    {
        if (items.Length == 0)
            return;

        Array.Clear(items, 0, usedCount);
        ArrayPool<T>.Shared.Return(items);
    }

}
