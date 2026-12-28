using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The constant pool of a class file (JVMS 4.4), as far as its content is known without resolving anything.
/// </summary>
interface IJvmConstantPool
{

    /// <summary>
    /// Gets the kind of a constant, or <see cref="ConstantKind.Unknown"/> if there is none with this index or if it is one that no
    /// instruction can refer to.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    ConstantKind GetKind(int index);

    /// <summary>
    /// Gets the value of an int constant, or the bits of a float constant.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    int GetInt32Bits(int index);

    /// <summary>
    /// Gets the value of a long constant, or the bits of a double constant.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    long GetInt64Bits(int index);

    /// <summary>
    /// Gets the name of a class, field, method or call site. A class has the name that the class file contains, so the name of an array
    /// class starts with one bracket for each dimension. The name of a field or method doesn't include the class or the descriptor.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    string GetName(int index);

}
