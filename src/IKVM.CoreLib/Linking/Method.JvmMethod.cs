using System.Buffers;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Linking;

partial class Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Gets the code of the method and what the class file says about it, or <c>null</c> if it has no code. This is only there with
    /// <see cref="ClassFileParseOptions.Compiler2"/>.
    /// </summary>
    internal JvmMethod? JvmMethod { get; private set; }

    /// <summary>
    /// Collects what the class file says about the code. Errors that make the whole class unusable have been found before. The stack map
    /// frames haven't been looked at yet, because errors in them only concern the method.
    /// </summary>
    /// <param name="attribute"></param>
    /// <returns></returns>
    /// <exception cref="ClassFormatException"></exception>
    JvmMethod ReadJvmMethod(in CodeAttribute attribute)
    {
        // From the verification on no class may be loaded, because that could execute Java code. So everything that the code refers to is loaded
        // before, when the class file is linked. The constants of the exception table are marked already.
        MarkConstants(attribute.Code);

        var stackMapTable = FindStackMapTable(attribute);
        if (stackMapTable != null)
            foreach (var constant in StackMapTable.GetClassConstants(stackMapTable.Value))
                ClassFile.MarkLinkRequiredConstantPoolItem(constant);

        return new JvmMethod(attribute)
        {
            ClassFileVersion = ClassFile.Version,
            IsStatic = IsStatic,
            IsConstructor = IsConstructor,
            IsSynchronized = IsSynchronized,
            StackMapTable = stackMapTable,
            LineNumberTable = LineNumberTable,
            LocalVariableTable = LocalVariableTable,
        };
    }

    /// <summary>
    /// Marks the constants that instructions refer to, so that they are linked.
    /// </summary>
    /// <param name="code"></param>
    void MarkConstants(ReadOnlySequence<byte> code)
    {
        try
        {
            foreach (var instruction in new CodeDecoder(code))
                if (BytecodeDecoder.GetConstantIndex(instruction) is > 0 and var index)
                    ClassFile.MarkLinkRequiredConstantPoolItem(index);
        }
        catch (InvalidCodeException)
        {
            // the verifier will find the same error, which only concerns the method
        }
    }

    /// <summary>
    /// Finds the StackMapTable attribute. Older class files have none that means anything.
    /// </summary>
    /// <param name="attribute"></param>
    /// <returns></returns>
    /// <exception cref="ClassFormatException"></exception>
    ReadOnlySequence<byte>? FindStackMapTable(in CodeAttribute attribute)
    {
        if (ClassFile.Version < ClassFormatVersion.Java6)
            return null;

        ReadOnlySequence<byte>? found = null;
        foreach (var table in attribute.Attributes)
        {
            if (ClassFile.GetConstantPoolUtf8String(table.Name) != AttributeName.StackMapTable)
                continue;

            if (found != null)
                throw new ClassFormatException("{0} (Duplicate StackMapTable attribute)", ClassFile.Name);

            found = table.Data;
        }

        return found;
    }

}
