/*
  Copyright (C) 2008-2013 Jeroen Frijters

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
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;

namespace IKVM.Runtime.Compiler2;

/// <summary>
/// What is known about a call that may be replaced by something better. The arguments are counted from 0, and the object of an instance method
/// is the first one.
/// </summary>
sealed class IntrinsicContext
{

    readonly IntrinsicArgument<RuntimeJavaType>[] _arguments;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="context"></param>
    /// <param name="emitter"></param>
    /// <param name="caller"></param>
    /// <param name="classFile"></param>
    /// <param name="arguments"></param>
    /// <param name="isExecutedOnce"></param>
    internal IntrinsicContext(RuntimeJavaMethod method, RuntimeByteCodeJavaType.FinishContext context, CodeEmitter emitter, RuntimeJavaMethod caller, ClassFile classFile, IntrinsicArgument<RuntimeJavaType>[] arguments, bool isExecutedOnce)
    {
        Method = method;
        Context = context;
        Emitter = emitter;
        Caller = caller;
        ClassFile = classFile;
        IsExecutedOnce = isExecutedOnce;
        _arguments = arguments;
    }

    /// <summary>
    /// Gets the method that is called.
    /// </summary>
    internal RuntimeJavaMethod Method { get; }

    /// <summary>
    /// Gets the context of the class that contains the call.
    /// </summary>
    internal RuntimeByteCodeJavaType.FinishContext Context { get; }

    /// <summary>
    /// Gets the emitter for what replaces the call.
    /// </summary>
    internal CodeEmitter Emitter { get; }

    /// <summary>
    /// Gets the method that contains the call.
    /// </summary>
    internal RuntimeJavaMethod Caller { get; }

    /// <summary>
    /// Gets the class file that contains the call.
    /// </summary>
    internal ClassFile ClassFile { get; }

    /// <summary>
    /// Gets whether the call can't be executed several times while the calling method runs.
    /// </summary>
    internal bool IsExecutedOnce { get; }

    /// <summary>
    /// Gets the type of an argument: int for the smaller types, and the type of null for null and for an object whose constructor hasn't been
    /// called yet, because that has no type in .NET.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    internal RuntimeJavaType GetArgumentType(int index)
    {
        var type = _arguments[index].Type.Type;
        return type?.Kind switch
        {
            >= JvmTypeKind.Int and <= JvmTypeKind.Short => Context.Context.PrimitiveJavaTypeFactory.INT,
            >= JvmTypeKind.Float and <= JvmTypeKind.Double or JvmTypeKind.Object => type,
            _ => Context.Context.VerifierJavaTypeFactory.Null,
        };
    }

    /// <summary>
    /// Gets the class, if an argument is a class constant, otherwise null.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    internal RuntimeJavaType GetClassConstant(int index) => IsConstant(index, ConstantType.Class, out var constantIndex) ? ClassFile.GetConstantPoolClassType(constantIndex) : null;

    /// <summary>
    /// Gets the text, if an argument is a string constant, otherwise null.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    internal string GetStringConstant(int index) => IsConstant(index, ConstantType.String, out var constantIndex) ? ClassFile.GetConstantPoolConstantString(constantIndex) : null;

    /// <summary>
    /// Gets whether an argument is a constant of a type.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="type"></param>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    bool IsConstant(int index, ConstantType type, out int constantIndex)
    {
        constantIndex = 0;
        if (_arguments[index].Producer is not { OpCode: OpCode.Ldc, IsNumericConstant: false } producer)
            return false;

        constantIndex = producer.ConstantIndex;
        return ClassFile.GetConstantPoolConstantType(constantIndex) == type;
    }

    /// <summary>
    /// Gets the static field, if an argument has just been read from one, otherwise null.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    internal ConstantPoolItemFieldref GetStaticField(int index) => _arguments[index].Producer is { OpCode: OpCode.GetStatic } producer ? ClassFile.GetFieldref((ushort)producer.ConstantIndex) : null;

}
