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
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Linking
{

    /// <summary>
    /// Type-model representation of a fieldRef constant.
    /// </summary>
    internal sealed class ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> : ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmType : notnull
        where TJvmMember : class
        where TJvmField : class, TJvmMember
        where TJvmMethod : class, TJvmMember
    {

        TJvmField? _field;
        TJvmType? _fieldJavaType;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="classFile"></param>
        /// <param name="data"></param>
        public ConstantPoolItemFieldref(ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, FieldrefConstantData data) :
            base(classFile, data.Class, data.NameAndType)
        {

        }

        protected override void Validate(string name, string descriptor, int majorVersion)
        {
            if (!ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>.IsValidFieldDescriptor(descriptor))
                throw new ClassFormatException("Invalid field signature \"{0}\"", descriptor);
            if (!ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>.IsValidFieldName(name, new ClassFormatVersion((ushort)majorVersion, 0)))
                throw new ClassFormatException("Invalid field name \"{0}\"", name);
        }

        /// <inheritdoc />
        public override void Link(TJvmType thisType, LoadMode mode)
        {
            base.Link(thisType, mode);

            lock (this)
                if (ClassFile.TypeSystem.IsNil(_fieldJavaType) == false)
                    return;

            var wrapper = GetClassType();
            if (ClassFile.TypeSystem.IsNil(wrapper))
                return;

            var ts = ClassFile.TypeSystem;

            TJvmField? fw = null;
            if (ts.IsUnloadable(wrapper) == false)
            {
                fw = ts.GetField(wrapper, Name, Signature);
                if (fw != null)
                    ts.EnsureLinked(fw, mode);
            }

            var fld = ts.GetFieldTypeFromSignature(thisType, Signature, mode);

            lock (this)
            {
                if (ts.IsNil(_fieldJavaType))
                {
                    _fieldJavaType = fld;
                    _field = fw;
                }
            }
        }

        /// <summary>
        /// Gets the type of the linked field.
        /// </summary>
        /// <returns></returns>
        public TJvmType? GetFieldType()
        {
            return _fieldJavaType;
        }

        /// <summary>
        /// Gets the linked field.
        /// </summary>
        /// <returns></returns>
        public TJvmField? GetField()
        {
            return _field;
        }

        /// <inheritdoc />
        public override TJvmMember? GetMember()
        {
            return _field;
        }

    }

}
