using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The indexes of the instructions that an instruction can branch to.
/// </summary>
readonly ref struct BranchTargets
{

    readonly ReadOnlySpan<JvmSwitchCase> _switchTargets;
    readonly int _branchTarget;

    /// <summary>
    /// Initializes a new instance for a branch with one target.
    /// </summary>
    /// <param name="branchTarget"></param>
    public BranchTargets(int branchTarget)
    {
        _branchTarget = branchTarget;
        Count = 1;
    }

    /// <summary>
    /// Initializes a new instance for a switch.
    /// </summary>
    /// <param name="switchTargets"></param>
    public BranchTargets(ReadOnlySpan<JvmSwitchCase> switchTargets)
    {
        _switchTargets = switchTargets;
        Count = switchTargets.Length;
    }

    /// <summary>
    /// Gets the number of targets. A switch can have the same target several times.
    /// </summary>
    public int Count { get; }

    /// <summary>
    /// Gets a target.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public int this[int index] => _switchTargets.IsEmpty ? _branchTarget : _switchTargets[index].Target;

    /// <summary>
    /// Gets an enumerator for the targets.
    /// </summary>
    /// <returns></returns>
    public Enumerator GetEnumerator() => new(this);

    /// <summary>
    /// Goes through the targets of an instruction.
    /// </summary>
    public ref struct Enumerator
    {

        readonly BranchTargets _targets;
        int _index;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="targets"></param>
        public Enumerator(BranchTargets targets)
        {
            _targets = targets;
            _index = -1;
        }

        /// <summary>
        /// Gets the target that the enumerator has reached.
        /// </summary>
        public readonly int Current => _targets[_index];

        /// <summary>
        /// Goes on to the next target. Returns <c>false</c> if there is none.
        /// </summary>
        /// <returns></returns>
        public bool MoveNext() => ++_index < _targets.Count;

    }

}
