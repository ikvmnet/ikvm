/*
  Copyright (C) 2002-2010 Jeroen Frijters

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
using System.Diagnostics;
using System.Text;

using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Verification;

using LocalVariable = IKVM.ByteCode.Decoding.LocalVariable;

namespace IKVM.Runtime
{

    /// <summary>
    /// The local variables of a method: which one each instruction loads or stores, found by following the stores to the loads
    /// they reach.
    /// </summary>
    /// <typeparam name="TJvmVerifierSystem">The verifier's system, of the method's code info.</typeparam>
    /// <typeparam name="TJvmLinkerSystem">The linker's system, of the class file that declares the method.</typeparam>
    /// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
    /// <typeparam name="TJvmMember">The common representation of JVM fields and methods.</typeparam>
    /// <typeparam name="TJvmField">The representation of a JVM field.</typeparam>
    /// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
    readonly struct LocalVarInfo<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmVerifierSystem : struct, IJvmVerifierSystem<TJvmType>
        where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmType : class
        where TJvmMember : class
        where TJvmField : class, TJvmMember
        where TJvmMethod : class, TJvmMember
    {

        readonly LocalVar<TJvmType>[/*instructionIndex*/] localVars;
        readonly LocalVar<TJvmType>[/*instructionIndex*/][/*localIndex*/] invokespecialLocalVars;
        readonly LocalVar<TJvmType>[/*index*/] allLocalVars;
        readonly LocalVarRange<TJvmType>[] ranges;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="ma"></param>
        /// <param name="method"></param>
        /// <param name="exceptions"></param>
        /// <param name="emitSymbols">Whether debugging symbols are emitted: the locals are then named and merged by the local variable table, and dead stores get one too.</param>
        /// <param name="entryFlags">The reachability of the instructions from the method entry, if the caller has it; it is needed only when symbols are emitted.</param>
        internal LocalVarInfo(CodeInfo<TJvmVerifierSystem, TJvmType> ma, Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, UntangledExceptionTable exceptions, bool emitSymbols, InstructionFlags[] entryFlags = null)
        {
            // with symbols, the stores that reach the instructions also tell which local holds a variable of the table
            var hasVariables = emitSymbols && method.LocalVariableTable.Count > 0;
            var localStoreReaders = FindLocalVariables(ma, method, hasVariables, out var state);

            // now that we've done the code flow analysis, we can do a liveness analysis on the local variables
            var instructions = method.Instructions;
            var localByStoreSite = new Dictionary<long, LocalVar<TJvmType>>();
            var locals = new List<LocalVar<TJvmType>>();

            if (localStoreReaders != null)
                for (int i = 0; i < localStoreReaders.Length; i++)
                    if (localStoreReaders[i] != null)
                        VisitLocalLoads(ma, method, locals, localByStoreSite, localStoreReaders[i], i, emitSymbols);

            // most methods merge no locals
            Dictionary<LocalVar<TJvmType>, LocalVar<TJvmType>> forwarders = null;
            if (emitSymbols)
            {
                var flags = entryFlags ?? MethodAnalyzer.ComputePartialReachability(ma, method.Instructions, exceptions, 0, false);

                // if we're emitting debug info, we need to keep dead stores as well...
                for (int i = 0; i < instructions.Length; i++)
                {
                    if ((flags[i] & InstructionFlags.Reachable) != 0 && IsStoreLocal(instructions[i].NormalizedOpCode))
                    {
                        if (localByStoreSite.ContainsKey(MakeKey(i, instructions[i].NormalizedArg1)) == false)
                        {
                            var v = new LocalVar<TJvmType>();
                            v.local = instructions[i].NormalizedArg1;
                            v.type = ma.GetStackType(i, 0);
                            FindLvtEntry(v, method, i);
                            locals.Add(v);
                            localByStoreSite.Add(MakeKey(i, v.local), v);
                        }
                    }
                }

                // to make the debugging experience better, we have to trust the
                // LocalVariableTable (unless it's clearly bogus) and merge locals
                // together that are the same according to the LVT; without a table no local has a name to merge by
                for (int i = 0; i < locals.Count - 1 && method.LocalVariableTable.Count > 0; i++)
                {
                    for (int j = i + 1; j < locals.Count; j++)
                    {
                        var v1 = locals[i];
                        var v2 = locals[j];

                        if (v1.name != null && v1.name == v2.name && v1.start_pc == v2.start_pc && v1.end_pc == v2.end_pc && v1.local == v2.local) // FIX: Kotlin’s constructor parameters for nested/anonymous classes often share the same LVT name, prevent merging distinct slots (e.g., two "$receiver" params in kotlin)
                        {
                            // no local holds the exception of a fault block, and finding a common type for it would make its
                            // handler a catch block, after the code was patched for a fault block
                            if (v1.type.IsFaultBlockException || v2.type.IsFaultBlockException)
                                continue;

                            // we can only merge if the resulting type is valid (this protects against incorrect
                            // LVT data, but is also needed for constructors, where the uninitialized this is a different
                            // type from the initialized this)
                            var tw = ma.FindCommonBaseType(v1.type, v2.type);
                            if (!tw.IsTop)
                            {
                                v1.isArg |= v2.isArg;
                                v1.type = tw;
                                (forwarders ??= new Dictionary<LocalVar<TJvmType>, LocalVar<TJvmType>>()).Add(v2, v1);
                                locals.RemoveAt(j);
                                j--;
                            }
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < locals.Count - 1; i++)
                {
                    for (int j = i + 1; j < locals.Count; j++)
                    {
                        var v1 = locals[i];
                        var v2 = locals[j];

                        // if the two locals are the same, we merge them, this is a small
                        // optimization, it should *not* be required for correctness.
                        if (v1.local == v2.local && v1.type == v2.type)
                        {
                            v1.isArg |= v2.isArg;
                            (forwarders ??= new Dictionary<LocalVar<TJvmType>, LocalVar<TJvmType>>()).Add(v2, v1);
                            locals.RemoveAt(j);
                            j--;
                        }
                    }
                }
            }

            // a constructor call defines locals only when it initializes an object a local holds, so the table and its
            // rows are created when one does
            LocalVar<TJvmType>[][] invokespecials = null;
            localVars = new LocalVar<TJvmType>[instructions.Length];
            for (int i = 0; i < localVars.Length; i++)
            {
                LocalVar<TJvmType> v = null;
                var opcode = instructions[i].NormalizedOpCode;
                if (localStoreReaders != null && localStoreReaders[i] != null)
                {
                    Debug.Assert(IsLoadLocal(instructions[i].NormalizedOpCode));

                    // lame way to look up the local variable for a load
                    // (by indirecting through a corresponding store)
                    if (localStoreReaders[i].Length > 0)
                        v = localByStoreSite[MakeKey(localStoreReaders[i][0], instructions[i].NormalizedArg1)];
                }
                else if (IsInvokeSpecial(opcode))
                {
                    LocalVar<TJvmType>[] row = null;
                    for (int j = 0; j < method.MaxLocals; j++)
                    {
                        if (localByStoreSite.TryGetValue(MakeKey(i, j), out var local))
                        {
                            row ??= new LocalVar<TJvmType>[method.MaxLocals];
                            row[j] = forwarders != null && forwarders.TryGetValue(local, out var target) ? target : local;
                        }
                    }

                    if (row != null)
                        (invokespecials ??= new LocalVar<TJvmType>[instructions.Length][])[i] = row;
                }
                else if (IsStoreLocal(opcode))
                {
                    // the other store sites are the constructor calls above and the arguments
                    localByStoreSite.TryGetValue(MakeKey(i, instructions[i].NormalizedArg1), out v);
                }

                if (v != null)
                {
                    if (forwarders != null && forwarders.TryGetValue(v, out var fwd))
                        v = fwd;

                    localVars[i] = v;
                }
            }

            invokespecialLocalVars = invokespecials;
            allLocalVars = locals.ToArray();
            ranges = hasVariables ? FindRanges(method, state, localVars, localByStoreSite, forwarders) : [];

            // cleared for the same reason as in Release
            if (state != null)
                Array.Clear(state, 0, state.Length);
        }

        static void FindLvtEntry(LocalVar<TJvmType> lv, Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, int instructionIndex)
        {
            var lvt = method.LocalVariableTable;
            if (lvt.Count > 0)
            {
                var pc = method.Instructions[instructionIndex].PC;
                var nextPC = method.Instructions[instructionIndex + 1].PC;
                var isStore = IsStoreLocal(method.Instructions[instructionIndex].NormalizedOpCode);

                foreach (var e in lvt)
                {
                    // TODO validate the contents of the LVT entry
                    if (e.Slot == lv.local && (e.StartPc <= pc || (e.StartPc == nextPC && isStore)) && e.StartPc + e.Length > pc)
                    {
                        lv.name = method.ClassFile.GetConstantPoolUtf8String(e.Name);
                        lv.start_pc = e.StartPc;
                        lv.end_pc = e.StartPc + e.Length;
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Finds the instructions in which the variables of the local variable table are in scope, and the local that holds
        /// each variable there. An entry of the table has more than one range if its variable moves from one local to another,
        /// because values that no load has in common are kept in different locals, or if it covers instructions that are
        /// repeated, because the code of a subroutine is copied for every call.
        /// </summary>
        /// <param name="method"></param>
        /// <param name="state">The stores that reach each instruction.</param>
        /// <param name="localVars">The local that each instruction loads or stores.</param>
        /// <param name="localByStoreSite">The local of each store, before locals were merged.</param>
        /// <param name="forwarders">The locals that others were merged into, or <c>null</c> if none were merged.</param>
        /// <returns></returns>
        static LocalVarRange<TJvmType>[] FindRanges(Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, FindLocalVarState[] state, LocalVar<TJvmType>[] localVars, Dictionary<long, LocalVar<TJvmType>> localByStoreSite, Dictionary<LocalVar<TJvmType>, LocalVar<TJvmType>> forwarders)
        {
            var instructions = method.Instructions;
            var ranges = new List<LocalVarRange<TJvmType>>();

            foreach (var e in method.LocalVariableTable)
            {
                // an entry for a slot that the method doesn't have says nothing, so its name need not be valid either
                if (e.Slot >= method.MaxLocals)
                    continue;

                // debuggers show 'this' themselves, so the local that a constructor keeps it in gets no name
                var name = method.ClassFile.GetConstantPoolUtf8String(e.Name);
                if (name == "this")
                    continue;

                var start = 0;
                LocalVar<TJvmType> local = null;
                var stores = new FindLocalVarStoreSite();

                // the last instruction only marks the end of the code, where every range ends at the latest; an entry that covers
                // it as well is not valid, and has no range
                for (int i = 0; i < instructions.Length; i++)
                {
                    var next = local;
                    if (instructions[i].PC < e.StartPc || instructions[i].PC >= e.StartPc + e.Length)
                    {
                        next = null;
                        stores = new FindLocalVarStoreSite();
                    }
                    else if (state[i].sites != null && state[i].sites[e.Slot].SameAs(stores) == false)
                    {
                        // most instructions are reached by the same stores as the one before, and unreachable ones by none
                        stores = state[i].sites[e.Slot];
                        next = FindLocal(e, stores.Instructions, local, localByStoreSite, forwarders);
                    }

                    if (next == local)
                        continue;

                    if (local != null)
                        ranges.Add(new LocalVarRange<TJvmType>(name, local, start, i));

                    // NOTE javac (correctly) sets start_pc of the LVT entry to the instruction following the store that first
                    // initializes the local; that store is in the range too
                    var isInitialized = i > 0 && localVars[i - 1] == next && IsStoreLocal(instructions[i - 1].NormalizedOpCode) && instructions[i - 1].PC < e.StartPc;
                    start = isInitialized ? i - 1 : i;
                    local = next;
                }
            }

            return ranges.ToArray();
        }

        /// <summary>
        /// Gets the local that holds a variable where the given stores reach, or <c>null</c> if none does: an argument that is
        /// never loaded has no local, and neither has a value that is always null.
        /// </summary>
        /// <param name="entry">The variable's entry in the local variable table.</param>
        /// <param name="stores"></param>
        /// <param name="current">The local that holds the variable at the instruction before.</param>
        /// <param name="localByStoreSite"></param>
        /// <param name="forwarders"></param>
        /// <returns></returns>
        static LocalVar<TJvmType> FindLocal(LocalVariable entry, int[] stores, LocalVar<TJvmType> current, Dictionary<long, LocalVar<TJvmType>> localByStoreSite, Dictionary<LocalVar<TJvmType>, LocalVar<TJvmType>> forwarders)
        {
            // the stores can be to different locals, but then nothing loads the variable before it is stored again; it stays
            // where it is if possible, and otherwise the local that is named after the entry is preferred
            LocalVar<TJvmType> found = null;
            foreach (var store in stores)
            {
                if (localByStoreSite.TryGetValue(MakeKey(store, entry.Slot), out var local) == false)
                    continue;

                if (forwarders != null && forwarders.TryGetValue(local, out var target))
                    local = target;

                if (local.type.IsNull)
                    continue;

                if (local == current)
                    return local;

                if (found == null || (local.start_pc == entry.StartPc && local.end_pc == entry.StartPc + entry.Length))
                    found = local;
            }

            return found;
        }

        // NOTE for dead stores, this returns null
        internal LocalVar<TJvmType> GetLocalVar(int instructionIndex)
        {
            return localVars[instructionIndex];
        }

        /// <summary>
        /// Gets the locals, by slot, that a constructor call initializes, with <see langword="null"/> for the other
        /// slots; the array is empty if the call initializes none.
        /// </summary>
        /// <param name="instructionIndex"></param>
        /// <returns></returns>
        internal LocalVar<TJvmType>[] GetLocalVarsForInvokeSpecial(int instructionIndex)
        {
            return invokespecialLocalVars?[instructionIndex] ?? [];
        }

        internal LocalVar<TJvmType>[] GetAllLocalVars()
        {
            return allLocalVars;
        }

        /// <summary>
        /// Gets the ranges in which the variables of the local variable table are in scope, in the order of the table. There
        /// are none if no debugging symbols are emitted.
        /// </summary>
        /// <returns></returns>
        internal LocalVarRange<TJvmType>[] GetRanges()
        {
            return ranges;
        }

        /// <summary>
        /// Clears the per-instruction tables once the method is compiled, for the same reason as <see cref="CodeInfo{TJvmVerifierSystem, TJvmType}.Release"/>.
        /// </summary>
        internal void Release()
        {
            if (localVars != null)
                Array.Clear(localVars, 0, localVars.Length);
            if (invokespecialLocalVars != null)
                Array.Clear(invokespecialLocalVars, 0, invokespecialLocalVars.Length);
        }

        static bool IsLoadLocal(NormalizedOpCode bc)
        {
            return bc is
                NormalizedOpCode.Aload or
                NormalizedOpCode.Iload or
                NormalizedOpCode.Lload or
                NormalizedOpCode.Fload or
                NormalizedOpCode.Dload or
                NormalizedOpCode.Iinc or
                NormalizedOpCode.Ret;
        }

        static bool IsStoreLocal(NormalizedOpCode bc)
        {
            return bc is
                NormalizedOpCode.Astore or
                NormalizedOpCode.Istore or
                NormalizedOpCode.Lstore or
                NormalizedOpCode.Fstore or
                NormalizedOpCode.Dstore;
        }

        /// <summary>
        /// Gets whether the instruction is an invokespecial, also in the forms the analyzer gives a call to a missing class
        /// and a call that only the host of an anonymous class may make.
        /// </summary>
        static bool IsInvokeSpecial(NormalizedOpCode bc)
        {
            return bc is
                NormalizedOpCode.InvokeSpecial or
                NormalizedOpCode.DynamicInvokeSpecial or
                NormalizedOpCode.PrivilegedInvokeSpecial;
        }

        struct FindLocalVarState
        {

            internal bool changed;
            internal FindLocalVarStoreSite[] sites;

            internal void Store(int instructionIndex, int localIndex)
            {
                if (sites[localIndex].Count == 1 && sites[localIndex][0] == instructionIndex)
                    return;

                sites = sites.AsSpan().ToArray();
                sites[localIndex] = new FindLocalVarStoreSite();
                sites[localIndex].Add(instructionIndex);
            }

            internal void Merge(FindLocalVarState state)
            {
                // a state that nothing flows to has nothing to add
                if (state.sites == null)
                    return;

                if (sites == null)
                {
                    sites = state.sites;
                    changed = true;
                }
                else if (ReferenceEquals(sites, state.sites) == false)
                {
                    // states share their arrays until a store, so most merges find the same sites and add nothing
                    var dirty = true;
                    for (int i = 0; i < sites.Length; i++)
                    {
                        if (sites[i].SameAs(state.sites[i]))
                            continue;

                        for (int j = 0; j < state.sites[i].Count; j++)
                        {
                            if (!sites[i].Contains(state.sites[i][j]))
                            {
                                if (dirty)
                                {
                                    dirty = false;
                                    sites = sites.AsSpan().ToArray();
                                }

                                sites[i].Add(state.sites[i][j]);
                                changed = true;
                            }
                        }
                    }
                }
            }

            internal FindLocalVarState Copy()
            {
                var copy = new FindLocalVarState();
                copy.sites = sites;
                return copy;
            }

            public override string ToString()
            {
                var sb = new ValueStringBuilder();

                if (sites != null)
                {
                    foreach (var site in sites)
                    {
                        sb.Append('[');

                        for (int i = 0; i < site.Count; i++)
                        {
                            sb.Append(site[i].ToString());
                            sb.Append(", ");
                        }

                        sb.Append(']');
                    }
                }

                return sb.ToString();
            }
        }

        struct FindLocalVarStoreSite
        {

            int[] data;

            internal bool Contains(int instructionIndex)
            {
                if (data != null)
                    for (int i = 0; i < data.Length; i++)
                        if (data[i] == instructionIndex)
                            return true;

                return false;
            }

            internal void Add(int instructionIndex)
            {
                data = data == null ? [instructionIndex] : [.. data, instructionIndex];
            }

            internal readonly int this[int index] => data[index];

            internal readonly int Count => data == null ? 0 : data.Length;

            /// <summary>
            /// Gets whether the other sites are the same array as these, and so hold the same instructions.
            /// </summary>
            /// <param name="other"></param>
            /// <returns></returns>
            internal readonly bool SameAs(FindLocalVarStoreSite other) => ReferenceEquals(data, other.data);

            /// <summary>
            /// Gets the instructions, in the order they were added.
            /// </summary>
            internal readonly int[] Instructions => data ?? [];

        }

        /// <summary>
        /// Finds, for every instruction that loads a local variable, the instructions whose stores it may read, in the
        /// order they are found, or -1 for the argument a local starts out as.
        /// </summary>
        /// <param name="codeInfo"></param>
        /// <param name="method"></param>
        /// <param name="needState">Whether <paramref name="state"/> is needed even if the method loads no local variable.</param>
        /// <param name="state">The stores that reach each instruction, or <c>null</c> if they were not needed.</param>
        /// <returns></returns>
        static int[][] FindLocalVariables(CodeInfo<TJvmVerifierSystem, TJvmType> codeInfo, Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, bool needState, out FindLocalVarState[] state)
        {
            state = null;

            // without a load no store is ever read, so there is nothing to find; this skips the arrays and sweeps of
            // the analysis for methods such as large static initializers
            var hasLoad = false;
            foreach (var instruction in method.Instructions)
            {
                if (IsLoadLocal(instruction.NormalizedOpCode))
                {
                    hasLoad = true;
                    break;
                }
            }

            if (hasLoad == false && needState == false)
                return null;

            state = new FindLocalVarState[method.Instructions.Length];
            state[0].changed = true;
            state[0].sites = new FindLocalVarStoreSite[method.MaxLocals];

            // the map has -1 for the second local of a long or double, which holds no argument of its own
            var argMap = method.ArgMap;
            for (int i = 0; i < argMap.Length; i++)
                if (argMap[i] != -1)
                    state[0].sites[i].Add(-1);

            FlowStoreSites(codeInfo, method, state);

            // the flow is done when no state changes any more, so the state at a load holds every store that reaches it
            var instructions = method.Instructions;
            var localStoreReaders = new int[instructions.Length][];
            for (int i = 0; i < instructions.Length; i++)
                if (state[i].sites != null && IsLoadLocal(instructions[i].NormalizedOpCode) && (instructions[i].NormalizedOpCode != NormalizedOpCode.Aload || !codeInfo.GetRawStackType(i + 1, 0).IsFaultBlockException))
                    localStoreReaders[i] = state[i].sites[instructions[i].NormalizedArg1].Instructions;

            return localStoreReaders;
        }

        /// <summary>
        /// Flows the store sites of the locals through the method, from the instructions whose state is changed until no
        /// state changes any more.
        /// </summary>
        static void FlowStoreSites(CodeInfo<TJvmVerifierSystem, TJvmType> codeInfo, Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, FindLocalVarState[] state)
        {
            var instructions = method.Instructions;
            var exceptions = method.ExceptionTable;
            var maxLocals = method.MaxLocals;

            var done = false;
            while (!done)
            {
                done = true;
                for (int i = 0; i < instructions.Length; i++)
                {
                    if (state[i].changed)
                    {
                        done = false;
                        state[i].changed = false;

                        var curr = state[i].Copy();

                        for (int j = 0; j < exceptions.Length; j++)
                            if (exceptions[j].StartIndex <= i && i < exceptions[j].EndIndex)
                                state[exceptions[j].HandlerIndex].Merge(curr);

                        if (IsStoreLocal(instructions[i].NormalizedOpCode) && (instructions[i].NormalizedOpCode != NormalizedOpCode.Astore || !codeInfo.GetRawStackType(i, 0).IsFaultBlockException))
                        {
                            curr.Store(i, instructions[i].NormalizedArg1);

                            // if this is a store at the end of an exception block,
                            // we need to propagate the new state to the exception handler
                            for (int j = 0; j < exceptions.Length; j++)
                                if (exceptions[j].EndIndex == i + 1)
                                    state[exceptions[j].HandlerIndex].Merge(curr);
                        }

                        if (IsInvokeSpecial(instructions[i].NormalizedOpCode))
                        {
                            var cpi = method.ClassFile.GetMethodref(instructions[i].Arg1);
                            if (ReferenceEquals(cpi.Name, StringConstants.INIT))
                            {
                                var type = codeInfo.GetRawStackType(i, cpi.GetArgTypes().Length);
                                // after we've invoked the constructor, the uninitialized references are now initialized
                                if (type.IsUninitialized)
                                    for (int j = 0; j < maxLocals; j++)
                                        if (codeInfo.GetLocalType(i, j) == type)
                                            curr.Store(i, j);
                            }
                        }
                        else if (instructions[i].NormalizedOpCode == NormalizedOpCode.GotoFinally)
                        {
                            int handler = instructions[i].HandlerIndex;

                            // Normally a store at the end of a try block doesn't affect the handler block,
                            // but in the case of a finally handler it does, so we need to make sure that
                            // we merge here in case the try block ended with a store.
                            state[handler].Merge(curr);

                            // Now we recursively analyse the handler and afterwards merge the endfault locations back to us
                            FindLocalVarState[] handlerState = new FindLocalVarState[instructions.Length];
                            handlerState[handler].Merge(curr);
                            curr = new FindLocalVarState();
                            FlowStoreSites(codeInfo, method, handlerState);

                            // Merge back to the target of our __goto_finally
                            for (int j = 0; j < handlerState.Length; j++)
                            {
                                if (instructions[j].NormalizedOpCode == NormalizedOpCode.Athrow
                                    && codeInfo.HasState(j)
                                    && codeInfo.GetRawStackType(j, 0).IsFaultBlockException
                                    && codeInfo.GetRawStackType(j, 0).Index == handler)
                                {
                                    curr.Merge(handlerState[j]);
                                }
                            }

                            Array.Clear(handlerState, 0, handlerState.Length);
                        }

                        switch (OpCodeMetaData.GetFlowKind(instructions[i].NormalizedOpCode))
                        {
                            case OpCodeFlowControl.Switch:
                                {
                                    for (int j = 0; j < instructions[i].SwitchEntryCount; j++)
                                        state[instructions[i].GetSwitchTargetIndex(j)].Merge(curr);

                                    state[instructions[i].DefaultTarget].Merge(curr);
                                    break;
                                }
                            case OpCodeFlowControl.Branch:
                                state[instructions[i].TargetIndex].Merge(curr);
                                break;
                            case OpCodeFlowControl.ConditionalBranch:
                                state[instructions[i].TargetIndex].Merge(curr);
                                state[i + 1].Merge(curr);
                                break;
                            case OpCodeFlowControl.Return:
                            case OpCodeFlowControl.Throw:
                                break;
                            case OpCodeFlowControl.Next:
                                state[i + 1].Merge(curr);
                                break;
                            default:
                                throw new InvalidOperationException();
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Gets the type that a store leaves in a local, or, for -1, the type of the argument that the local starts out as.
        /// </summary>
        /// <param name="codeInfo"></param>
        /// <param name="method"></param>
        /// <param name="store">The instruction of the store, or -1.</param>
        /// <param name="localIndex"></param>
        /// <returns></returns>
        static VerificationType<TJvmType> GetStoreType(CodeInfo<TJvmVerifierSystem, TJvmType> codeInfo, Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, int store, int localIndex)
        {
            // it's a method argument, it has no initial store, but the type is simply the parameter type
            if (store == -1)
                return codeInfo.GetLocalType(0, localIndex);

            if (IsInvokeSpecial(method.Instructions[store].NormalizedOpCode))
                return codeInfo.GetLocalType(store + 1, localIndex);

            Debug.Assert(IsStoreLocal(method.Instructions[store].NormalizedOpCode));
            return codeInfo.GetStackType(store, 0);
        }

        static void VisitLocalLoads(CodeInfo<TJvmVerifierSystem, TJvmType> codeInfo, Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, List<LocalVar<TJvmType>> locals, Dictionary<long, LocalVar<TJvmType>> localByStoreSite, int[] storeSites, int instructionIndex, bool debug)
        {
            Debug.Assert(IsLoadLocal(method.Instructions[instructionIndex].NormalizedOpCode));

            LocalVar<TJvmType> local = null;
            var localIndex = method.Instructions[instructionIndex].NormalizedArg1;
            var type = storeSites.Length == 0 ? VerificationType<TJvmType>.Null : GetStoreType(codeInfo, method, storeSites[0], localIndex);
            var isArg = false;
            foreach (int store in storeSites)
            {
                isArg |= store == -1;
                type = codeInfo.FindCommonBaseType(type, GetStoreType(codeInfo, method, store, localIndex));

                // we can't have an invalid type, because that would have failed verification earlier
                Debug.Assert(!type.IsTop);

                if (localByStoreSite.TryGetValue(MakeKey(store, localIndex), out var l))
                {
                    if (local == null)
                    {
                        local = l;
                    }
                    else if (local != l)
                    {
                        // If we've already defined a LocalVar and we find another one, then we merge them
                        // together.
                        // This happens for the following code fragment:
                        //
                        // int i = -1;
                        // try { i = 0; for(; ; ) System.out.println(i); } catch(Exception x) {}
                        // try { i = 0; for(; ; ) System.out.println(i); } catch(Exception x) {}
                        // System.out.println(i);
                        //
                        local = MergeLocals(codeInfo, locals, localByStoreSite, local, l);
                    }
                }
            }

            if (local == null)
            {
                local = new LocalVar<TJvmType>();
                local.local = localIndex;
                local.type = type.IsThis ? type.WithoutFlags() : type;
                local.isArg = isArg;

                if (debug)
                    FindLvtEntry(local, method, instructionIndex);

                locals.Add(local);
            }
            else
            {
                local.isArg |= isArg;
                local.type = codeInfo.FindCommonBaseType(local.type, type);
                Debug.Assert(!local.type.IsTop);
            }

            foreach (int store in storeSites)
            {
                if (!localByStoreSite.TryGetValue(MakeKey(store, localIndex), out var v))
                {
                    localByStoreSite[MakeKey(store, localIndex)] = local;
                }
                else if (v != local)
                {
                    local = MergeLocals(codeInfo, locals, localByStoreSite, local, v);
                }
            }
        }

        static long MakeKey(int i, int j)
        {
            return (((long)(uint)i) << 32) + (uint)j;
        }

        static LocalVar<TJvmType> MergeLocals(CodeInfo<TJvmVerifierSystem, TJvmType> codeInfo, List<LocalVar<TJvmType>> locals, Dictionary<long, LocalVar<TJvmType>> localByStoreSite, LocalVar<TJvmType> l1, LocalVar<TJvmType> l2)
        {
            Debug.Assert(l1 != l2);
            Debug.Assert(l1.local == l2.local);

            for (int i = 0; i < locals.Count; i++)
            {
                if (locals[i] == l2)
                {
                    locals.RemoveAt(i);
                    i--;
                }
            }

            var temp = new Dictionary<long, LocalVar<TJvmType>>(localByStoreSite);
            localByStoreSite.Clear();
            foreach (var kv in temp)
                localByStoreSite[kv.Key] = kv.Value == l2 ? l1 : kv.Value;

            l1.isArg |= l2.isArg;
            l1.type = codeInfo.FindCommonBaseType(l1.type, l2.type);
            Debug.Assert(!l1.type.IsTop);

            return l1;
        }
    }

}
