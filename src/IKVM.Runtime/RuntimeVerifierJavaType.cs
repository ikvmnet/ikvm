/*
  Copyright (C) 2002-2015 Jeroen Frijters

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
using System.Threading;

using IKVM.CoreLib.CodeAnalysis;

#if IMPORTER || EXPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#endif

namespace IKVM.Runtime
{

    class RuntimeVerifierJavaTypeFactory
    {

        readonly RuntimeContext context;

        internal readonly RuntimeJavaType Null;
        internal readonly RuntimeJavaType Unloadable;

        /// <summary>
        /// The type of "this" in a constructor that has not called another constructor yet.
        /// </summary>
        internal readonly RuntimeJavaType UninitializedThis;

        /// <summary>
        /// The types of <see cref="GetUninitialized"/> by the index of the instruction.
        /// </summary>
        RuntimeJavaType[] uninitialized = [];

        /// <summary>
        /// The types of <see cref="GetReturnAddress"/> by the index of the instruction.
        /// </summary>
        RuntimeJavaType[] returnAddresses = [];

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        /// <exception cref="ArgumentNullException"></exception>
        public RuntimeVerifierJavaTypeFactory(RuntimeContext context)
        {
            this.context = context ?? throw new ArgumentNullException(nameof(context));

            Null = new RuntimeVerifierJavaType(context, "null", JvmTypeKind.Null);
            Unloadable = new RuntimeUnloadableJavaType(context, "<verifier>");
            UninitializedThis = new RuntimeVerifierJavaType(context, "uninitializedThis", JvmTypeKind.UninitializedThis);
        }

        /// <summary>
        /// Gets the type of an object that an instruction 'new' has created, before a constructor has been called on it.
        /// </summary>
        /// <param name="instruction">The index of the instruction.</param>
        /// <returns></returns>
        internal RuntimeJavaType GetUninitialized(int instruction) => GetType(ref uninitialized, "uninitialized", JvmTypeKind.Uninitialized, instruction);

        /// <summary>
        /// Gets the type of the address that 'jsr' pushes for 'ret'.
        /// </summary>
        /// <param name="instruction">The index of the instruction that 'ret' goes on with.</param>
        /// <returns></returns>
        internal RuntimeJavaType GetReturnAddress(int instruction) => GetType(ref returnAddresses, "returnAddress", JvmTypeKind.ReturnAddress, instruction);

        /// <summary>
        /// Gets the type for an instruction. Several threads can compile, and all of them have to get the same one, because the verifier compares
        /// types by reference.
        /// </summary>
        /// <param name="types">Those that have been created so far, by the index of the instruction.</param>
        /// <param name="name"></param>
        /// <param name="kind"></param>
        /// <param name="instruction"></param>
        /// <returns></returns>
        RuntimeJavaType GetType(ref RuntimeJavaType[] types, string name, JvmTypeKind kind, int instruction)
        {
            var known = Volatile.Read(ref types);
            if (instruction < known.Length && known[instruction] is { } type)
                return type;

            lock (this)
            {
                if (instruction >= types.Length)
                {
                    known = new RuntimeJavaType[Math.Max(instruction + 1, types.Length * 2)];
                    types.CopyTo(known, 0);
                    Volatile.Write(ref types, known);
                }

                return types[instruction] ??= new RuntimeVerifierJavaType(context, name, kind, instruction);
            }
        }

    }

    /// <summary>
    /// The type of a value that has no Java type of its own: the null reference, and the values that only the verifier knows.
    /// </summary>
    sealed class RuntimeVerifierJavaType : RuntimeJavaType
    {

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="name"></param>
        /// <param name="kind"></param>
        /// <param name="instruction">The index of the instruction that the type belongs to, if there is one.</param>
        public RuntimeVerifierJavaType(RuntimeContext context, string name, JvmTypeKind kind, int instruction = 0) :
            base(context, TypeFlags.None, RuntimeJavaType.VerifierTypeModifiersHack, name, kind)
        {
            Instruction = instruction;
        }

        /// <summary>
        /// Initializes a new instance for the values that are only said to be of a type.
        /// </summary>
        /// <param name="checkedType"></param>
        public RuntimeVerifierJavaType(RuntimeJavaType checkedType) :
            this(checkedType.Context, checkedType.Name, JvmTypeKind.Object)
        {
            CheckedType = checkedType;
        }

        /// <summary>
        /// Gets the index of the instruction that the type belongs to: the 'new' that has created the object, or the instruction that a return
        /// address leads to.
        /// </summary>
        public int Instruction { get; }

        /// <summary>
        /// Gets the type that the values are said to be of, or <c>null</c> if this is another type of the verifier.
        /// </summary>
        public RuntimeJavaType CheckedType { get; }

        public override string ToString()
        {
            return GetType().Name + "[" + Name + "]";
        }

        internal override RuntimeJavaType BaseTypeWrapper
        {
            get { return null; }
        }

        /// <inheritdoc />
        internal override RuntimeJavaType ElementTypeWrapper => this;

        internal override RuntimeClassLoader ClassLoader => null;

        protected override void LazyPublishMembers()
        {
            throw new InvalidOperationException("LazyPublishMembers called on " + this);
        }

        internal override Type TypeAsTBD
        {
            get
            {
                throw new InvalidOperationException("get_Type called on " + this);
            }
        }

        internal override RuntimeJavaType[] Interfaces
        {
            get
            {
                throw new InvalidOperationException("get_Interfaces called on " + this);
            }
        }

        internal override RuntimeJavaType[] InnerClasses
        {
            get
            {
                throw new InvalidOperationException("get_InnerClasses called on " + this);
            }
        }

        internal override RuntimeJavaType DeclaringTypeWrapper
        {
            get
            {
                throw new InvalidOperationException("get_DeclaringTypeWrapper called on " + this);
            }
        }

        internal override void Finish()
        {
            throw new InvalidOperationException("Finish called on " + this);
        }
    }

}
