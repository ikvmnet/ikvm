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
using IKVM.Attributes;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// A method that calls one stub method in place of every call to it, such as the stub that links a call to a class
/// that could not be loaded when the caller was compiled.
/// </summary>
sealed class RuntimeStubJavaMethod : RuntimeJavaMethod
{

    readonly MethodBase _method;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="declaringType">The type that declares the method.</param>
    /// <param name="name">The name of the method.</param>
    /// <param name="signature">The descriptor of the method.</param>
    /// <param name="returnType">The return type of the method.</param>
    /// <param name="args">The parameter types of the method.</param>
    /// <param name="isStatic">Whether the method is static.</param>
    /// <param name="method">The stub to call.</param>
    internal RuntimeStubJavaMethod(RuntimeJavaType declaringType, string name, string signature, RuntimeJavaType returnType, RuntimeJavaType[] args, bool isStatic, MethodBase method) :
        base(declaringType, name, signature, null, returnType, args, isStatic ? Modifiers.Public | Modifiers.Static : Modifiers.Public, MemberFlags.None)
    {
        _method = method;
    }

    /// <summary>
    /// Emits a call to the stub.
    /// </summary>
    internal override void EmitCall(CodeEmitter ilgen)
    {
        ilgen.Emit(OpCodes.Call, _method);
    }

    /// <summary>
    /// Emits a call to the stub, which makes the virtual call.
    /// </summary>
    internal override void EmitCallvirt(CodeEmitter ilgen)
    {
        ilgen.Emit(OpCodes.Call, _method);
    }

    /// <summary>
    /// Emits a call to the stub, which returns the new object.
    /// </summary>
    internal override void EmitNewobj(CodeEmitter ilgen)
    {
        ilgen.Emit(OpCodes.Call, _method);
    }

}
