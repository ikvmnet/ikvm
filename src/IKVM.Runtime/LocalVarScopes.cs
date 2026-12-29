using System;
using System.Collections.Generic;
using System.Linq;

namespace IKVM.Runtime;

/// <summary>
/// Opens and closes the scopes that give the locals of a method their names in the debugging symbols, while the code of the
/// method is emitted.
/// </summary>
/// <remarks>
/// Scopes have to be nested, but the ranges of two variables can overlap without one containing the other. When a range ends
/// before those of the scopes nested in it, all of these scopes are closed, and the variables that are still in scope get
/// new ones. So a variable can have several scopes, which together cover exactly its range.
///
/// The code need not be emitted in the order of the instructions: the handler of a fault block is emitted at the end of the
/// block, and again for every other block that it handles.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
sealed class LocalVarScopes<TJvmType, TClrType, TClrField, TClrMethod>
    where TJvmType : class
    where TClrType : notnull
    where TClrField : class
    where TClrMethod : class
{

    readonly CodeEmitter<TClrType, TClrField, TClrMethod> ilGenerator;

    /// <summary>
    /// The ranges of the variables, beginning with the one that ends last, because scopes that are opened together are
    /// nested in this order.
    /// </summary>
    readonly LocalVarRange<TJvmType>[] ranges;

    readonly bool[] isOpen;
    readonly Stack<int> open = new();

    /// <summary>
    /// The first of the instructions, around the one entered last, that have the same variables in scope.
    /// </summary>
    int startIndex;

    /// <summary>
    /// The instruction after the last one of them. Both fields are zero before the first instruction is entered and after
    /// <see cref="Leave"/> has closed scopes, so that <see cref="Enter"/> looks up the variables in scope again.
    /// </summary>
    int endIndex;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="ilGenerator">The emitter that the code of the method is emitted to.</param>
    /// <param name="ranges">The ranges of the variables that have a local.</param>
    internal LocalVarScopes(CodeEmitter<TClrType, TClrField, TClrMethod> ilGenerator, IEnumerable<LocalVarRange<TJvmType>> ranges)
    {
        this.ilGenerator = ilGenerator;
        this.ranges = ranges.OrderByDescending(i => i.EndIndex).ToArray();
        isOpen = new bool[this.ranges.Length];
    }

    /// <summary>
    /// Opens a scope for every variable that is in scope at the instruction, and closes all others. Called before the code of
    /// the instruction is emitted.
    /// </summary>
    internal void Enter(int index)
    {
        if (startIndex <= index && index < endIndex)
            return;

        Leave(index);

        startIndex = 0;
        endIndex = int.MaxValue;
        for (int i = 0; i < ranges.Length; i++)
        {
            var range = ranges[i];
            if (range.Contains(index))
            {
                startIndex = Math.Max(startIndex, range.StartIndex);
                endIndex = Math.Min(endIndex, range.EndIndex);

                if (isOpen[i] == false)
                {
                    ilGenerator.BeginScope();
                    isOpen[i] = true;
                    open.Push(i);
                }
            }
            else if (range.StartIndex > index)
            {
                endIndex = Math.Min(endIndex, range.StartIndex);
            }
            else
            {
                startIndex = Math.Max(startIndex, range.EndIndex);
            }
        }
    }

    /// <summary>
    /// Closes the scopes of the variables that are not in scope at the instruction, but opens none. Called before code is
    /// emitted that belongs to no instruction, between the one emitted last and the given one.
    /// </summary>
    internal void Leave(int index)
    {
        if (startIndex <= index && index < endIndex)
            return;

        // a scope that is closed takes the scopes nested in it along
        var depth = 0;
        var count = 0;
        foreach (var i in open)
        {
            depth++;
            if (ranges[i].Contains(index) == false)
                count = depth;
        }

        if (count == 0)
            return;

        for (; count > 0; count--)
        {
            var i = open.Pop();
            isOpen[i] = false;

            // named only now, because the first instruction that uses the local declares it; it can still be undeclared if
            // the instruction that stores the variable is emitted later: if the code jumps back from it to the variable's
            // scope, or if the scope is in the handler of a fault block, which is emitted at the end of every block that it
            // handles
            if (ranges[i].Local.builder != null)
                ilGenerator.SetLocalSymInfo(ranges[i].Local.builder, ranges[i].Name);

            ilGenerator.EndScope();
        }

        // some of the variables may still be in scope
        startIndex = endIndex = 0;
    }

    /// <summary>
    /// Closes all scopes, after the code of the last instruction is emitted.
    /// </summary>
    internal void Close() => Leave(int.MaxValue);

}
