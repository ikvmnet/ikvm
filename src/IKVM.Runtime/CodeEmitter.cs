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
using System.Diagnostics.SymbolStore;
using System.Diagnostics;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    class CodeEmitterFactory
    {

        readonly RuntimeContext context;

        MethodInfo objectToString;
        MethodInfo verboseCastFailure;
        MethodInfo monitorEnter;
        MethodInfo monitorExit;
        MethodInfo memoryBarrier;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        public CodeEmitterFactory(RuntimeContext context)
        {
            this.context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public MethodInfo ObjectToStringMethod => objectToString ??= context.Types.Object.GetMethod("ToString", BindingFlags.Public | BindingFlags.Instance, null, [], null);

        // read once, because the method is wanted for every checkcast and is usually null, which the field cannot cache
        readonly bool verboseCast = JVM.SafeGetEnvironmentVariable("IKVM_VERBOSE_CAST") != null;

        public MethodInfo VerboseCastFailureMethod => verboseCast ? verboseCastFailure ??= context.ByteCodeHelperMethods.VerboseCastFailure : null;

        public MethodInfo MonitorEnterMethod => monitorEnter ??= context.Resolver.ResolveCoreType(typeof(System.Threading.Monitor).FullName).AsReflection().GetMethod("Enter", BindingFlags.Public | BindingFlags.Static, null, [context.Types.Object], null);

        public MethodInfo MonitorExitMethod => monitorExit ??= context.Resolver.ResolveCoreType(typeof(System.Threading.Monitor).FullName).AsReflection().GetMethod("Exit", BindingFlags.Public | BindingFlags.Static, null, [context.Types.Object], null);

        public MethodInfo MemoryBarrierMethod => memoryBarrier ??= context.Resolver.ResolveCoreType(typeof(System.Threading.Thread).FullName).GetMethod("MemoryBarrier", []).AsReflection();

        /// <summary>
        /// Creates a new instance.
        /// </summary>
        /// <param name="mb"></param>
        /// <returns></returns>
        public CodeEmitter Create(MethodBuilder mb)
        {
            return new CodeEmitter(context, mb.GetILGenerator());
        }

#if IMPORTER == false

        /// <summary>
        /// Creates a new instance.
        /// </summary>
        /// <param name="dm"></param>
        /// <returns></returns>
        public CodeEmitter Create(DynamicMethod dm)
        {
            return new CodeEmitter(context, dm.GetILGenerator());
        }

#endif

    }

    sealed class CodeEmitter
    {

        readonly RuntimeContext context;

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

        ILGenerator ilgen_real;
        IKVM.Attributes.LineNumberTableAttribute.LineNumberWriter linenums;
        CodeEmitterLocal[] tempLocals; // allocated when first used
        ISymbolDocumentWriter symbols;
        List<OpCodeWrapper> code = TakeCachedCode();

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
            code = new List<OpCodeWrapper>();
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

        struct OpCodeWrapper
        {

            internal readonly CodeType pseudo;
            internal readonly OpCode opcode;
            readonly object data;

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

            internal CodeEmitterLocal Local => (CodeEmitterLocal)data;

            internal bool MatchLocal(OpCodeWrapper other) => data == other.data;

            internal byte ValueByte => (byte)data;

            internal short ValueInt16 => (short)data;

            internal int ValueInt32 => (int)data;

            internal long ValueInt64 => (long)data;

            internal Type Type => (Type)data;

            internal void RealEmit(int ilOffset, CodeEmitter codeEmitter, ref int lineNumber)
            {
                if (pseudo == CodeType.OpCode)
                {
                    if (lineNumber != -1)
                    {
                        codeEmitter.linenums ??= new IKVM.Attributes.LineNumberTableAttribute.LineNumberWriter(32);
                        codeEmitter.linenums.AddMapping(ilOffset, lineNumber);
                        lineNumber = -1;
                    }

                    codeEmitter.RealEmitOpCode(opcode, data);
                }
                else if (pseudo == CodeType.LineNumber)
                {
                    lineNumber = (int)data;
                }
                else
                {
                    codeEmitter.RealEmitPseudoOpCode(ilOffset, pseudo, data);
                }
            }

            /// <inheritdoc />
            public override readonly string ToString() => pseudo == CodeType.OpCode ? opcode.ToString() + " " + data : pseudo.ToString() + " " + data;

        }

        sealed class CalliWrapper
        {

            internal readonly CallingConvention unmanagedCallConv;
            internal readonly Type returnType;
            internal readonly Type[] parameterTypes;

            internal CalliWrapper(CallingConvention unmanagedCallConv, Type returnType, Type[] parameterTypes)
            {
                this.unmanagedCallConv = unmanagedCallConv;
                this.returnType = returnType;
                this.parameterTypes = parameterTypes == null ? null : (Type[])parameterTypes.Clone();
            }

        }

        sealed class ManagedCalliWrapper
        {

            internal readonly CallingConventions callConv;
            internal readonly Type returnType;
            internal readonly Type[] parameterTypes;
            internal readonly Type[] optionalParameterTypes;

            internal ManagedCalliWrapper(CallingConventions callConv, Type returnType, Type[] parameterTypes, Type[] optionalParameterTypes)
            {
                this.callConv = callConv;
                this.returnType = returnType;
                this.parameterTypes = parameterTypes == null ? null : (Type[])parameterTypes.Clone();
                this.optionalParameterTypes = optionalParameterTypes == null ? null : (Type[])optionalParameterTypes.Clone();
            }

        }

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="ilgen"></param>
        public CodeEmitter(RuntimeContext context, ILGenerator ilgen)
        {
            this.context = context;
            this.ilgen_real = ilgen;
        }

        /// <summary>
        /// Gets the <see cref="RuntimeContext"/> that hosts this code emitter.
        /// </summary>
        public RuntimeContext Context => context;

        private void EmitPseudoOpCode(CodeType type, object data)
        {
            code.Add(new OpCodeWrapper(type, data));
        }

        private void EmitOpCode(OpCode opcode, object arg)
        {
            code.Add(new OpCodeWrapper(opcode, arg));
        }

        private void RealEmitPseudoOpCode(int ilOffset, CodeType type, object data)
        {
            switch (type)
            {
                case CodeType.BeginScope:
                    ilgen_real.BeginScope();
                    break;
                case CodeType.EndScope:
                    ilgen_real.EndScope();
                    break;
                case CodeType.DeclareLocal:
                    ((CodeEmitterLocal)data).Declare(ilgen_real);
                    break;
                case CodeType.ReleaseTempLocal:
                    break;
                case CodeType.SequencePoint:
                    // MarkSequencePoint does not exist in Core, but does exist in Framework and IKVM.Reflection
#if NETFRAMEWORK || IMPORTER
                    if (symbols != null)
                        ilgen_real.MarkSequencePoint(symbols, (int)data, 0, (int)data + 1, 0);
#endif
                    // we emit a nop to make sure we always have an instruction associated with the sequence point
                    ilgen_real.Emit(OpCodes.Nop);
                    break;
                case CodeType.Label:
                    ilgen_real.MarkLabel(((CodeEmitterLabel)data).Label);
                    break;
                case CodeType.BeginExceptionBlock:
                    ilgen_real.BeginExceptionBlock();
                    break;
                case CodeType.BeginCatchBlock:
                    ilgen_real.BeginCatchBlock((Type)data);
                    break;
                case CodeType.BeginFaultBlock:
                    ilgen_real.BeginFaultBlock();
                    break;
                case CodeType.BeginFinallyBlock:
                    ilgen_real.BeginFinallyBlock();
                    break;
                case CodeType.EndExceptionBlock:
                    ilgen_real.EndExceptionBlock();
                    ilgen_real.Emit(OpCodes.Br_S, (sbyte)-2); // bogus target of implicit leave
                    break;
                case CodeType.MemoryBarrier:
                    ilgen_real.Emit(OpCodes.Call, context.CodeEmitterFactory.MemoryBarrierMethod);
                    break;
                case CodeType.MonitorEnter:
                    ilgen_real.Emit(OpCodes.Call, context.CodeEmitterFactory.MonitorEnterMethod);
                    break;
                case CodeType.MonitorExit:
                    ilgen_real.Emit(OpCodes.Call, context.CodeEmitterFactory.MonitorExitMethod);
                    break;
                case CodeType.TailCallPrevention:
                    ilgen_real.Emit(OpCodes.Ldnull);
                    ilgen_real.Emit(OpCodes.Pop);
                    break;
                case CodeType.ClearStack:
                    ilgen_real.Emit(OpCodes.Leave_S, (byte)0);
                    break;
                default:
                    throw new InvalidOperationException();
            }
        }

        /// <summary>
        /// Emits the real OpCode into the underlying IL generator.
        /// </summary>
        /// <param name="opcode"></param>
        /// <param name="arg"></param>
        /// <exception cref="InvalidOperationException"></exception>
        void RealEmitOpCode(OpCode opcode, object arg)
        {
            if (arg == null)
            {
                ilgen_real.Emit(opcode);
            }
            else if (arg is int ina)
            {
                ilgen_real.Emit(opcode, ina);
            }
            else if (arg is long l)
            {
                ilgen_real.Emit(opcode, l);
            }
            else if (arg is MethodInfo mi)
            {
                ilgen_real.Emit(opcode, mi);
            }
            else if (arg is ConstructorInfo ci)
            {
                ilgen_real.Emit(opcode, ci);
            }
            else if (arg is FieldInfo fi)
            {
                ilgen_real.Emit(opcode, fi);
            }
            else if (arg is sbyte sby)
            {
                ilgen_real.Emit(opcode, sby);
            }
            else if (arg is byte by)
            {
                ilgen_real.Emit(opcode, by);
            }
            else if (arg is short sh)
            {
                ilgen_real.Emit(opcode, sh);
            }
            else if (arg is float f)
            {
                ilgen_real.Emit(opcode, f);
            }
            else if (arg is double d)
            {
                ilgen_real.Emit(opcode, d);
            }
            else if (arg is string s)
            {
                ilgen_real.Emit(opcode, s);
            }
            else if (arg is Type type)
            {
                ilgen_real.Emit(opcode, type);
            }
            else if (arg is CodeEmitterLocal local)
            {
                local.Emit(ilgen_real, opcode);
            }
            else if (arg is CodeEmitterLabel label)
            {
                ilgen_real.Emit(opcode, label.Label);
            }
            else if (arg is CodeEmitterLabel[] labels)
            {
                var real = new Label[labels.Length];
                for (int i = 0; i < labels.Length; i++)
                    real[i] = labels[i].Label;

                ilgen_real.Emit(opcode, real);
            }
            else if (arg is ManagedCalliWrapper margs)
            {
                ilgen_real.EmitCalli(opcode, margs.callConv, margs.returnType, margs.parameterTypes, margs.optionalParameterTypes);
            }
            else if (arg is CalliWrapper args)
            {
                ilgen_real.EmitCalli(opcode, args.unmanagedCallConv, args.returnType, args.parameterTypes);
            }
            else
            {
                throw new InvalidOperationException();
            }
        }

        void OptimizePatterns()
        {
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
                else if (MatchCompare(i, OpCodes.Cgt, OpCodes.Clt_Un, context.Types.Double)     // dcmpl
                    || MatchCompare(i, OpCodes.Cgt, OpCodes.Clt_Un, context.Types.Single))      // fcmpl
                {
                    PatchCompare(i, OpCodes.Ble_Un, OpCodes.Blt_Un, OpCodes.Bge, OpCodes.Bgt);
                }
                else if (MatchCompare(i, OpCodes.Cgt_Un, OpCodes.Clt, context.Types.Double)     // dcmpg
                    || MatchCompare(i, OpCodes.Cgt_Un, OpCodes.Clt, context.Types.Single))      // fcmpg
                {
                    PatchCompare(i, OpCodes.Ble, OpCodes.Blt, OpCodes.Bge_Un, OpCodes.Bgt_Un);
                }
                else if (MatchCompare(i, OpCodes.Cgt, OpCodes.Clt, context.Types.Int64))        // lcmp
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
                    && code[i + 1].opcode == OpCodes.Unbox && code[i + 1].Type == code[i].Type)
                {
                    CodeEmitterLocal local = new CodeEmitterLocal(code[i].Type);
                    code[i] = new OpCodeWrapper(OpCodes.Stloc, local);
                    code[i + 1] = new OpCodeWrapper(OpCodes.Ldloca, local);
                }
                else if (i < code.Count - 13
                    && code[i + 0].opcode == OpCodes.Box
                    && code[i + 1].opcode == OpCodes.Dup
                    && code[i + 2].opcode == OpCodes.Brtrue
                    && code[i + 3].opcode == OpCodes.Pop
                    && code[i + 4].opcode == OpCodes.Ldloca && code[i + 4].Local.LocalType == code[i + 0].Type
                    && code[i + 5].opcode == OpCodes.Initobj && code[i + 5].Type == code[i + 0].Type
                    && code[i + 6].opcode == OpCodes.Ldloc && code[i + 6].Local == code[i + 4].Local
                    && code[i + 7].pseudo == CodeType.ReleaseTempLocal && code[i + 7].Local == code[i + 6].Local
                    && code[i + 8].opcode == OpCodes.Br
                    && code[i + 9].pseudo == CodeType.Label && code[i + 9].MatchLabel(code[i + 2]) && code[i + 9].Label.Temp == 1
                    && code[i + 10].opcode == OpCodes.Unbox && code[i + 10].Type == code[i + 0].Type
                    && code[i + 11].opcode == OpCodes.Ldobj && code[i + 11].Type == code[i + 0].Type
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

        bool MatchCompare(int index, OpCode cmp1, OpCode cmp2, Type type)
        {
            return code[index].opcode == OpCodes.Stloc && code[index].Local.LocalType == type
                && code[index + 1].opcode == OpCodes.Stloc && code[index + 1].Local.LocalType == type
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
            if (code[index + 11].opcode == OpCodes.Brtrue)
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

        internal void DoEmit()
        {
            OptimizePatterns();
            CLRv4_x64_JIT_Workaround();
            RemoveRedundantMemoryBarriers();

#if IMPORTER
            OptimizeEncodings();
#endif

            int ilOffset = 0;
            int lineNumber = -1;
            for (int i = 0; i < code.Count; i++)
            {
                code[i].RealEmit(ilOffset, this, ref lineNumber);
                ilOffset = ilgen_real.ILOffset;
            }

            CacheCode();
        }

        internal void DefineSymbolDocument(ModuleBuilder module, string url, Guid language, Guid languageVendor, Guid documentType)
        {
#if NETFRAMEWORK || IMPORTER
            symbols = module.DefineDocument(url, language, languageVendor, documentType);
#endif
        }

        internal CodeEmitterLocal UnsafeAllocTempLocal(Type type)
        {
            tempLocals ??= new CodeEmitterLocal[32];

            int free = -1;
            for (int i = 0; i < tempLocals.Length; i++)
            {
                CodeEmitterLocal lb = tempLocals[i];
                if (lb == null)
                {
                    if (free == -1)
                    {
                        free = i;
                    }
                }
                else if (lb.LocalType == type)
                {
                    return lb;
                }
            }
            CodeEmitterLocal lb1 = DeclareLocal(type);
            if (free != -1)
            {
                tempLocals[free] = lb1;
            }
            return lb1;
        }

        internal CodeEmitterLocal AllocTempLocal(Type type)
        {
            if (tempLocals != null)
            {
                for (int i = 0; i < tempLocals.Length; i++)
                {
                    var lb = tempLocals[i];
                    if (lb != null && lb.LocalType == type)
                    {
                        tempLocals[i] = null;
                        return lb;
                    }
                }
            }

            return new CodeEmitterLocal(type);
        }

        internal void ReleaseTempLocal(CodeEmitterLocal lb)
        {
            EmitPseudoOpCode(CodeType.ReleaseTempLocal, lb);

            tempLocals ??= new CodeEmitterLocal[32];
            for (int i = 0; i < tempLocals.Length; i++)
            {
                if (tempLocals[i] == null)
                {
                    tempLocals[i] = lb;
                    break;
                }
            }
        }

        internal void BeginCatchBlock(Type exceptionType)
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

        internal CodeEmitterLocal DeclareLocal(Type localType)
        {
            var local = new CodeEmitterLocal(localType);
            EmitPseudoOpCode(CodeType.DeclareLocal, local);
            return local;
        }

        internal CodeEmitterLabel DefineLabel()
        {
            return new CodeEmitterLabel(ilgen_real.DefineLabel());
        }

        internal void Emit(OpCode opcode)
        {
            EmitOpCode(opcode, null);
        }

        internal void EmitUnaligned(byte alignment)
        {
            EmitOpCode(OpCodes.Unaligned, alignment);
        }

        internal void Emit(OpCode opcode, MethodBase mb)
        {
            EmitOpCode(opcode, mb);
        }

        internal void EmitLdc_R8(double arg)
        {
            EmitOpCode(OpCodes.Ldc_R8, arg);
        }

        internal void Emit(OpCode opcode, FieldInfo field)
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

        internal void Emit(OpCode opcode, Type cls)
        {
            EmitOpCode(opcode, cls);
        }

        internal void EmitCalli(OpCode opcode, CallingConvention unmanagedCallConv, Type returnType, Type[] parameterTypes)
        {
            EmitOpCode(opcode, new CalliWrapper(unmanagedCallConv, returnType, parameterTypes));
        }

        internal void EmitCalli(OpCode opcode, CallingConventions unmanagedCallConv, Type returnType, Type[] parameterTypes, Type[] optionalParameterTypes)
        {
            EmitOpCode(opcode, new ManagedCalliWrapper(unmanagedCallConv, returnType, parameterTypes, optionalParameterTypes));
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

        internal void ThrowException(Type excType)
        {
            Emit(OpCodes.Newobj, excType.GetConstructor(Type.EmptyTypes));
            Emit(OpCodes.Throw);
        }

        internal void SetLineNumber(ushort line)
        {
#if NETFRAMEWORK || IMPORTER
            if (symbols != null)
                EmitPseudoOpCode(CodeType.SequencePoint, (int)line);
#endif

            EmitPseudoOpCode(CodeType.LineNumber, (int)line);
        }

        internal byte[] GetLineNumberTable()
        {
            return linenums == null ? null : linenums.ToArray();
        }

#if IMPORTER

        internal void EmitLineNumberTable(MethodBuilder mb)
        {
            if (linenums != null)
                context.AttributeHelper.SetLineNumberTable(mb, linenums);
        }

#endif

        internal void EmitThrow(string dottedClassName)
        {
            var exception = context.ClassLoaderFactory.GetBootstrapClassLoader().LoadClassByName(dottedClassName);
            var mw = exception.GetMethod("<init>", "()V", false);
            mw.Link();
            mw.EmitNewobj(this);
            Emit(OpCodes.Throw);
        }

        internal void EmitThrow(string dottedClassName, string message)
        {
            var exception = context.ClassLoaderFactory.GetBootstrapClassLoader().LoadClassByName(dottedClassName);
            Emit(OpCodes.Ldstr, message);
            var mw = exception.GetMethod("<init>", "(Ljava.lang.String;)V", false);
            mw.Link();
            mw.EmitNewobj(this);
            Emit(OpCodes.Throw);
        }

        internal void EmitNullCheck()
        {
            // I think this is the most efficient way to generate a NullReferenceException if the reference is null
            Emit(OpCodes.Ldvirtftn, context.CodeEmitterFactory.ObjectToStringMethod);
            Emit(OpCodes.Pop);
        }

        internal void EmitCastclass(Type type)
        {
            if (context.CodeEmitterFactory.VerboseCastFailureMethod != null)
            {
                var lb = DeclareLocal(context.Types.Object);
                Emit(OpCodes.Stloc, lb);
                Emit(OpCodes.Ldloc, lb);
                Emit(OpCodes.Isinst, type);
                Emit(OpCodes.Dup);
                var ok = DefineLabel();
                EmitBrtrue(ok);
                Emit(OpCodes.Ldloc, lb);
                EmitBrfalse(ok);    // handle null
                Emit(OpCodes.Ldtoken, type);
                Emit(OpCodes.Ldloc, lb);
                Emit(OpCodes.Call, context.CodeEmitterFactory.VerboseCastFailureMethod);
                MarkLabel(ok);
            }
            else
            {
                Emit(OpCodes.Castclass, type);
            }
        }

        // This is basically the same as Castclass, except that it
        // throws an IncompatibleClassChangeError on failure.
        internal void EmitAssertType(Type type)
        {
            var isnull = DefineLabel();
            Emit(OpCodes.Dup);
            EmitBrfalse(isnull);
            Emit(OpCodes.Isinst, type);
            Emit(OpCodes.Dup);
            var ok = DefineLabel();
            EmitBrtrue(ok);
            EmitThrow("java.lang.IncompatibleClassChangeError");
            MarkLabel(isnull);
            Emit(OpCodes.Pop);
            Emit(OpCodes.Ldnull);
            MarkLabel(ok);
        }

        internal void EmitUnboxSpecial(Type type)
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

        internal void Emit_instanceof(Type type)
        {
            Emit(OpCodes.Isinst, type);
            Emit(OpCodes.Ldnull);
            Emit(OpCodes.Cgt_Un);
        }

        internal enum Comparison
        {
            LessOrEqual,
            LessThan,
            GreaterOrEqual,
            GreaterThan
        }

        internal void Emit_if_le_lt_ge_gt(Comparison comp, CodeEmitterLabel label)
        {
            // don't change this Ldc_I4_0 to Ldc_I4(0) because the optimizer recognizes only this specific pattern
            Emit(OpCodes.Ldc_I4_0);
            switch (comp)
            {
                case Comparison.LessOrEqual:
                    EmitBle(label);
                    break;
                case Comparison.LessThan:
                    EmitBlt(label);
                    break;
                case Comparison.GreaterOrEqual:
                    EmitBge(label);
                    break;
                case Comparison.GreaterThan:
                    EmitBgt(label);
                    break;
            }
        }

        private void EmitCmp(Type type, OpCode cmp1, OpCode cmp2)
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
            EmitCmp(context.Types.Int64, OpCodes.Cgt, OpCodes.Clt);
        }

        internal void Emit_fcmpl()
        {
            EmitCmp(context.Types.Single, OpCodes.Cgt, OpCodes.Clt_Un);
        }

        internal void Emit_fcmpg()
        {
            EmitCmp(context.Types.Single, OpCodes.Cgt_Un, OpCodes.Clt);
        }

        internal void Emit_dcmpl()
        {
            EmitCmp(context.Types.Double, OpCodes.Cgt, OpCodes.Clt_Un);
        }

        internal void Emit_dcmpg()
        {
            EmitCmp(context.Types.Double, OpCodes.Cgt_Un, OpCodes.Clt);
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
