using System;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What the verifier has found out about a method whose code is correct, except for the types of its values. <see cref="MethodAnalysis{TJvmType}"/>
/// has those, too.
/// </summary>
/// <remarks>
/// It has no type parameter, so the classes that don't need the types can work with it without having one themselves.
/// </remarks>
class MethodAnalysis : IDisposable
{

    /// <summary>
    /// The merge points of the method. After them there are the objects of former methods, which are used again.
    /// </summary>
    MergePoint?[] _mergePoints = [];
    int _mergePointCount;

    /// <summary>
    /// Gets the method.
    /// </summary>
    public JvmMethod Method { get; private set; } = null!;

    /// <summary>
    /// Gets the instructions. There is no jsr and no ret among those that can be executed: each is a goto now, because every call of a
    /// subroutine has a copy of its own.
    /// </summary>
    public JvmCode Code { get; private set; } = null!;

    /// <summary>
    /// Gets what is known about each instruction, and about the end of the code.
    /// </summary>
    public ArrayBuilder<InstructionState> States { get; } = new();

    /// <summary>
    /// Gets what is known about an instruction.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public ref InstructionState this[int index] => ref States[index];

    /// <summary>
    /// Gets the merge points in the order of the code.
    /// </summary>
    public ReadOnlySpan<MergePoint> MergePoints => _mergePoints.AsSpan(0, _mergePointCount)!;

    /// <summary>
    /// Gets or sets whether the method uses the field $assertionsDisabled, and the class is compiled without assertions, so that parts of the
    /// method are never executed.
    /// </summary>
    public bool UsesAssertionStatus { get; set; }

    /// <summary>
    /// Prepares for another method. What was known about the previous one is discarded.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="code"></param>
    public virtual void Begin(JvmMethod method, JvmCode code)
    {
        Method = method;
        Code = code;
        UsesAssertionStatus = false;

        _mergePointCount = 0;
        States.Clear();
        States.AddDefault(code.Count + 1);     // also for the end of the code
    }

    /// <summary>
    /// Adds a merge point. They have to be added in the order of the code.
    /// </summary>
    /// <param name="index">The index of the instruction.</param>
    /// <param name="isDeclared"></param>
    /// <returns></returns>
    public MergePoint AddMergePoint(int index, bool isDeclared)
    {
        if (_mergePointCount == _mergePoints.Length)
            Array.Resize(ref _mergePoints, Math.Max(_mergePointCount * 2, 8));

        var mergePoint = _mergePoints[_mergePointCount] ??= new();
        mergePoint.Reset(_mergePointCount++, index, isDeclared);
        States[index].MergePoint = mergePoint;
        return mergePoint;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public virtual void Dispose() => States.Dispose();

}
