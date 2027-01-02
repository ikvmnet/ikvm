/*
  Copyright (C) 2002-2012 Jeroen Frijters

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
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;

#if IMPORTER
using IKVM.Reflection.Emit;
#else
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    /// <summary>
    /// Buffers the code of a method, optimizes it, and replays it into an
    /// <see cref="ICodeSink{TClrType, TClrField, TClrMethod}"/>.
    /// </summary>
    /// <remarks>
    /// The .NET types, fields and methods that the code refers to are type parameters, because the runtime and the importer
    /// take them from different reflection libraries, and a test from neither. The emitter passes them on to the sink; the
    /// little that it has to know about them is in its abstract members.
    /// The three must be different types, and none may be a base type of another or a type that other operands have, such as a
    /// string, because the replay tells by the type of an operand what it is.
    /// <typeparamref name="TClrType"/> is <c>notnull</c> and not <c>class</c>, so that <c>==</c> between two types does not
    /// compile: it would compare references, but in IKVM.Reflection a type builder and the type it creates are two objects for
    /// the same type. Use <see cref="IsSameType"/>.
    /// </remarks>
    /// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
    /// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
    /// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
    abstract class CodeEmitter<TClrType, TClrField, TClrMethod>
        where TClrType : notnull
        where TClrField : class
        where TClrMethod : class
    {

        /// <summary>
        /// The largest instruction list kept for reuse, so that a thread holds on to at most this many entries.
        /// </summary>
        const int MaxCachedCodeCapacity = 8192;

        /// <summary>
        /// The instruction list of the last method emitted on this thread, cleared, which the next emitter takes.
        /// Growing a new list for every method is one of the largest sources of garbage when compiling a module.
        /// </summary>
        [ThreadStatic]
        static List<OpCodeWrapper> cachedCode;

        IKVM.Attributes.LineNumberTableAttribute.LineNumberWriter linenums;
        CodeEmitterLocal<TClrType>[] tempLocals; // allocated when first used
        List<OpCodeWrapper> code = TakeCachedCode();

        /// <summary>
        /// The number of locals created so far, which is the most that the method can have.
        /// </summary>
        int localCount;

        /// <summary>
        /// Takes the instruction list cached on this thread, or creates one.
        /// </summary>
        /// <returns></returns>
        static List<OpCodeWrapper> TakeCachedCode()
        {
            var list = cachedCode;
            if (list == null)
                return new List<OpCodeWrapper>(10);

            cachedCode = null;
            return list;
        }

        /// <summary>
        /// Clears the instruction list once its instructions are emitted and caches it for the next emitter on this
        /// thread, unless a larger one is cached already.
        /// </summary>
        void CacheCode()
        {
            var list = code;
            code = null;
            list.Clear();

            if (list.Capacity <= MaxCachedCodeCapacity && (cachedCode == null || cachedCode.Capacity < list.Capacity))
                cachedCode = list;
        }

        enum CodeType : short
        {

            OpCode,
            BeginScope,
            EndScope,
            DeclareLocal,
            ReleaseTempLocal,
            SequencePoint,

            /// <summary>
            /// The <c>nop</c> of a sequence point. The passes don't take it for an instruction, so it doesn't change what they do.
            /// </summary>
            SequencePointNop,

            LineNumber,
            Label,
            BeginExceptionBlock,
            BeginCatchBlock,
            BeginFaultBlock,
            BeginFinallyBlock,
            EndExceptionBlock,
            MemoryBarrier,
            TailCallPrevention,
            ClearStack,
            MonitorEnter,
            MonitorExit,

        }

        readonly struct OpCodeWrapper
        {

            internal readonly CodeType pseudo;
            internal readonly OpCode opcode;
            internal readonly object data;

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="pseudo"></param>
            /// <param name="data"></param>
            internal OpCodeWrapper(CodeType pseudo, object data)
            {
                this.pseudo = pseudo;
                this.opcode = OpCodes.Nop;
                this.data = data;
            }

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="opcode"></param>
            /// <param name="data"></param>
            internal OpCodeWrapper(OpCode opcode, object data)
            {
                this.pseudo = CodeType.OpCode;
                this.opcode = opcode;
                this.data = data;
            }

            internal bool HasLabel => data is CodeEmitterLabel;

            internal CodeEmitterLabel Label => (CodeEmitterLabel)data;

            internal bool MatchLabel(OpCodeWrapper other) => data == other.data;

            internal CodeEmitterLabel[] Labels => (CodeEmitterLabel[])data;

            internal CodeEmitterLocal<TClrType> Local => (CodeEmitterLocal<TClrType>)data;

            internal bool MatchLocal(OpCodeWrapper other) => data == other.data;

            internal byte ValueByte => (byte)data;

            internal short ValueInt16 => (short)data;

            internal int ValueInt32 => (int)data;

            internal long ValueInt64 => (long)data;

            internal TClrType Type => (TClrType)data;

            /// <summary>
            /// Gets the most bytes that the instruction can take. It can take fewer, because the generator has shorter forms for some, such as <c>ldloc.0</c>.
            /// </summary>
            /// <param name="localCount">The number of locals in the method. The generator has short forms for the first 256.</param>
            /// <returns></returns>
            internal int GetMaxSize(int localCount) => pseudo switch
            {
                CodeType.OpCode when data is CodeEmitterLocal => localCount <= 256 ? 2 : 4, // ldloc.s or ldloc
                CodeType.OpCode => opcode.Size + opcode.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => 4 + 4 * Labels.Length,
                    _ => 4,
                },
                CodeType.SequencePointNop => 1, // nop
                CodeType.TailCallPrevention => 2, // ldnull, pop
                CodeType.ClearStack => 2, // leave.s
                CodeType.MemoryBarrier or CodeType.MonitorEnter or CodeType.MonitorExit => 5, // call
                CodeType.BeginCatchBlock or CodeType.BeginFaultBlock => 5, // leave
                CodeType.BeginFinallyBlock => 10, // leave, twice after a catch block
                CodeType.EndExceptionBlock => 7, // leave or endfinally, br.s
                _ => 0,
            };

            /// <inheritdoc />
            public override string ToString() => pseudo == CodeType.OpCode ? opcode.ToString() + " " + data : pseudo.ToString() + " " + data;

        }

        sealed class CalliWrapper
        {

            internal readonly CallingConvention unmanagedCallConv;
            internal readonly TClrType returnType;
            internal readonly TClrType[] parameterTypes;

            internal CalliWrapper(CallingConvention unmanagedCallConv, TClrType returnType, TClrType[] parameterTypes)
            {
                this.unmanagedCallConv = unmanagedCallConv;
                this.returnType = returnType;
                this.parameterTypes = parameterTypes == null ? null : (TClrType[])parameterTypes.Clone();
            }

        }

        /// <summary>
        /// Gets the type <see cref="long"/>.
        /// </summary>
        internal abstract TClrType Int64Type { get; }

        /// <summary>
        /// Gets the type <see cref="float"/>.
        /// </summary>
        internal abstract TClrType SingleType { get; }

        /// <summary>
        /// Gets the type <see cref="double"/>.
        /// </summary>
        internal abstract TClrType DoubleType { get; }

        /// <summary>
        /// Gets the method <see cref="object.ToString"/>.
        /// </summary>
        internal abstract TClrMethod ObjectToStringMethod { get; }

        /// <summary>
        /// Gets the method <see cref="System.Threading.Monitor.Enter(object)"/>.
        /// </summary>
        internal abstract TClrMethod MonitorEnterMethod { get; }

        /// <summary>
        /// Gets the method <see cref="System.Threading.Monitor.Exit(object)"/>.
        /// </summary>
        internal abstract TClrMethod MonitorExitMethod { get; }

        /// <summary>
        /// Gets the method <see cref="System.Threading.Thread.MemoryBarrier"/>.
        /// </summary>
        internal abstract TClrMethod MemoryBarrierMethod { get; }

        /// <summary>
        /// Returns whether two types are the same.
        /// </summary>
        internal abstract bool IsSameType(TClrType a, TClrType b);

        /// <summary>
        /// Defines a label.
        /// </summary>
        internal abstract CodeEmitterLabel DefineLabel();

        private void EmitPseudoOpCode(CodeType type, object data)
        {
            code.Add(new OpCodeWrapper(type, data));
        }

        private void EmitOpCode(OpCode opcode, object arg)
        {
            code.Add(new OpCodeWrapper(opcode, arg));
        }

        /// <summary>
        /// Writes a pseudo-instruction to the sink.
        /// </summary>
        void RealEmitPseudoOpCode<TSink>(CodeType type, object data, ref TSink sink)
            where TSink : struct, ICodeSink<TClrType, TClrField, TClrMethod>
        {
            switch (type)
            {
                case CodeType.BeginScope:
                    sink.BeginScope();
                    break;
                case CodeType.EndScope:
                    sink.EndScope();
                    break;
                case CodeType.DeclareLocal:
                    sink.DeclareLocal((CodeEmitterLocal<TClrType>)data);
                    break;
                case CodeType.ReleaseTempLocal:
                    break;
                case CodeType.SequencePointNop:
                    sink.Emit(OpCodes.Nop);
                    break;
                case CodeType.Label:
                    sink.MarkLabel((CodeEmitterLabel)data);
                    break;
                case CodeType.BeginExceptionBlock:
                    sink.BeginExceptionBlock();
                    break;
                case CodeType.BeginCatchBlock:
                    sink.BeginCatchBlock((TClrType)data);
                    break;
                case CodeType.BeginFaultBlock:
                    sink.BeginFaultBlock();
                    break;
                case CodeType.BeginFinallyBlock:
                    sink.BeginFinallyBlock();
                    break;
                case CodeType.EndExceptionBlock:
                    sink.EndExceptionBlock();
                    sink.Emit(OpCodes.Br_S, (sbyte)-2); // bogus target of implicit leave
                    break;
                case CodeType.MemoryBarrier:
                    sink.Emit(OpCodes.Call, MemoryBarrierMethod);
                    break;
                case CodeType.MonitorEnter:
                    sink.Emit(OpCodes.Call, MonitorEnterMethod);
                    break;
                case CodeType.MonitorExit:
                    sink.Emit(OpCodes.Call, MonitorExitMethod);
                    break;
                case CodeType.TailCallPrevention:
                    sink.Emit(OpCodes.Ldnull);
                    sink.Emit(OpCodes.Pop);
                    break;
                case CodeType.ClearStack:
                    sink.Emit(OpCodes.Leave_S, (byte)0);
                    break;
                default:
                    throw new InvalidOperationException();
            }
        }

        /// <summary>
        /// Writes an instruction to the sink, with the overload for the type of its operand.
        /// </summary>
        void RealEmitOpCode<TSink>(OpCode opcode, object arg, ref TSink sink)
            where TSink : struct, ICodeSink<TClrType, TClrField, TClrMethod>
        {
            if (arg == null)
            {
                sink.Emit(opcode);
            }
            else if (arg is int ina)
            {
                sink.Emit(opcode, ina);
            }
            else if (arg is long l)
            {
                sink.Emit(opcode, l);
            }
            else if (arg is TClrMethod method)
            {
                sink.Emit(opcode, method);
            }
            else if (arg is TClrField field)
            {
                sink.Emit(opcode, field);
            }
            else if (arg is sbyte sby)
            {
                sink.Emit(opcode, sby);
            }
            else if (arg is byte by)
            {
                sink.Emit(opcode, by);
            }
            else if (arg is short sh)
            {
                sink.Emit(opcode, sh);
            }
            else if (arg is float f)
            {
                sink.Emit(opcode, f);
            }
            else if (arg is double d)
            {
                sink.Emit(opcode, d);
            }
            else if (arg is string s)
            {
                sink.Emit(opcode, s);
            }
            else if (arg is TClrType type)
            {
                sink.Emit(opcode, type);
            }
            else if (arg is CodeEmitterLocal<TClrType> local)
            {
                sink.Emit(opcode, local);
            }
            else if (arg is CodeEmitterLabel label)
            {
                sink.Emit(opcode, label);
            }
            else if (arg is CodeEmitterLabel[] labels)
            {
                sink.Emit(opcode, labels);
            }
            else if (arg is CalliWrapper args)
            {
                sink.EmitCalli(opcode, args.unmanagedCallConv, args.returnType, args.parameterTypes);
            }
            else
            {
                throw new InvalidOperationException();
            }
        }

        void OptimizePatterns()
        {
            // the operand types of the compare patterns
            var doubleType = DoubleType;
            var singleType = SingleType;
            var int64Type = Int64Type;

            SetLabelRefCounts();
            for (int i = 1; i < code.Count; i++)
            {
                if (code[i].opcode == OpCodes.Isinst
                    && code[i + 1].opcode == OpCodes.Ldnull
                    && code[i + 2].opcode == OpCodes.Cgt_Un
                    && (code[i + 3].opcode == OpCodes.Brfalse || code[i + 3].opcode == OpCodes.Brtrue))
                {
                    code.RemoveRange(i + 1, 2);
                }
                else if (code[i].opcode == OpCodes.Ldelem_I1
                    && code[i + 1].opcode == OpCodes.Ldc_I4 && code[i + 1].ValueInt32 == 255
                    && code[i + 2].opcode == OpCodes.And)
                {
                    code[i] = new OpCodeWrapper(OpCodes.Ldelem_U1, null);
                    code.RemoveRange(i + 1, 2);
                }
                else if (code[i].opcode == OpCodes.Ldelem_I1
                    && code[i + 1].opcode == OpCodes.Conv_I8
                    && code[i + 2].opcode == OpCodes.Ldc_I8 && code[i + 2].ValueInt64 == 255
                    && code[i + 3].opcode == OpCodes.And)
                {
                    code[i] = new OpCodeWrapper(OpCodes.Ldelem_U1, null);
                    code.RemoveRange(i + 2, 2);
                }
                else if (code[i].opcode == OpCodes.Ldc_I4
                    && code[i + 1].opcode == OpCodes.Ldc_I4
                    && code[i + 2].opcode == OpCodes.And)
                {
                    code[i] = new OpCodeWrapper(OpCodes.Ldc_I4, code[i].ValueInt32 & code[i + 1].ValueInt32);
                    code.RemoveRange(i + 1, 2);
                }
                else if (MatchCompare(i, OpCodes.Cgt, OpCodes.Clt_Un, doubleType)     // dcmpl
                    || MatchCompare(i, OpCodes.Cgt, OpCodes.Clt_Un, singleType))      // fcmpl
                {
                    PatchCompare(i, OpCodes.Ble_Un, OpCodes.Blt_Un, OpCodes.Bge, OpCodes.Bgt);
                }
                else if (MatchCompare(i, OpCodes.Cgt_Un, OpCodes.Clt, doubleType)     // dcmpg
                    || MatchCompare(i, OpCodes.Cgt_Un, OpCodes.Clt, singleType))      // fcmpg
                {
                    PatchCompare(i, OpCodes.Ble, OpCodes.Blt, OpCodes.Bge_Un, OpCodes.Bgt_Un);
                }
                else if (MatchCompare(i, OpCodes.Cgt, OpCodes.Clt, int64Type))        // lcmp
                {
                    PatchCompare(i, OpCodes.Ble, OpCodes.Blt, OpCodes.Bge, OpCodes.Bgt);
                }
                else if (i < code.Count - 10
                    && code[i].opcode == OpCodes.Ldc_I4
                    && code[i + 1].opcode == OpCodes.Dup
                    && code[i + 2].opcode == OpCodes.Ldc_I4_M1
                    && code[i + 3].opcode == OpCodes.Bne_Un
                    && code[i + 4].opcode == OpCodes.Pop
                    && code[i + 5].opcode == OpCodes.Neg
                    && code[i + 6].opcode == OpCodes.Br
                    && code[i + 7].pseudo == CodeType.Label && code[i + 7].MatchLabel(code[i + 3]) && code[i + 7].Label.Temp == 1
                    && code[i + 8].opcode == OpCodes.Div
                    && code[i + 9].pseudo == CodeType.Label && code[i + 9].Label == code[i + 6].Label && code[i + 9].Label.Temp == 1)
                {
                    int divisor = code[i].ValueInt32;
                    if (divisor == -1)
                    {
                        code[i] = code[i + 5];
                        code.RemoveRange(i + 1, 9);
                    }
                    else
                    {
                        code[i + 1] = code[i + 8];
                        code.RemoveRange(i + 2, 8);
                    }
                }
                else if (i < code.Count - 11
                    && code[i].opcode == OpCodes.Ldc_I8
                    && code[i + 1].opcode == OpCodes.Dup
                    && code[i + 2].opcode == OpCodes.Ldc_I4_M1
                    && code[i + 3].opcode == OpCodes.Conv_I8
                    && code[i + 4].opcode == OpCodes.Bne_Un
                    && code[i + 5].opcode == OpCodes.Pop
                    && code[i + 6].opcode == OpCodes.Neg
                    && code[i + 7].opcode == OpCodes.Br
                    && code[i + 8].pseudo == CodeType.Label && code[i + 8].MatchLabel(code[i + 4]) && code[i + 8].Label.Temp == 1
                    && code[i + 9].opcode == OpCodes.Div
                    && code[i + 10].pseudo == CodeType.Label && code[i + 10].MatchLabel(code[i + 7]) && code[i + 10].Label.Temp == 1)
                {
                    long divisor = code[i].ValueInt64;
                    if (divisor == -1)
                    {
                        code[i] = code[i + 6];
                        code.RemoveRange(i + 1, 10);
                    }
                    else
                    {
                        code[i + 1] = code[i + 9];
                        code.RemoveRange(i + 2, 9);
                    }
                }
                else if (code[i].opcode == OpCodes.Box
                    && code[i + 1].opcode == OpCodes.Unbox && IsSameType(code[i + 1].Type, code[i].Type))
                {
                    var local = CreateLocal(code[i].Type);
                    code[i] = new OpCodeWrapper(OpCodes.Stloc, local);
                    code[i + 1] = new OpCodeWrapper(OpCodes.Ldloca, local);
                }
                else if (i < code.Count - 13
                    && code[i + 0].opcode == OpCodes.Box
                    && code[i + 1].opcode == OpCodes.Dup
                    && code[i + 2].opcode == OpCodes.Brtrue
                    && code[i + 3].opcode == OpCodes.Pop
                    && code[i + 4].opcode == OpCodes.Ldloca && IsSameType(code[i + 4].Local.LocalType, code[i + 0].Type)
                    && code[i + 5].opcode == OpCodes.Initobj && IsSameType(code[i + 5].Type, code[i + 0].Type)
                    && code[i + 6].opcode == OpCodes.Ldloc && code[i + 6].Local == code[i + 4].Local
                    && code[i + 7].pseudo == CodeType.ReleaseTempLocal && code[i + 7].Local == code[i + 6].Local
                    && code[i + 8].opcode == OpCodes.Br
                    && code[i + 9].pseudo == CodeType.Label && code[i + 9].MatchLabel(code[i + 2]) && code[i + 9].Label.Temp == 1
                    && code[i + 10].opcode == OpCodes.Unbox && IsSameType(code[i + 10].Type, code[i + 0].Type)
                    && code[i + 11].opcode == OpCodes.Ldobj && IsSameType(code[i + 11].Type, code[i + 0].Type)
                    && code[i + 12].pseudo == CodeType.Label && code[i + 12].MatchLabel(code[i + 8]) && code[i + 12].Label.Temp == 1)
                {
                    code.RemoveRange(i, 13);
                }

                // NOTE intentionally not an else, because we want to optimize the code generated by the earlier compare optimization
                if (i < code.Count - 6
                    && code[i].opcode.FlowControl == FlowControl.Cond_Branch
                    && code[i + 1].opcode == OpCodes.Ldc_I4 && code[i + 1].ValueInt32 == 1
                    && code[i + 2].opcode == OpCodes.Br
                    && code[i + 3].pseudo == CodeType.Label && code[i + 3].MatchLabel(code[i]) && code[i + 3].Label.Temp == 1
                    && code[i + 4].opcode == OpCodes.Ldc_I4 && code[i + 4].ValueInt32 == 0
                    && code[i + 5].pseudo == CodeType.Label && code[i + 5].MatchLabel(code[i + 2]) && code[i + 5].Label.Temp == 1)
                {
                    if (code[i].opcode == OpCodes.Bne_Un)
                    {
                        code[i] = new OpCodeWrapper(OpCodes.Ceq, null);
                        code.RemoveRange(i + 1, 5);
                    }
                    else if (code[i].opcode == OpCodes.Brfalse && code[i - 1].opcode == OpCodes.Ceq)
                    {
                        // ints and longs are compared with ceq already (see EmitBne), so everything after it goes
                        code.RemoveRange(i, 6);
                        i--;
                    }
                    else if (code[i].opcode == OpCodes.Beq)
                    {
                        code[i + 0] = new OpCodeWrapper(OpCodes.Ceq, null);
                        code[i + 1] = new OpCodeWrapper(OpCodes.Ldc_I4, 0);
                        code[i + 2] = new OpCodeWrapper(OpCodes.Ceq, null);
                        code.RemoveRange(i + 3, 3);
                    }
                    // NOTE we can't optimize Ble, because the inverse is cgt.un for floating point (NaN), but cgt for integers
                    else if (code[i].opcode == OpCodes.Ble_Un)
                    {
                        code[i] = new OpCodeWrapper(OpCodes.Cgt, null);
                        code.RemoveRange(i + 1, 5);
                    }
                    else if (code[i].opcode == OpCodes.Blt)
                    {
                        code[i] = new OpCodeWrapper(OpCodes.Clt, null);
                        code[i + 1] = new OpCodeWrapper(OpCodes.Ldc_I4, 0);
                        code[i + 2] = new OpCodeWrapper(OpCodes.Ceq, null);
                        code.RemoveRange(i + 3, 3);
                    }
                    else if (code[i].opcode == OpCodes.Blt_Un)
                    {
                        code[i] = new OpCodeWrapper(OpCodes.Clt_Un, null);
                        code[i + 1] = new OpCodeWrapper(OpCodes.Ldc_I4, 0);
                        code[i + 2] = new OpCodeWrapper(OpCodes.Ceq, null);
                        code.RemoveRange(i + 3, 3);
                    }
                    // NOTE we can't optimize Bge, because the inverse is clt.un for floating point (NaN), but clt for integers
                    else if (code[i].opcode == OpCodes.Bge_Un)
                    {
                        code[i] = new OpCodeWrapper(OpCodes.Clt, null);
                        code.RemoveRange(i + 1, 5);
                    }
                    else if (code[i].opcode == OpCodes.Bgt)
                    {
                        code[i] = new OpCodeWrapper(OpCodes.Cgt, null);
                        code[i + 1] = new OpCodeWrapper(OpCodes.Ldc_I4, 0);
                        code[i + 2] = new OpCodeWrapper(OpCodes.Ceq, null);
                        code.RemoveRange(i + 3, 3);
                    }
                    else if (code[i].opcode == OpCodes.Bgt_Un)
                    {
                        code[i] = new OpCodeWrapper(OpCodes.Cgt_Un, null);
                        code[i + 1] = new OpCodeWrapper(OpCodes.Ldc_I4, 0);
                        code[i + 2] = new OpCodeWrapper(OpCodes.Ceq, null);
                        code.RemoveRange(i + 3, 3);
                    }
                }
            }
        }

        bool MatchCompare(int index, OpCode cmp1, OpCode cmp2, TClrType type)
        {
            return code[index].opcode == OpCodes.Stloc && IsSameType(code[index].Local.LocalType, type)
                && code[index + 1].opcode == OpCodes.Stloc && IsSameType(code[index + 1].Local.LocalType, type)
                && code[index + 2].opcode == OpCodes.Ldloc && code[index + 2].MatchLocal(code[index + 1])
                && code[index + 3].opcode == OpCodes.Ldloc && code[index + 3].MatchLocal(code[index])
                && code[index + 4].opcode == cmp1
                && code[index + 5].opcode == OpCodes.Ldloc && code[index + 5].MatchLocal(code[index + 1])
                && code[index + 6].opcode == OpCodes.Ldloc && code[index + 6].MatchLocal(code[index])
                && code[index + 7].opcode == cmp2
                && code[index + 8].opcode == OpCodes.Sub
                && code[index + 9].pseudo == CodeType.ReleaseTempLocal && code[index + 9].Local == code[index].Local
                && code[index + 10].pseudo == CodeType.ReleaseTempLocal && code[index + 10].Local == code[index + 1].Local
                && ((code[index + 11].opcode.FlowControl == FlowControl.Cond_Branch && code[index + 11].HasLabel) ||
                    (code[index + 11].opcode == OpCodes.Ldc_I4_0
                    && (code[index + 12].opcode.FlowControl == FlowControl.Cond_Branch && code[index + 12].HasLabel)));
        }

        void PatchCompare(int index, OpCode ble, OpCode blt, OpCode bge, OpCode bgt)
        {
            if (code[index + 11].opcode == OpCodes.Brtrue && IsSameType(code[index].Local.LocalType, Int64Type))
            {
                // the same instructions as in EmitBne
                code[index] = new OpCodeWrapper(OpCodes.Ceq, null);
                code[index + 1] = new OpCodeWrapper(OpCodes.Brfalse, code[index + 11].Label);
                code.RemoveRange(index + 2, 10);
            }
            else if (code[index + 11].opcode == OpCodes.Brtrue)
            {
                code[index] = new OpCodeWrapper(OpCodes.Bne_Un, code[index + 11].Label);
                code.RemoveRange(index + 1, 11);
            }
            else if (code[index + 11].opcode == OpCodes.Brfalse)
            {
                code[index] = new OpCodeWrapper(OpCodes.Beq, code[index + 11].Label);
                code.RemoveRange(index + 1, 11);
            }
            else if (code[index + 11].opcode == OpCodes.Ldc_I4_0)
            {
                if (code[index + 12].opcode == OpCodes.Ble)
                {
                    code[index] = new OpCodeWrapper(ble, code[index + 12].Label);
                    code.RemoveRange(index + 1, 12);
                }
                else if (code[index + 12].opcode == OpCodes.Blt)
                {
                    code[index] = new OpCodeWrapper(blt, code[index + 12].Label);
                    code.RemoveRange(index + 1, 12);
                }
                else if (code[index + 12].opcode == OpCodes.Bge)
                {
                    code[index] = new OpCodeWrapper(bge, code[index + 12].Label);
                    code.RemoveRange(index + 1, 12);
                }
                else if (code[index + 12].opcode == OpCodes.Bgt)
                {
                    code[index] = new OpCodeWrapper(bgt, code[index + 12].Label);
                    code.RemoveRange(index + 1, 12);
                }
            }
        }

        /// <summary>
        /// Lowers various instructions to their constant forms.
        /// </summary>
        void OptimizeEncodings()
        {
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].opcode == OpCodes.Ldc_I4)
                    code[i] = OptimizeLdcI4(code[i].ValueInt32);
                else if (code[i].opcode == OpCodes.Ldc_I8)
                    OptimizeLdcI8(i);
            }
        }

        /// <summary>
        /// Replaces instances of ldc.i4 with constant versions base on the data value.
        /// </summary>
        /// <param name="value"></param>
        /// <returns></returns>
        OpCodeWrapper OptimizeLdcI4(int value)
        {
            switch (value)
            {
                case -1:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_M1, null);
                case 0:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_0, null);
                case 1:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_1, null);
                case 2:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_2, null);
                case 3:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_3, null);
                case 4:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_4, null);
                case 5:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_5, null);
                case 6:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_6, null);
                case 7:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_7, null);
                case 8:
                    return new OpCodeWrapper(OpCodes.Ldc_I4_8, null);
                default:
                    if (value >= -128 && value <= 127)
                        return new OpCodeWrapper(OpCodes.Ldc_I4_S, (sbyte)value);
                    else
                        return new OpCodeWrapper(OpCodes.Ldc_I4, value);
            }
        }

        /// <summary>
        /// Replaces instances of ldc.i8 with ldc.i4 based on the range of the constant data.
        /// </summary>
        /// <param name="index"></param>
        void OptimizeLdcI8(int index)
        {
            var value = code[index].ValueInt64;
            if (value >= int.MinValue && value <= uint.MaxValue)
            {
                code[index] = OptimizeLdcI4((int)value);
                code.Insert(index + 1, new OpCodeWrapper(value < 0 ? OpCodes.Conv_I8 : OpCodes.Conv_U8, null));
            }
        }

        private void ClearLabelTemp()
        {
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].pseudo == CodeType.Label)
                {
                    code[i].Label.Temp = 0;
                }
            }
        }

        private void SetLabelRefCounts()
        {
            ClearLabelTemp();
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].pseudo == CodeType.OpCode)
                {
                    if (code[i].HasLabel)
                    {
                        code[i].Label.Temp++;
                    }
                    else if (code[i].opcode == OpCodes.Switch)
                    {
                        foreach (CodeEmitterLabel label in code[i].Labels)
                        {
                            label.Temp++;
                        }
                    }
                }
            }
        }

        private void RemoveRedundantMemoryBarriers()
        {
            int lastMemoryBarrier = -1;
            for (int i = 0; i < code.Count; i++)
            {
                switch (code[i].pseudo)
                {
                    case CodeType.MemoryBarrier:
                        if (lastMemoryBarrier != -1)
                        {
                            code.RemoveAt(lastMemoryBarrier);
                            i--;
                        }
                        lastMemoryBarrier = i;
                        break;
                    case CodeType.OpCode:
                        if (code[i].opcode == OpCodes.Volatile)
                        {
                            if (code[i + 1].opcode != OpCodes.Stfld && code[i + 1].opcode != OpCodes.Stsfld)
                            {
                                lastMemoryBarrier = -1;
                            }
                        }
                        else if (code[i].opcode.FlowControl != FlowControl.Next)
                        {
                            lastMemoryBarrier = -1;
                        }
                        break;
                }
            }
        }

        /// <summary>
        /// Puts a nop after every conditional branch that leads to the next instruction, if two or more exception blocks begin there.
        /// </summary>
        /// <remarks>
        /// The JIT of .NET 9 to 11 can't compile such a branch and ends the process. The nop stands in front of the label, so nothing changes for other branches
        /// that lead there.
        /// </remarks>
        void SeparateBranchesFromExceptionBlocks()
        {
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].opcode.FlowControl != FlowControl.Cond_Branch)
                    continue;

                // look at everything up to the next instruction
                bool leadsToNext = false;
                int blocks = 0;
                for (int j = i + 1; j < code.Count && code[j].pseudo != CodeType.OpCode; j++)
                {
                    if (code[j].pseudo == CodeType.Label && code[j].MatchLabel(code[i]))
                        leadsToNext = true;
                    else if (code[j].pseudo == CodeType.BeginExceptionBlock)
                        blocks++;
                }

                if (leadsToNext && blocks > 1)
                    code.Insert(++i, new OpCodeWrapper(OpCodes.Nop, null));
            }
        }

        /// <summary>
        /// Puts a <c>nop</c> at the beginning of a method whose code comes from several lines, so that offset 0 has no line number.
        /// </summary>
        /// <remarks>
        /// The JIT doesn't know for all machine code which instruction it belongs to, for example behind a method that it inlined, and .NET then gives 0 as the offset. If that
        /// were the offset of the first line, a stack trace would show this line, which is most likely wrong.
        /// </remarks>
        void ReserveOffsetZero()
        {
            // without symbols, or with code in front of the first line, there is nothing to do
            if (code.Count < 2 || code[0].pseudo != CodeType.SequencePoint || code[1].pseudo == CodeType.SequencePointNop)
                return;

            int firstLine = -1;
            int line = -1;
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].pseudo == CodeType.LineNumber)
                    line = code[i].ValueInt32;

                // a line that only returns doesn't count, because no stack trace leads there
                if (code[i].pseudo != CodeType.OpCode || code[i].opcode == OpCodes.Ret || line == firstLine)
                    continue;

                if (firstLine != -1)
                {
                    code.Insert(1, new OpCodeWrapper(CodeType.SequencePointNop, null));
                    return;
                }

                firstLine = line;
            }
        }

        /// <summary>
        /// Gives every branch its short form, if its target is near enough.
        /// </summary>
        /// <remarks>
        /// The JIT decides by the length of a method's CIL, and by the size that it expects of the machine code, whether to inline the method. It counts a long branch as more
        /// machine code than a short one.
        /// </remarks>
        void ShortenBranches()
        {
            // note where the labels are
            for (int i = 0; i < code.Count; i++)
                if (code[i].pseudo == CodeType.Label)
                    code[i].Label.Temp = i;

            // every branch that gets shorter can bring the target of another one near enough
            bool shortened;
            do
            {
                shortened = false;

                for (int i = 0; i < code.Count; i++)
                {
                    if (code[i].opcode.OperandType == OperandType.InlineBrTarget && IsNear(i, code[i].Label.Temp))
                    {
                        code[i] = new OpCodeWrapper(GetShortForm(code[i].opcode), code[i].Label);
                        shortened = true;
                    }
                }
            }
            while (shortened);
        }

        /// <summary>
        /// Gets whether the target of a branch is so near that the short form reaches it.
        /// </summary>
        /// <param name="branch">The index of the branch.</param>
        /// <param name="target">The index of the label that it leads to.</param>
        /// <returns></returns>
        bool IsNear(int branch, int target)
        {
            // the distance is counted from the end of the branch, so on the way back it includes the 2 bytes of the short form
            bool isForward = target > branch;
            int distance = isForward ? 0 : 2;
            int reach = isForward ? sbyte.MaxValue : -sbyte.MinValue;

            for (int i = Math.Min(branch, target) + 1; i < Math.Max(branch, target) && distance <= reach; i++)
                distance += code[i].GetMaxSize(localCount);

            return distance <= reach;
        }

        /// <summary>
        /// Gets the short form of a branch.
        /// </summary>
        /// <param name="branch"></param>
        /// <returns></returns>
        static OpCode GetShortForm(OpCode branch) => branch switch
        {
            _ when branch == OpCodes.Br => OpCodes.Br_S,
            _ when branch == OpCodes.Brfalse => OpCodes.Brfalse_S,
            _ when branch == OpCodes.Brtrue => OpCodes.Brtrue_S,
            _ when branch == OpCodes.Beq => OpCodes.Beq_S,
            _ when branch == OpCodes.Bge => OpCodes.Bge_S,
            _ when branch == OpCodes.Bgt => OpCodes.Bgt_S,
            _ when branch == OpCodes.Ble => OpCodes.Ble_S,
            _ when branch == OpCodes.Blt => OpCodes.Blt_S,
            _ when branch == OpCodes.Bne_Un => OpCodes.Bne_Un_S,
            _ when branch == OpCodes.Bge_Un => OpCodes.Bge_Un_S,
            _ when branch == OpCodes.Bgt_Un => OpCodes.Bgt_Un_S,
            _ when branch == OpCodes.Ble_Un => OpCodes.Ble_Un_S,
            _ when branch == OpCodes.Blt_Un => OpCodes.Blt_Un_S,
            _ when branch == OpCodes.Leave => OpCodes.Leave_S,
            _ => throw new ArgumentException("The instruction is not a long branch.", nameof(branch)),
        };

        private static bool MatchLdarg(OpCodeWrapper opc, out short arg)
        {
            if (opc.opcode == OpCodes.Ldarg)
            {
                arg = opc.ValueInt16;
                return true;
            }
            else if (opc.opcode == OpCodes.Ldarg_S)
            {
                arg = opc.ValueByte;
                return true;
            }
            else if (opc.opcode == OpCodes.Ldarg_0)
            {
                arg = 0;
                return true;
            }
            else if (opc.opcode == OpCodes.Ldarg_1)
            {
                arg = 1;
                return true;
            }
            else if (opc.opcode == OpCodes.Ldarg_2)
            {
                arg = 2;
                return true;
            }
            else if (opc.opcode == OpCodes.Ldarg_3)
            {
                arg = 3;
                return true;
            }
            else
            {
                arg = -1;
                return false;
            }
        }

        private bool IsBranchEqNe(OpCode opcode)
        {
            return opcode == OpCodes.Beq
                || opcode == OpCodes.Bne_Un;
        }

        private void CLRv4_x64_JIT_Workaround()
        {
            for (int i = 0; i < code.Count - 2; i++)
            {
                // This is a workaround for https://connect.microsoft.com/VisualStudio/feedback/details/566946/x64-jit-optimization-bug
                // 
                // Testing shows that the bug appears to be very specific and requires a comparison of a method argument with zero.
                // For example, the problem goes away when the method argument is first assigned to a local variable and then
                // the comparison (and subsequent use) is done against the local variable.
                //
                // This means we only have to detect these specific patterns:
                //
                //   ldc.i8 0x0        ldarg
                //   ldarg             ldc.i8 0x0
                //   beq/bne           beq/bne
                //
                // The workaround is to replace ldarg with ldarga/ldind.i8. Looking at the generated code by the x86 and x64 JITs
                // this appears to be as efficient as the ldarg and it avoids the x64 bug.
                if (code[i].opcode == OpCodes.Ldc_I8 && code[i].ValueInt64 == 0)
                {
                    short arg;
                    int m;
                    if (i > 0 && MatchLdarg(code[i - 1], out arg) && IsBranchEqNe(code[i + 1].opcode))
                    {
                        m = i - 1;
                    }
                    else if (MatchLdarg(code[i + 1], out arg) && IsBranchEqNe(code[i + 2].opcode))
                    {
                        m = i + 1;
                    }
                    else
                    {
                        continue;
                    }
                    code[m] = new OpCodeWrapper(OpCodes.Ldarga, arg);
                    code.Insert(m + 1, new OpCodeWrapper(OpCodes.Ldind_I8, null));
                }
            }
        }

        /// <summary>
        /// Optimizes the buffered instructions and replays them into <paramref name="sink"/>. An emitter is replayed once: its
        /// instructions are gone afterwards.
        /// </summary>
        /// <typeparam name="TSink">The sink's type: a struct, so that every call on the sink is direct and nothing is boxed.</typeparam>
        /// <param name="sink"></param>
        /// <exception cref="InvalidOperationException">The emitter was replayed before.</exception>
        internal void DoEmit<TSink>(ref TSink sink)
            where TSink : struct, ICodeSink<TClrType, TClrField, TClrMethod>
        {
            if (code == null)
                throw new InvalidOperationException("The code emitter was replayed before.");

            OptimizePatterns();
            CLRv4_x64_JIT_Workaround();
            RemoveRedundantMemoryBarriers();
            SeparateBranchesFromExceptionBlocks();

#if IMPORTER
            OptimizeEncodings();
#endif

            ReserveOffsetZero();

            // last, because the other passes change the distances
            ShortenBranches();

            int lineNumber = -1;
            int sequencePoint = -1;
            for (int i = 0; i < code.Count; i++)
            {
                var instruction = code[i];

                // a sequence point waits for the next code, because two can't have the same offset: a line without code of its own gives way to the next one
                if (sequencePoint != -1 && instruction.GetMaxSize(localCount) > 0)
                {
                    sink.MarkSequencePoint(sequencePoint);
                    sequencePoint = -1;
                }

                switch (instruction.pseudo)
                {
                    case CodeType.OpCode:
                        if (lineNumber != -1)
                        {
                            linenums ??= new IKVM.Attributes.LineNumberTableAttribute.LineNumberWriter(32);
                            linenums.AddMapping(sink.ILOffset, lineNumber);
                            lineNumber = -1;
                        }

                        RealEmitOpCode(instruction.opcode, instruction.data, ref sink);
                        break;
                    case CodeType.LineNumber:
                        lineNumber = instruction.ValueInt32;
                        break;
                    case CodeType.SequencePoint:
                        sequencePoint = instruction.ValueInt32;
                        break;
                    default:
                        RealEmitPseudoOpCode(instruction.pseudo, instruction.data, ref sink);
                        break;
                }
            }

            CacheCode();
        }

        internal CodeEmitterLocal<TClrType> UnsafeAllocTempLocal(TClrType type)
        {
            tempLocals ??= new CodeEmitterLocal<TClrType>[32];

            int free = -1;
            for (int i = 0; i < tempLocals.Length; i++)
            {
                var lb = tempLocals[i];
                if (lb == null)
                {
                    if (free == -1)
                    {
                        free = i;
                    }
                }
                else if (IsSameType(lb.LocalType, type))
                {
                    return lb;
                }
            }
            var lb1 = DeclareLocal(type);
            if (free != -1)
            {
                tempLocals[free] = lb1;
            }
            return lb1;
        }

        internal CodeEmitterLocal<TClrType> AllocTempLocal(TClrType type)
        {
            if (tempLocals != null)
            {
                for (int i = 0; i < tempLocals.Length; i++)
                {
                    var lb = tempLocals[i];
                    if (lb != null && IsSameType(lb.LocalType, type))
                    {
                        tempLocals[i] = null;
                        return lb;
                    }
                }
            }

            return CreateLocal(type);
        }

        /// <summary>
        /// Creates a local and counts it.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        CodeEmitterLocal<TClrType> CreateLocal(TClrType type)
        {
            localCount++;
            return new CodeEmitterLocal<TClrType>(type);
        }

        internal void ReleaseTempLocal(CodeEmitterLocal lb)
        {
            EmitPseudoOpCode(CodeType.ReleaseTempLocal, lb);

            tempLocals ??= new CodeEmitterLocal<TClrType>[32];
            for (int i = 0; i < tempLocals.Length; i++)
            {
                if (tempLocals[i] == null)
                {
                    tempLocals[i] = (CodeEmitterLocal<TClrType>)lb;
                    break;
                }
            }
        }

        internal void BeginCatchBlock(TClrType exceptionType)
        {
            EmitPseudoOpCode(CodeType.BeginCatchBlock, exceptionType);
        }

        internal void BeginExceptionBlock()
        {
            EmitPseudoOpCode(CodeType.BeginExceptionBlock, null);
        }

        internal void BeginFaultBlock()
        {
            EmitPseudoOpCode(CodeType.BeginFaultBlock, null);
        }

        internal void BeginFinallyBlock()
        {
            EmitPseudoOpCode(CodeType.BeginFinallyBlock, null);
        }

        internal void BeginScope()
        {
            EmitPseudoOpCode(CodeType.BeginScope, null);
        }

        internal CodeEmitterLocal<TClrType> DeclareLocal(TClrType localType)
        {
            var local = CreateLocal(localType);
            EmitPseudoOpCode(CodeType.DeclareLocal, local);
            return local;
        }

        internal void Emit(OpCode opcode)
        {
            EmitOpCode(opcode, null);
        }

        internal void EmitUnaligned(byte alignment)
        {
            EmitOpCode(OpCodes.Unaligned, alignment);
        }

        /// <summary>
        /// Emits an instruction whose operand is a method or constructor, or that has no operand if it is <c>null</c>.
        /// </summary>
        internal void Emit(OpCode opcode, TClrMethod method)
        {
            EmitOpCode(opcode, method);
        }

        internal void EmitLdc_R8(double arg)
        {
            EmitOpCode(OpCodes.Ldc_R8, arg);
        }

        /// <summary>
        /// Emits an instruction whose operand is a field, or that has no operand if it is <c>null</c>.
        /// </summary>
        internal void Emit(OpCode opcode, TClrField field)
        {
            EmitOpCode(opcode, field);
        }

        internal void EmitLdarg(int arg)
        {
            Debug.Assert(0 <= arg && arg < 65536);

            switch (arg)
            {
                case 0:
                    EmitOpCode(OpCodes.Ldarg_0, null);
                    break;
                case 1:
                    EmitOpCode(OpCodes.Ldarg_1, null);
                    break;
                case 2:
                    EmitOpCode(OpCodes.Ldarg_2, null);
                    break;
                case 3:
                    EmitOpCode(OpCodes.Ldarg_3, null);
                    break;
                default:
                    if ((uint)arg <= byte.MaxValue)
                        EmitOpCode(OpCodes.Ldarg_S, (byte)arg);
                    else
                        EmitOpCode(OpCodes.Ldarg, (short)arg);

                    break;
            }
        }

        internal void EmitLdarga(int arg)
        {
            Debug.Assert(0 <= arg && arg < 65536);

            if (arg < 256)
                EmitOpCode(OpCodes.Ldarga_S, (byte)arg);
            else
                EmitOpCode(OpCodes.Ldarga, (short)arg);
        }

        internal void EmitStarg(int arg)
        {
            Debug.Assert(0 <= arg && arg < 65536);

            if (arg < 256)
                EmitOpCode(OpCodes.Starg_S, (byte)arg);
            else
                EmitOpCode(OpCodes.Starg, (short)arg);
        }

        internal void EmitLdc_I8(long arg)
        {
            EmitOpCode(OpCodes.Ldc_I8, arg);
        }

        internal void EmitBr(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Br, label);
        }

        internal void EmitBeq(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Beq, label);
        }

        /// <summary>
        /// Emits a branch that is taken if two ints or longs are different.
        /// </summary>
        /// <remarks>
        /// CIL has no <c>bne</c>, only <c>bne.un</c>, and after that the JIT of .NET 8 and 9, and of .NET 10 before 10.0.10, takes the numbers for unsigned: if
        /// <c>x &gt; 0</c> follows <c>x != 0</c>, it makes one comparison of the two, and every negative number is greater than 0. That doesn't happen after
        /// <c>ceq</c>. With the short form of the branch, the two instructions take one byte less than a long <c>bne.un</c>.
        /// </remarks>
        /// <param name="label"></param>
        internal void EmitBne(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Ceq, null);
            EmitOpCode(OpCodes.Brfalse, label);
        }

        internal void EmitBne_Un(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Bne_Un, label);
        }

        internal void EmitBle_Un(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Ble_Un, label);
        }

        internal void EmitBlt_Un(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Blt_Un, label);
        }

        internal void EmitBge_Un(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Bge_Un, label);
        }

        internal void EmitBle(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Ble, label);
        }

        internal void EmitBlt(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Blt, label);
        }

        internal void EmitBge(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Bge, label);
        }

        internal void EmitBgt(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Bgt, label);
        }

        internal void EmitBrtrue(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Brtrue, label);
        }

        internal void EmitBrfalse(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Brfalse, label);
        }

        internal void EmitLeave(CodeEmitterLabel label)
        {
            EmitOpCode(OpCodes.Leave, label);
        }

        internal void EmitSwitch(CodeEmitterLabel[] labels)
        {
            EmitOpCode(OpCodes.Switch, labels);
        }

        internal void Emit(OpCode opcode, CodeEmitterLocal local)
        {
            EmitOpCode(opcode, local);
        }

        internal void EmitLdc_R4(float arg)
        {
            EmitOpCode(OpCodes.Ldc_R4, arg);
        }

        internal void Emit(OpCode opcode, string arg)
        {
            EmitOpCode(opcode, arg);
        }

        /// <summary>
        /// Emits an instruction whose operand is a type, or that has no operand if it is <c>null</c>.
        /// </summary>
        internal void Emit(OpCode opcode, TClrType type)
        {
            EmitOpCode(opcode, type);
        }

        internal void EmitCalli(OpCode opcode, CallingConvention unmanagedCallConv, TClrType returnType, TClrType[] parameterTypes)
        {
            EmitOpCode(opcode, new CalliWrapper(unmanagedCallConv, returnType, parameterTypes));
        }

        internal void EndExceptionBlock()
        {
            EmitPseudoOpCode(CodeType.EndExceptionBlock, null);
        }

        internal void EndScope()
        {
            EmitPseudoOpCode(CodeType.EndScope, null);
        }

        internal void MarkLabel(CodeEmitterLabel loc)
        {
            EmitPseudoOpCode(CodeType.Label, loc);
        }

        /// <summary>
        /// Makes <paramref name="line"/> the source line of the code from here on.
        /// </summary>
        internal virtual void SetLineNumber(ushort line)
        {
            EmitPseudoOpCode(CodeType.LineNumber, (int)line);
        }

        /// <summary>
        /// Marks a sequence point for a source line, for the debugging symbols.
        /// </summary>
        /// <param name="line"></param>
        /// <param name="nop">Whether to emit a <c>nop</c> for it, so that it has an instruction of its own even if the line has no code.</param>
        protected void MarkSequencePoint(int line, bool nop)
        {
            EmitPseudoOpCode(CodeType.SequencePoint, line);

            if (nop)
                EmitPseudoOpCode(CodeType.SequencePointNop, null);
        }

        /// <summary>
        /// Gets the line numbers of the replayed code, or <c>null</c> if it has none.
        /// </summary>
        protected IKVM.Attributes.LineNumberTableAttribute.LineNumberWriter LineNumbers => linenums;

        internal byte[] GetLineNumberTable()
        {
            return linenums == null ? null : linenums.ToArray();
        }

        internal void EmitNullCheck()
        {
            // I think this is the most efficient way to generate a NullReferenceException if the reference is null
            Emit(OpCodes.Ldvirtftn, ObjectToStringMethod);
            Emit(OpCodes.Pop);
        }

        internal virtual void EmitCastclass(TClrType type)
        {
            Emit(OpCodes.Castclass, type);
        }

        internal void EmitUnboxSpecial(TClrType type)
        {
            // NOTE if the reference is null, we treat it as a default instance of the value type.
            var label1 = DefineLabel();
            var label2 = DefineLabel();

            Emit(OpCodes.Dup);
            EmitBrtrue(label1);
            Emit(OpCodes.Pop);
            var local = AllocTempLocal(type);
            Emit(OpCodes.Ldloca, local);
            Emit(OpCodes.Initobj, type);
            Emit(OpCodes.Ldloc, local);
            ReleaseTempLocal(local);
            EmitBr(label2);
            MarkLabel(label1);
            Emit(OpCodes.Unbox, type);
            Emit(OpCodes.Ldobj, type);
            MarkLabel(label2);
        }

        internal void EmitLdc_I4(int i)
        {
            EmitOpCode(OpCodes.Ldc_I4, i);
        }

        internal void Emit_idiv()
        {
            // we need to special case dividing by -1, because the CLR div instruction
            // throws an OverflowException when dividing Int32.MinValue by -1, and
            // Java just silently overflows
            var label1 = DefineLabel();
            var label2 = DefineLabel();

            Emit(OpCodes.Dup);
            Emit(OpCodes.Ldc_I4_M1);
            EmitBne_Un(label1);
            Emit(OpCodes.Pop);
            Emit(OpCodes.Neg);
            EmitBr(label2);
            MarkLabel(label1);
            Emit(OpCodes.Div);
            MarkLabel(label2);
        }

        internal void Emit_ldiv()
        {
            // we need to special case dividing by -1, because the CLR div instruction
            // throws an OverflowException when dividing Int32.MinValue by -1, and
            // Java just silently overflows
            var label1 = DefineLabel();
            var label2 = DefineLabel();

            Emit(OpCodes.Dup);
            Emit(OpCodes.Ldc_I4_M1);
            Emit(OpCodes.Conv_I8);
            EmitBne_Un(label1);
            Emit(OpCodes.Pop);
            Emit(OpCodes.Neg);
            EmitBr(label2);
            MarkLabel(label1);
            Emit(OpCodes.Div);
            MarkLabel(label2);
        }

        internal void Emit_instanceof(TClrType type)
        {
            Emit(OpCodes.Isinst, type);
            Emit(OpCodes.Ldnull);
            Emit(OpCodes.Cgt_Un);
        }

        internal void Emit_if_le_lt_ge_gt(CodeEmitterComparison comp, CodeEmitterLabel label)
        {
            // don't change this Ldc_I4_0 to Ldc_I4(0) because the optimizer recognizes only this specific pattern
            Emit(OpCodes.Ldc_I4_0);
            switch (comp)
            {
                case CodeEmitterComparison.LessOrEqual:
                    EmitBle(label);
                    break;
                case CodeEmitterComparison.LessThan:
                    EmitBlt(label);
                    break;
                case CodeEmitterComparison.GreaterOrEqual:
                    EmitBge(label);
                    break;
                case CodeEmitterComparison.GreaterThan:
                    EmitBgt(label);
                    break;
            }
        }

        private void EmitCmp(TClrType type, OpCode cmp1, OpCode cmp2)
        {
            var value1 = AllocTempLocal(type);
            var value2 = AllocTempLocal(type);
            Emit(OpCodes.Stloc, value2);
            Emit(OpCodes.Stloc, value1);
            Emit(OpCodes.Ldloc, value1);
            Emit(OpCodes.Ldloc, value2);
            Emit(cmp1);
            Emit(OpCodes.Ldloc, value1);
            Emit(OpCodes.Ldloc, value2);
            Emit(cmp2);
            Emit(OpCodes.Sub);
            ReleaseTempLocal(value2);
            ReleaseTempLocal(value1);
        }

        internal void Emit_lcmp()
        {
            EmitCmp(Int64Type, OpCodes.Cgt, OpCodes.Clt);
        }

        internal void Emit_fcmpl()
        {
            EmitCmp(SingleType, OpCodes.Cgt, OpCodes.Clt_Un);
        }

        internal void Emit_fcmpg()
        {
            EmitCmp(SingleType, OpCodes.Cgt_Un, OpCodes.Clt);
        }

        internal void Emit_dcmpl()
        {
            EmitCmp(DoubleType, OpCodes.Cgt, OpCodes.Clt_Un);
        }

        internal void Emit_dcmpg()
        {
            EmitCmp(DoubleType, OpCodes.Cgt_Un, OpCodes.Clt);
        }

        internal void Emit_And_I4(int v)
        {
            EmitLdc_I4(v);
            Emit(OpCodes.And);
        }

        internal void EmitMemoryBarrier()
        {
            EmitPseudoOpCode(CodeType.MemoryBarrier, null);
        }

        internal void EmitTailCallPrevention()
        {
            EmitPseudoOpCode(CodeType.TailCallPrevention, null);
        }

        internal void EmitClearStack()
        {
            EmitPseudoOpCode(CodeType.ClearStack, null);
        }

        internal void EmitMonitorEnter()
        {
            EmitPseudoOpCode(CodeType.MonitorEnter, null);
        }

        internal void EmitMonitorExit()
        {
            EmitPseudoOpCode(CodeType.MonitorExit, null);
        }

    }

}
