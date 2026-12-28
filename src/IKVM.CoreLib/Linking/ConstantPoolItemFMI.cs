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
    /// Type-model representation of a field, method or interface reference.
    /// </summary>
    internal abstract class ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> : ConstantPoolItem<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmType : notnull
        where TJvmMember : class
        where TJvmField : class, TJvmMember
        where TJvmMethod : class, TJvmMember
    {

        readonly ClassConstantHandle _clazzHandle;
        readonly NameAndTypeConstantHandle _nameAndTypeHandle;

        ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _clazz;
        string _name;
        string _descriptor;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="classFile"></param>
        /// <param name="clazz"></param>
        /// <param name="nameAndType"></param>
        public ConstantPoolItemFMI(ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, ClassConstantHandle clazz, NameAndTypeConstantHandle nameAndType) :
            base(classFile)
        {
            _clazzHandle = clazz;
            _nameAndTypeHandle = nameAndType;
        }

        /// <inheritdoc />
        public override void Resolve()
        {
            var name_and_type = (ConstantPoolItemNameAndType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>)ClassFile.GetConstantPoolItem(_nameAndTypeHandle);

            _clazz = (ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>)ClassFile.GetConstantPoolItem(_clazzHandle);
            // if the constant pool items referred to were strings, GetConstantPoolItem returns null
            if (name_and_type == null || _clazz == null)
                throw new ClassFormatException("Bad index in constant pool");

            _name = string.Intern(ClassFile.GetConstantPoolUtf8String(name_and_type._nameHandle));
            _descriptor = ClassFile.GetConstantPoolUtf8String(name_and_type._descriptorHandle);
            Validate(_name, _descriptor, ClassFile.MajorVersion);
            _descriptor = string.Intern(_descriptor.Replace('/', '.'));
        }

        /// <summary>
        /// Validates the name and descriptor in accordance with the specified major version.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="descriptor"></param>
        /// <param name="majorVersion"></param>
        protected abstract void Validate(string name, string descriptor, int majorVersion);

        /// <inheritdoc />
        public override void MarkLinkRequired()
        {
            _clazz.MarkLinkRequired();
        }

        /// <inheritdoc />
        public override void Link(TJvmType thisType, LoadMode mode)
        {
            _clazz.Link(thisType, mode);
        }

        /// <summary>
        /// Gets the name of the field, method or interface.
        /// </summary>
        public string Name => _name;

        /// <summary>
        /// Gets the signature of the field, method or interface.
        /// </summary>
        public string Signature => _descriptor;

        /// <summary>
        /// Gets the class of the field, method or interface.
        /// </summary>
        public string Class => _clazz.Name;

        public TJvmType GetClassType() => _clazz.GetClassType();

        public abstract TJvmMember? GetMember();

    }

}
