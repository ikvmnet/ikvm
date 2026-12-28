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

using IKVM.ByteCode;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Linking
{

    /// <summary>
    /// Type-model representation of a methodref or interfaceref constant.
    /// </summary>
    internal class ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> : ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmType : notnull
        where TJvmMember : class
        where TJvmField : class, TJvmMember
        where TJvmMethod : class, TJvmMember
    {

        TJvmType[]? _argTypeWrappers;
        TJvmType? _retTypeWrapper;
        protected TJvmMethod? _method;
        protected TJvmMethod? _invokespecialMethod;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="classFile"></param>
        /// <param name="clazz"></param>
        /// <param name="nameAndTypeIndex"></param>
        public ConstantPoolItemMI(ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, ClassConstantHandle clazz, NameAndTypeConstantHandle nameAndTypeIndex) :
            base(classFile, clazz, nameAndTypeIndex)
        {

        }

        /// <inheritdoc />
        protected override void Validate(string name, string descriptor, int majorVersion)
        {
            if (!ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>.IsValidMethodDescriptor(descriptor))
                throw new ClassFormatException("Method {0} has invalid signature {1}", name, descriptor);

            if (!ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>.IsValidMethodName(name, new ClassFormatVersion((ushort)majorVersion, 0)))
            {
                if (!ReferenceEquals(name, StringConstants.INIT))
                    throw new ClassFormatException("Invalid method name \"{0}\"", name);

                if (!descriptor.EndsWith("V"))
                    throw new ClassFormatException("Method {0} has invalid signature {1}", name, descriptor);
            }
        }

        /// <inheritdoc />
        public override void Link(TJvmType thisType, LoadMode mode)
        {
            base.Link(thisType, mode);

            lock (this)
                if (_argTypeWrappers != null)
                    return;

            var ts = ClassFile.TypeSystem;

            var args = ts.GetArgTypeListFromSignature(thisType, Signature, mode);
            var ret = ts.GetReturnTypeFromSignature(thisType, Signature, mode);

            lock (this)
            {
                if (_argTypeWrappers == null)
                {
                    _argTypeWrappers = args;
                    _retTypeWrapper = ret;
                }
            }
        }

        public TJvmType[]? GetArgTypes()
        {
            return _argTypeWrappers;
        }

        public TJvmType? GetRetType()
        {
            return _retTypeWrapper;
        }

        public TJvmMethod? GetMethod()
        {
            return _method;
        }

        public TJvmMethod? GetMethodForInvokespecial()
        {
            return _invokespecialMethod ?? _method;
        }

        /// <inheritdoc />
        public override TJvmMember? GetMember()
        {
            return _method;
        }

    }

}
