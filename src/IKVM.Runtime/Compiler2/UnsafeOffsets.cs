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
/// The offsets of its own fields that a class has asked sun.misc.Unsafe for, with this statement in its static initializer:
/// <c>nextOffset = UNSAFE.objectFieldOffset(Node.class.getDeclaredField("next"));</c>
/// </summary>
/// <remarks>
/// AtomicMarkableReference and AtomicStampedReference in java.util.concurrent.atomic call a method of their own instead, which isn't
/// recognized.
/// </remarks>
static class UnsafeOffsets
{

    /// <summary>
    /// The number of instructions of the statement, without the one before that pushes the Unsafe. It can be in a static field or in a local variable.
    /// </summary>
    const int StatementLength = 5;

    /// <summary>
    /// Gets the name of the field whose offset is in a static field.
    /// </summary>
    /// <param name="context">The class.</param>
    /// <param name="offsetField"></param>
    /// <returns>Null if there is no such statement, or more than one that stores in the field.</returns>
    public static string FindFieldName(RuntimeByteCodeJavaType.FinishContext context, RuntimeJavaField offsetField)
    {
        foreach (var method in context.ClassFile.Methods)
            if (method.IsClassInitializer && !method.CodeBytes.IsEmpty)
                return FindFieldName(context, method, offsetField);

        return null;
    }

    /// <summary>
    /// Gets the name of the field whose offset a method stores in a static field.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="initializer">The static initializer.</param>
    /// <param name="offsetField"></param>
    /// <returns>Null if there is no such statement, or more than one that stores in the field.</returns>
    static string FindFieldName(RuntimeByteCodeJavaType.FinishContext context, Method initializer, RuntimeJavaField offsetField)
    {
        var classFile = context.ClassFile;
        var decoder = new BytecodeDecoder<RuntimeMethodCompilerContext, RuntimeJvmClassMethod>(new(context));
        var code = decoder.Decode(new(initializer, null));
        string name = null;
        for (var i = 0; i < code.Count; i++)
        {
            if (code[i].OpCode != OpCode.PutStatic || classFile.GetFieldref(code[i].Field).GetField() != offsetField)
                continue;

            // if several instructions store in the field, only the running code knows which one was the last
            var start = i + 1 - StatementLength;
            if (name != null || start < 0 || !IsStatement(context, code, start))
                return null;

            name = GetStringConstant(classFile, code[start + 1]);
            if (name == null)
                return null;
        }

        return name;
    }

    /// <summary>
    /// Gets whether the instructions are the statement, up to the one that stores the offset.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="code"></param>
    /// <param name="start">The index of the instruction after the one that pushes the Unsafe.</param>
    /// <returns></returns>
    static bool IsStatement(RuntimeByteCodeJavaType.FinishContext context, JvmCode code, int start)
    {
        return code.GetRange(start, start + StatementLength) is
            [
                { IsClassConstant: true } or { OpCode: OpCode.Aload },
                { ConstantKind: ConstantKind.String },
                { OpCode: OpCode.InvokeVirtual } getDeclaredField,
                { OpCode: OpCode.InvokeVirtual } objectFieldOffset,
                { OpCode: OpCode.PutStatic },
            ]
            && IsMethod(context.ClassFile, getDeclaredField, "java.lang.Class", "getDeclaredField", "(Ljava.lang.String;)Ljava.lang.reflect.Field;")
            && IsMethod(context.ClassFile, objectFieldOffset, "sun.misc.Unsafe", "objectFieldOffset", "(Ljava.lang.reflect.Field;)J")
            && !HasIncomingBranch(code, start + 1, start + StatementLength)
            && IsCurrentClass(context, code, start);
    }

    /// <summary>
    /// Gets whether a branch or an exception leads to any of the instructions in a range.
    /// </summary>
    /// <remarks>
    /// Then the values on the stack can come from elsewhere: <c>UNSAFE.objectFieldOffset((isOld ? OldNode.class : Node.class).getDeclaredField("next"))</c>
    /// </remarks>
    /// <param name="code"></param>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    static bool HasIncomingBranch(JvmCode code, int start, int end)
    {
        for (var i = start; i < end; i++)
            if (code.GetIncomingBranchCount(i) > 0)
                return true;

        return false;
    }

    /// <summary>
    /// Gets whether an instruction calls a method.
    /// </summary>
    /// <param name="classFile"></param>
    /// <param name="instruction"></param>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    static bool IsMethod(ClassFile classFile, in JvmInstruction instruction, string className, string name, string descriptor)
    {
        var method = classFile.GetMethodref(instruction.Method);
        return method.Class == className && method.Name == name && method.Signature == descriptor;
    }

    /// <summary>
    /// Gets whether an instruction loads the java.lang.Class of the current class, directly or from a local variable:
    /// <c>Class&lt;?&gt; type = Node.class;</c>
    /// </summary>
    /// <param name="context"></param>
    /// <param name="code"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    static bool IsCurrentClass(RuntimeByteCodeJavaType.FinishContext context, JvmCode code, int index)
    {
        if (code[index].OpCode == OpCode.Ldc)
            return IsCurrentClass(context, code[index]);

        // what the local variable has got last, if nothing leads from elsewhere to the code after that
        for (var i = index; i > 0 && code.GetIncomingBranchCount(i) == 0; i--)
            if (code[i].OpCode == OpCode.Astore && code[i].LocalIndex == code[index].LocalIndex)
                return IsCurrentClass(context, code[i - 1]);

        return false;
    }

    /// <summary>
    /// Gets whether an instruction is the constant for the current class.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="instruction"></param>
    /// <returns></returns>
    static bool IsCurrentClass(RuntimeByteCodeJavaType.FinishContext context, in JvmInstruction instruction) => instruction.IsClassConstant && context.ClassFile.GetConstantPoolClassType(instruction.Class) == context.TypeWrapper;

    /// <summary>
    /// Gets the text of a string constant.
    /// </summary>
    /// <param name="classFile"></param>
    /// <param name="instruction"></param>
    /// <returns>Null if the constant is another object, which only a class from Unsafe.defineAnonymousClass can have.</returns>
    static string GetStringConstant(ClassFile classFile, in JvmInstruction instruction) => classFile.GetConstantPoolConstantType(instruction.Constant) == ConstantType.String ? classFile.GetConstantPoolConstantString((StringConstantHandle)instruction.Constant) : null;

}
