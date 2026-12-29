using IKVM.ByteCode;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// A constant of a <see cref="FakeClass"/>.
/// </summary>
/// <param name="Kind"></param>
/// <param name="Name">The name of the class, field, method or call site that it stands for.</param>
/// <param name="Bits">The bits of a number.</param>
/// <param name="Descriptor">The descriptor of a dynamic constant.</param>
readonly record struct FakeConstant(ConstantKind Kind, string Name = "", long Bits = 0, string Descriptor = "");
