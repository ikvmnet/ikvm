using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Lists the instructions of a method in the words of ILASM.
/// </summary>
/// <typeparam name="TLabel">The label of a place in the code.</typeparam>
sealed class CilListing<TLabel>
    where TLabel : notnull
{

    /// <summary>
    /// A line of the listing.
    /// </summary>
    /// <param name="Text">The instruction without its targets, or an empty text for a label.</param>
    /// <param name="Labels">The targets, or the label.</param>
    readonly record struct Line(string Text, TLabel[] Labels);

    readonly List<Line> _lines = [];

    /// <summary>
    /// Adds a line that is no instruction.
    /// </summary>
    /// <param name="text"></param>
    public void Add(string text) => _lines.Add(new(text, []));

    /// <summary>
    /// Adds an instruction.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="operand"></param>
    public void Add(ILOpCode opCode, string? operand = null) => Add(operand == null ? GetName(opCode) : $"{GetName(opCode)} {operand}");

    /// <summary>
    /// Adds a branch or a switch.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="targets"></param>
    public void Add(ILOpCode opCode, TLabel[] targets) => _lines.Add(new(GetName(opCode), targets));

    /// <summary>
    /// Adds a label before the next instruction.
    /// </summary>
    /// <param name="label"></param>
    public void AddLabel(TLabel label) => _lines.Add(new("", [label]));

    /// <summary>
    /// Gets the name of an instruction.
    /// </summary>
    /// <param name="opCode"></param>
    /// <returns></returns>
    static string GetName(ILOpCode opCode) => opCode.ToString().ToLowerInvariant().Replace('_', '.');

    /// <summary>
    /// Gets the lines. A label that nothing branches to is left out, and the others are numbered in the order in which they appear.
    /// </summary>
    /// <returns></returns>
    public string[] ToArray()
    {
        var used = new HashSet<TLabel>(_lines.Where(i => i.Text != "").SelectMany(i => i.Labels));
        var numbers = new Dictionary<TLabel, int>();
        return _lines.Where(i => i.Text != "" || used.Contains(i.Labels[0])).Select(i => i.Text switch
        {
            "" => getName(i.Labels[0]) + ":",
            "switch" => $"switch ({string.Join(", ", i.Labels.Select(getName))})",
            _ when i.Labels.Length > 0 => i.Text + " " + getName(i.Labels[0]),
            _ => i.Text,
        }).ToArray();

        string getName(TLabel label)
        {
            if (!numbers.TryGetValue(label, out var number))
                numbers[label] = number = numbers.Count;

            return "L" + number;
        }
    }

}
