/*
  Copyright (C) 2002-2014 Jeroen Frijters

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

using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Verification
{

    struct StackState<TJvmVerifierSystem, TJvmType>
        where TJvmVerifierSystem : struct, IJvmVerifierSystem<TJvmType>
        where TJvmType : notnull
    {

        readonly InstructionState<TJvmVerifierSystem, TJvmType>[] _state;
        readonly int _pc;
        int _sp;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="state"></param>
        /// <param name="pc"></param>
        internal StackState(InstructionState<TJvmVerifierSystem, TJvmType>[] state, int pc)
        {
            _state = state;
            _pc = pc;
            _sp = state[_pc].GetStackHeight();
        }

        /// <summary>
        /// Gets the type system.
        /// </summary>
        readonly TJvmVerifierSystem TypeSystem => _state[_pc].TypeSystem;

        internal VerificationType<TJvmType> PeekType()
        {
            if (_sp == 0)
                throw new VerifyException("Unable to pop operand off an empty stack");

            var type = _state[_pc].GetStackByIndex(_sp - 1);
            if (type.IsThis)
                type = type.WithoutFlags();

            return type;
        }

        internal VerificationType<TJvmType> PopAnyType()
        {
            if (_sp == 0)
                throw new VerifyException("Unable to pop operand off an empty stack");

            return InstructionState<TJvmVerifierSystem, TJvmType>.Unwrap(TypeSystem, _state, _state[_pc].GetStackByIndex(--_sp));
        }

        internal VerificationType<TJvmType> PopType(TJvmType baseType)
        {
            return InstructionState<TJvmVerifierSystem, TJvmType>.PopTypeImpl(TypeSystem, baseType, PopAnyType());
        }

        // NOTE this can *not* be used to pop double or long
        internal VerificationType<TJvmType> PopType()
        {
            return InstructionState<TJvmVerifierSystem, TJvmType>.PopTypeImpl(PopAnyType());
        }

        internal void PopInt()
        {
            InstructionState<TJvmVerifierSystem, TJvmType>.PopIntImpl(PopAnyType());
        }

        internal void PopFloat()
        {
            InstructionState<TJvmVerifierSystem, TJvmType>.PopFloatImpl(PopAnyType());
        }

        internal void PopDouble()
        {
            InstructionState<TJvmVerifierSystem, TJvmType>.PopDoubleImpl(PopAnyType());
        }

        internal void PopLong()
        {
            InstructionState<TJvmVerifierSystem, TJvmType>.PopLongImpl(PopAnyType());
        }

        internal VerificationType<TJvmType> PopArrayType()
        {
            return InstructionState<TJvmVerifierSystem, TJvmType>.PopArrayTypeImpl(TypeSystem, PopAnyType());
        }

        /// <summary>
        /// Null or an initialized object reference.
        /// </summary>
        /// <returns></returns>
        internal VerificationType<TJvmType> PopObjectType()
        {
            return InstructionState<TJvmVerifierSystem, TJvmType>.PopObjectTypeImpl(PopAnyType());
        }

        /// <summary>
        /// Null or an initialized object reference derived from <paramref name="baseType"/>.
        /// </summary>
        /// <param name="baseType"></param>
        /// <returns></returns>
        internal VerificationType<TJvmType> PopObjectType(TJvmType baseType)
        {
            return InstructionState<TJvmVerifierSystem, TJvmType>.PopObjectTypeImpl(TypeSystem, baseType, PopObjectType());
        }

    }

}
