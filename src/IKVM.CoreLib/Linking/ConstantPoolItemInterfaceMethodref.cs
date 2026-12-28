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

using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Linking
{

    internal sealed class ConstantPoolItemInterfaceMethodref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> : ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmType : notnull
        where TJvmMember : class
        where TJvmField : class, TJvmMember
        where TJvmMethod : class, TJvmMember
    {

        /// <summary>
        /// initializes a new instance.
        /// </summary>
        /// <param name="classFile"></param>
        /// <param name="data"></param>
        public ConstantPoolItemInterfaceMethodref(ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, InterfaceMethodrefConstantData data) :
            base(classFile, data.Class, data.NameAndType)
        {

        }

        /// <inheritdoc />
        public override void Link(TJvmType thisType, LoadMode mode)
        {
            base.Link(thisType, mode);

            var wrapper = GetClassType();
            var ts = ClassFile.TypeSystem;
            if (ts.IsNil(wrapper) == false)
            {

                if (!ts.IsUnloadable(wrapper))
                    _method = ts.GetInterfaceMethod(wrapper, Name, Signature);

                // NOTE vmspec 5.4.3.4 clearly states that an interfacemethod may also refer to a method in Object
                _method ??= ts.GetMethod(ts.TypeOfJavaLangObject, Name, Signature, false);

                if (_method != null)
                    ts.EnsureLinked(_method, mode);
            }
        }

    }

}
