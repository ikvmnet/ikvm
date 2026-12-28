using System;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Linking;

partial class ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> : IJvmConstantPool
{

    /// <summary>
    /// Gets a constant, or <c>null</c> if there is none with this index. The code of a method can contain any number.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    ConstantPoolItem<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>? FindConstant(int index) => index < _constants.SlotCount ? _constants[new ConstantHandle(ConstantKind.Unknown, (ushort)index)] : null;

    /// <inheritdoc />
    ConstantKind IJvmConstantPool.GetKind(int index) => FindConstant(index) switch
    {
        null or ConstantPoolItemUtf8<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> or ConstantPoolItemNameAndType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> => ConstantKind.Unknown,
        ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> => ConstantKind.Fieldref,
        ConstantPoolItemMethodref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> => ConstantKind.Methodref,
        ConstantPoolItemInterfaceMethodref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> => ConstantKind.InterfaceMethodref,
        ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> => ConstantKind.InvokeDynamic,
        { } constant => constant.ConstantType switch
        {
            ConstantType.Integer => ConstantKind.Integer,
            ConstantType.Float => ConstantKind.Float,
            ConstantType.Long => ConstantKind.Long,
            ConstantType.Double => ConstantKind.Double,
            ConstantType.Class => ConstantKind.Class,
            ConstantType.MethodType => ConstantKind.MethodType,
            ConstantType.MethodHandle => ConstantKind.MethodHandle,

            // or the object that Unsafe.defineAnonymousClass has put in the place of a string
            _ => ConstantKind.String,
        },
    };

    /// <inheritdoc />
    int IJvmConstantPool.GetInt32Bits(int index) => FindConstant(index) switch
    {
        ConstantPoolItemInteger<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Value,
        ConstantPoolItemFloat<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => BitConverter.ToInt32(BitConverter.GetBytes(constant.Value), 0),
        _ => throw new ArgumentException("The constant is neither an int nor a float.", nameof(index)),
    };

    /// <inheritdoc />
    long IJvmConstantPool.GetInt64Bits(int index) => FindConstant(index) switch
    {
        ConstantPoolItemLong<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Value,
        ConstantPoolItemDouble<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => BitConverter.DoubleToInt64Bits(constant.Value),
        _ => throw new ArgumentException("The constant is neither a long nor a double.", nameof(index)),
    };

    /// <inheritdoc />
    string IJvmConstantPool.GetName(int index) => FindConstant(index) switch
    {
        ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Name,
        ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Name,
        ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Name,
        _ => throw new ArgumentException("The constant has no name.", nameof(index)),
    };

}
