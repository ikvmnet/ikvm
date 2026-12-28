using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The condition of a branch: the results of a comparison for which it is taken.
/// </summary>
/// <param name="TrueFor">The results for which the condition is true.</param>
/// <param name="Possible">All results that the comparison can have. With them the opposite is known, even if one value is a NaN.</param>
/// <param name="SecondOperand"></param>
readonly record struct BranchCondition(ComparisonResults TrueFor, ComparisonResults Possible, ComparisonOperand SecondOperand = ComparisonOperand.Value)
{

    /// <summary>
    /// Gets the condition that a reference is null.
    /// </summary>
    public static BranchCondition IsNull => new(ComparisonResults.Equal, ComparisonResults.Ordered, ComparisonOperand.Null);

    /// <summary>
    /// Gets the opposite condition.
    /// </summary>
    public BranchCondition Negated => this with { TrueFor = Possible & ~TrueFor };

    #region Java instructions

    /// <summary>
    /// Gets the condition of a conditional branch.
    /// </summary>
    /// <param name="branch"></param>
    /// <returns></returns>
    public static BranchCondition FromBranch(OpCode branch)
    {
        var secondOperand = branch switch
        {
            >= OpCode.Ifeq and <= OpCode.Ifle => ComparisonOperand.Zero,
            OpCode.IfNull or OpCode.IfNonNull => ComparisonOperand.Null,
            _ => ComparisonOperand.Value,
        };

        return new(GetResults(branch), ComparisonResults.Ordered, secondOperand);
    }

    /// <summary>
    /// Gets the condition of a branch that looks at the result of lcmp or of a comparison of floating-point numbers.
    /// </summary>
    /// <param name="comparison"></param>
    /// <param name="branch">One of the branches from ifeq to ifle.</param>
    /// <returns></returns>
    public static BranchCondition FromComparison(OpCode comparison, OpCode branch)
    {
        var results = GetResults(branch);
        if (comparison == OpCode.Lcmp)
            return new(results, ComparisonResults.Ordered);

        // for a NaN, fcmpl and dcmpl push the same as for a lesser value, fcmpg and dcmpg the same as for a greater one
        var resultForNaN = comparison is OpCode.Fcmpl or OpCode.Dcmpl ? ComparisonResults.Less : ComparisonResults.Greater;
        if ((results & resultForNaN) != 0)
            results |= ComparisonResults.Unordered;

        return new(results, ComparisonResults.Any);
    }

    /// <summary>
    /// Gets the results of the comparison for which a branch is taken.
    /// </summary>
    /// <param name="branch"></param>
    /// <returns></returns>
    static ComparisonResults GetResults(OpCode branch) => branch switch
    {
        OpCode.Ifeq or OpCode.IfIcmpeq or OpCode.IfAcmpeq or OpCode.IfNull => ComparisonResults.Equal,
        OpCode.Ifne or OpCode.IfIcmpne or OpCode.IfAcmpne or OpCode.IfNonNull => ComparisonResults.LessOrGreater,
        OpCode.Iflt or OpCode.IfIcmplt => ComparisonResults.Less,
        OpCode.Ifge or OpCode.IfIcmpge => ComparisonResults.Greater | ComparisonResults.Equal,
        OpCode.Ifgt or OpCode.IfIcmpgt => ComparisonResults.Greater,
        OpCode.Ifle or OpCode.IfIcmple => ComparisonResults.Less | ComparisonResults.Equal,
        _ => throw new ArgumentOutOfRangeException(nameof(branch)),
    };

    #endregion

    #region CIL

    /// <summary>
    /// Gets the instruction that pushes the value of the condition, or <c>null</c> if there is none.
    /// </summary>
    public ILOpCode? ComparisonOpCode => TrueFor switch
    {
        ComparisonResults.Equal => ILOpCode.Ceq,
        ComparisonResults.Less => ILOpCode.Clt,
        ComparisonResults.Less | ComparisonResults.Unordered => ILOpCode.Clt_un,
        ComparisonResults.Greater => ILOpCode.Cgt,
        ComparisonResults.Greater | ComparisonResults.Unordered => ILOpCode.Cgt_un,

        // without a sign, everything but zero is greater than zero
        ComparisonResults.LessOrGreater when SecondOperand != ComparisonOperand.Value => ILOpCode.Cgt_un,
        _ => null,
    };

    /// <summary>
    /// Gets the instruction that branches if the condition is true. For floating-point numbers those with .un also branch if one of them is a
    /// NaN, only beq never does and bne.un always.
    /// </summary>
    public ILOpCode BranchOpCode => TrueFor switch
    {
        ComparisonResults.Equal => ILOpCode.Beq,
        ComparisonResults.LessOrGreater or ComparisonResults.LessOrGreater | ComparisonResults.Unordered => ILOpCode.Bne_un,
        ComparisonResults.Less => ILOpCode.Blt,
        ComparisonResults.Less | ComparisonResults.Unordered => ILOpCode.Blt_un,
        ComparisonResults.Less | ComparisonResults.Equal => ILOpCode.Ble,
        ComparisonResults.Less | ComparisonResults.Equal | ComparisonResults.Unordered => ILOpCode.Ble_un,
        ComparisonResults.Greater => ILOpCode.Bgt,
        ComparisonResults.Greater | ComparisonResults.Unordered => ILOpCode.Bgt_un,
        ComparisonResults.Greater | ComparisonResults.Equal => ILOpCode.Bge,
        ComparisonResults.Greater | ComparisonResults.Equal | ComparisonResults.Unordered => ILOpCode.Bge_un,
        _ => throw new InvalidOperationException($"There is no branch for {TrueFor}."),
    };

    #endregion

}
