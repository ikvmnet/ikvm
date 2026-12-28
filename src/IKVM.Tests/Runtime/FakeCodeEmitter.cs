using IKVM.Runtime;

using static IKVM.Tests.Runtime.FakeClrType;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The code emitter of the tests of the compiler: its code refers to .NET types and members that belong to no reflection
/// library, and <see cref="IlasmSink"/> writes it.
/// </summary>
sealed class FakeCodeEmitter : CodeEmitter<FakeClrType, FakeClrField, FakeClrMethod>
{

    static readonly FakeClrType s_void = BuiltIn("System.Void");
    static readonly FakeClrType s_object = BuiltIn("System.Object");
    static readonly FakeClrType s_monitor = Class("System.Threading.Monitor");

    /// <inheritdoc />
    internal override FakeClrType Int64Type { get; } = BuiltIn("System.Int64");

    /// <inheritdoc />
    internal override FakeClrType SingleType { get; } = BuiltIn("System.Single");

    /// <inheritdoc />
    internal override FakeClrType DoubleType { get; } = BuiltIn("System.Double");

    /// <inheritdoc />
    internal override FakeClrMethod ObjectToStringMethod { get; } = FakeClrMethod.Instance(BuiltIn("System.String"), s_object, "ToString");

    /// <inheritdoc />
    internal override FakeClrMethod MonitorEnterMethod { get; } = FakeClrMethod.Static(s_void, s_monitor, "Enter", s_object);

    /// <inheritdoc />
    internal override FakeClrMethod MonitorExitMethod { get; } = FakeClrMethod.Static(s_void, s_monitor, "Exit", s_object);

    /// <inheritdoc />
    internal override FakeClrMethod MemoryBarrierMethod { get; } = FakeClrMethod.Static(s_void, Class("System.Threading.Thread"), "MemoryBarrier");

    /// <inheritdoc />
    public override bool IsSameType(FakeClrType first, FakeClrType second) => first == second;

    /// <inheritdoc />
    /// <remarks>
    /// The sink tells labels apart by their objects, so they need no label of an ILGenerator.
    /// </remarks>
    public override CodeEmitterLabel DefineLabel() => new(default);

}
