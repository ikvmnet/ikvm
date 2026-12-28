using IKVM.ByteCode;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Stands for a class file that doesn't exist.
/// </summary>
/// <param name="Version"></param>
/// <param name="Constants">Its constants. The one with index 1 is the first.</param>
readonly record struct FakeClass(ClassFormatVersion Version, params FakeConstant[] Constants);
