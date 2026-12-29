using System.Linq;

using FluentAssertions;

using IKVM.CoreLib.Collections;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Collections;

/// <summary>
/// How an <see cref="ArrayBuilder{T}"/> treats its elements when it gets a larger array, and when it is used again.
/// </summary>
[TestClass]
public class ArrayBuilderTests
{

    /// <summary>
    /// More elements than the first array of a list has room for.
    /// </summary>
    const int ManyElements = 1000;

    /// <summary>
    /// The elements stay the same when the list gets a larger array.
    /// </summary>
    [TestMethod]
    public void GrowingKeepsElements()
    {
        var list = new ArrayBuilder<int>();
        for (var i = 0; i < ManyElements; i++)
            list.Add(i);

        list.ToArray().Should().Equal(Enumerable.Range(0, ManyElements));
    }

    /// <summary>
    /// An element of the list can be added to it again, even when the list needs a larger array for that.
    /// </summary>
    [TestMethod]
    public void AddOwnElement()
    {
        var list = new ArrayBuilder<int>();
        list.Add(5);
        while (list.Count < ManyElements)
            list.Add(list[list.Count - 1]);

        list.ToArray().Should().Equal(Enumerable.Repeat(5, ManyElements));
    }

    /// <summary>
    /// Making room for more elements doesn't change those that are there.
    /// </summary>
    [TestMethod]
    public void EnsureCapacityKeepsElements()
    {
        var list = new ArrayBuilder<int>();
        list.Add(1);
        list.Add(2);
        list.EnsureCapacity(ManyElements);
        list.Add(3);

        list.ToArray().Should().Equal(1, 2, 3);
    }

    /// <summary>
    /// A list that has been cleared still has its array with the old elements in it. They must not show up among the new ones.
    /// </summary>
    [TestMethod]
    public void AddDefaultAfterClear()
    {
        var list = new ArrayBuilder<int>();
        list.AddDefault(3).Fill(7);
        list.Clear();

        list.AddDefault(2).ToArray().Should().Equal(0, 0);
        list.Count.Should().Be(2);
    }

}
