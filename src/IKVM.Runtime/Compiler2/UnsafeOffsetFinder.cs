/*
  Copyright (C) 2008-2013 Jeroen Frijters

  This software is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.

  Jeroen Frijters
  jeroen@frijters.net

*/

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;

namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Finds out for which field a class has asked sun.misc.Unsafe for the offset. It looks for this statement in the static initializer:
/// <c>nextOffset = UNSAFE.objectFieldOffset(Node.class.getDeclaredField("next"));</c>
/// </summary>
/// <remarks>
/// AtomicMarkableReference and AtomicStampedReference in java.util.concurrent.atomic call a method of their own instead, which isn't
/// recognized.
/// </remarks>
sealed class UnsafeOffsetFinder
{

    /// <summary>
    /// The number of instructions of the statement.
    /// </summary>
    const int StatementLength = 6;

    readonly RuntimeByteCodeJavaType.FinishContext _context;
    readonly ClassFile _classFile;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context">The class.</param>
    public UnsafeOffsetFinder(RuntimeByteCodeJavaType.FinishContext context)
    {
        _context = context;
        _classFile = context.ClassFile;
    }

    /// <summary>
    /// Gets the name of the field whose offset is in a static field.
    /// </summary>
    /// <param name="offsetField"></param>
    /// <returns>Null if there is no such statement.</returns>
    public string FindFieldName(ConstantPoolItemFieldref offsetField)
    {
        foreach (var method in _classFile.Methods)
            if (method.IsClassInitializer && !method.CodeBytes.IsEmpty)
                return FindFieldName(method, offsetField);

        return null;
    }

    /// <summary>
    /// Gets the name of the field whose offset a method stores in a static field.
    /// </summary>
    /// <param name="initializer">The static initializer.</param>
    /// <param name="offsetField"></param>
    /// <returns>Null if there is no such statement.</returns>
    string FindFieldName(Method initializer, ConstantPoolItemFieldref offsetField)
    {
        using var decoder = new BytecodeDecoder<RuntimeMethodCompilerContext, RuntimeJvmClassMethod>(new(_context));
        var code = decoder.Decode(new(initializer, null));
        for (var i = 0; i + StatementLength <= code.Count; i++)
        {
            var isStatement = code.GetRange(i, i + StatementLength) is
            [
                { OpCode: OpCode.GetStatic } @unsafe,
                { ConstantKind: ConstantKind.Class } or { OpCode: OpCode.Aload },
                { ConstantKind: ConstantKind.String },
                { OpCode: OpCode.InvokeVirtual } getDeclaredField,
                { OpCode: OpCode.InvokeVirtual } objectFieldOffset,
                { OpCode: OpCode.PutStatic } store,
            ]
            && _classFile.GetFieldref((ushort)store.ConstantIndex) == offsetField
            && _classFile.GetFieldref((ushort)@unsafe.ConstantIndex).Signature == "Lsun.misc.Unsafe;"
            && IsMethod(getDeclaredField, "java.lang.Class", "getDeclaredField", "(Ljava.lang.String;)Ljava.lang.reflect.Field;")
            && IsMethod(objectFieldOffset, "sun.misc.Unsafe", "objectFieldOffset", "(Ljava.lang.reflect.Field;)J");

            if (isStatement && IsCurrentClass(code, i + 1))
                return GetStringConstant(code[i + 2]);
        }

        return null;
    }

    /// <summary>
    /// Gets whether an instruction calls a method.
    /// </summary>
    /// <param name="instruction"></param>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    bool IsMethod(in JvmInstruction instruction, string className, string name, string descriptor)
    {
        var method = _classFile.GetMethodref(instruction.ConstantIndex);
        return method.Class == className && method.Name == name && method.Signature == descriptor;
    }

    /// <summary>
    /// Gets whether an instruction loads the java.lang.Class of the current class, directly or from a local variable:
    /// <c>Class&lt;?&gt; type = Node.class;</c>
    /// </summary>
    /// <param name="code"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsCurrentClass(JvmCode code, int index)
    {
        if (code[index].OpCode == OpCode.Ldc)
            return IsCurrentClass(code[index]);

        for (var i = index - 1; i > 0; i--)
            if (code[i].OpCode == OpCode.Astore && code[i].LocalIndex == code[index].LocalIndex && IsCurrentClass(code[i - 1]))
                return true;

        return false;
    }

    /// <summary>
    /// Gets whether an instruction is the constant for the current class.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool IsCurrentClass(in JvmInstruction instruction) => instruction.ConstantKind == ConstantKind.Class && _classFile.GetConstantPoolClassType(instruction.ConstantIndex) == _context.TypeWrapper;

    /// <summary>
    /// Gets the text of a string constant.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns>Null if the constant is another object, which only a class from Unsafe.defineAnonymousClass can have.</returns>
    string GetStringConstant(in JvmInstruction instruction) => _classFile.GetConstantPoolConstantType(instruction.ConstantIndex) == ConstantType.String ? _classFile.GetConstantPoolConstantString(instruction.ConstantIndex) : null;

}
