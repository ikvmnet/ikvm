using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Checks that every value on the evaluation stack of a method has the type that the instruction or the method it goes to
/// takes. The CLR doesn't check that. Code that confuses a value type with its box or its address can end the process with
/// an error that cannot be caught, and with it the whole test run, so a test can check such code before it calls it.
/// </summary>
/// <remarks>
/// Types are compared as they are on the evaluation stack (ECMA-335, III.1.1): integers of up to four bytes are an
/// <see cref="int"/>, floating point numbers a <see cref="double"/> and references an <see cref="object"/>. Only the
/// instructions that the tests need are supported, and only branches that go forward.
/// </remarks>
static class ILVerifier
{

    /// <summary>
    /// The instructions by their encoded value.
    /// </summary>
    static readonly Dictionary<short, OpCode> opcodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(i => (OpCode)i.GetValue(null))
        .ToDictionary(i => i.Value);

    /// <summary>
    /// Returns a description of every value in the method that has the wrong type.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    public static IReadOnlyList<string> Verify(MethodInfo method)
    {
        var il = method.GetMethodBody().GetILAsByteArray();
        var locals = method.GetMethodBody().LocalVariables;
        var arguments = method.GetParameters().Select(i => i.ParameterType).ToList();
        if (method.IsStatic == false)
            arguments.Insert(0, GetReceiverType(method));

        var errors = new List<string>();
        var offset = 0;

        // null after an instruction that doesn't continue with the next one
        var stack = ImmutableStack<Type>.Empty;
        var stacksAtTargets = new Dictionary<int, ImmutableStack<Type>>();

        while (offset < il.Length)
        {
            var opcode = il[offset] == 0xFE ? opcodes[unchecked((short)(0xFE00 | il[offset + 1]))] : opcodes[il[offset]];
            var pos = offset + opcode.Size;
            var next = pos + GetOperandSize(opcode);

            if (stacksAtTargets.TryGetValue(offset, out var stackAtTarget))
            {
                if (stack != null && stack.SequenceEqual(stackAtTarget) == false)
                    AddError("a branch to it has another stack");

                stack = stackAtTarget;
            }

            // the first part of the name is the same for all forms of an instruction, such as 'ldarg.0' and 'ldarg.s'
            switch (opcode.Name.Split('.')[0])
            {
                case "nop":
                    break;
                case "dup":
                    Push(stack.Peek());
                    break;
                case "pop":
                    stack = stack.Pop();
                    break;
                case "ldarg":
                    Push(arguments[GetIndex()]);
                    break;
                case "ldarga":
                    Push(arguments[GetIndex()].MakeByRefType());
                    break;
                case "ldloc":
                    Push(locals[GetIndex()].LocalType);
                    break;
                case "ldloca":
                    Push(locals[GetIndex()].LocalType.MakeByRefType());
                    break;
                case "stloc":
                    Pop(locals[GetIndex()].LocalType);
                    break;
                case "ldfld":
                    Pop(GetReceiverType(GetOperand<FieldInfo>()));
                    Push(GetOperand<FieldInfo>().FieldType);
                    break;
                case "ldflda":
                    if (GetOperand<FieldInfo>().IsInitOnly)
                        AddError("takes the address of a field that can only be set in the constructor");

                    Pop(GetReceiverType(GetOperand<FieldInfo>()));
                    Push(GetOperand<FieldInfo>().FieldType.MakeByRefType());
                    break;
                case "stfld":
                    Pop(GetOperand<FieldInfo>().FieldType);
                    Pop(GetReceiverType(GetOperand<FieldInfo>()));
                    break;
                case "ldsfld":
                    Push(GetOperand<FieldInfo>().FieldType);
                    break;
                case "ldnull":
                case "ldstr":
                    Push(typeof(object));
                    break;
                case "ldtoken":
                    Push(GetOperand<MemberInfo>() is Type ? typeof(RuntimeTypeHandle) : GetOperand<MemberInfo>() is FieldInfo ? typeof(RuntimeFieldHandle) : typeof(RuntimeMethodHandle));
                    break;
                case "ldc":
                    Push(GetNumberType());
                    break;
                case "conv":
                    stack = stack.Pop();
                    Push(GetNumberType());
                    break;
                case "castclass":
                case "isinst":
                    Pop(typeof(object));
                    Push(typeof(object));
                    break;
                case "box":
                    Pop(GetOperand<Type>());
                    Push(typeof(object));
                    break;
                case "unbox":
                    Pop(typeof(object));
                    Push(opcode == OpCodes.Unbox_Any ? GetOperand<Type>() : GetOperand<Type>().MakeByRefType());
                    break;
                case "ldobj":
                    Pop(GetOperand<Type>().MakeByRefType());
                    Push(GetOperand<Type>());
                    break;
                case "initobj":
                    Pop(GetOperand<Type>().MakeByRefType());
                    break;
                case "newarr":
                    Pop(typeof(int));
                    Push(typeof(object));
                    break;
                case "stelem":
                    Pop(opcode == OpCodes.Stelem ? GetOperand<Type>() : typeof(object));
                    Pop(typeof(int));
                    Pop(typeof(object));
                    break;
                case "call":
                case "callvirt":
                case "newobj":
                    {
                        var callee = GetOperand<MethodBase>();
                        foreach (var parameter in callee.GetParameters().Reverse())
                            Pop(parameter.ParameterType);

                        if (opcode == OpCodes.Newobj)
                            Push(callee.DeclaringType);
                        else if (callee.IsStatic == false)
                            Pop(GetReceiverType(callee));

                        if (callee is MethodInfo m && m.ReturnType != typeof(void))
                            Push(m.ReturnType);

                        break;
                    }
                case "br":
                    stacksAtTargets[GetTarget()] = stack;
                    stack = null;
                    break;
                case "brtrue":
                case "brfalse":
                    stack = stack.Pop();
                    stacksAtTargets[GetTarget()] = stack;
                    break;
                case "ret":
                    if (method.ReturnType != typeof(void))
                        Pop(method.ReturnType);

                    if (stack.IsEmpty == false)
                        AddError("the stack isn't empty");

                    stack = null;
                    break;
                default:
                    throw new NotSupportedException(opcode.Name);
            }

            offset = next;

            void AddError(string message) => errors.Add($"{method.DeclaringType}.{method.Name}, IL_{offset:x4} {opcode.Name}: {message}");

            void Push(Type type) => stack = stack.Push(GetStackType(type));

            void Pop(Type type)
            {
                if (stack.IsEmpty)
                {
                    AddError($"takes a {type}, but the stack is empty");
                    return;
                }

                stack = stack.Pop(out var actual);
                if (actual != GetStackType(type))
                    AddError($"takes a {type}, but gets a {actual}");
            }

            // the operand, or the last character of a short form such as 'ldarg.0'
            int GetIndex() => opcode.OperandType switch
            {
                OperandType.InlineNone => opcode.Name[opcode.Name.Length - 1] - '0',
                OperandType.ShortInlineVar => il[pos],
                _ => BitConverter.ToUInt16(il, pos),
            };

            int GetTarget()
            {
                var target = next + (opcode.OperandType == OperandType.ShortInlineBrTarget ? (sbyte)il[pos] : BitConverter.ToInt32(il, pos));
                return target >= next ? target : throw new NotSupportedException("branch that goes back");
            }

            T GetOperand<T>() where T : MemberInfo => (T)method.Module.ResolveMember(BitConverter.ToInt32(il, pos));

            // the second part of the name of 'ldc' and 'conv' is the type of the number
            Type GetNumberType() => opcode.Name.Split('.')[1] switch
            {
                "i8" or "u8" => typeof(long),
                "r4" or "r8" => typeof(double),
                "i" or "u" => typeof(IntPtr),
                _ => typeof(int),
            };
        }

        return errors;
    }

    /// <summary>
    /// Gets the type of the receiver that a field or an instance method of a type takes: the address of a value type, or a
    /// reference.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    static Type GetReceiverType(MemberInfo member)
    {
        return member.DeclaringType.IsValueType ? member.DeclaringType.MakeByRefType() : typeof(object);
    }

    /// <summary>
    /// Gets the type that a value of the given type has on the evaluation stack.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    static Type GetStackType(Type type)
    {
        if (type.IsByRef)
            return type;
        if (type.IsValueType == false)
            return typeof(object);

        return Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean or TypeCode.Char or TypeCode.SByte or TypeCode.Byte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 => typeof(int),
            TypeCode.Int64 or TypeCode.UInt64 => typeof(long),
            TypeCode.Single or TypeCode.Double => typeof(double),
            _ => type,
        };
    }

    /// <summary>
    /// Gets the number of bytes that the operand of an instruction has.
    /// </summary>
    /// <param name="opcode"></param>
    /// <returns></returns>
    static int GetOperandSize(OpCode opcode)
    {
        return opcode.OperandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => throw new NotSupportedException(opcode.Name),
            _ => 4,
        };
    }

}
