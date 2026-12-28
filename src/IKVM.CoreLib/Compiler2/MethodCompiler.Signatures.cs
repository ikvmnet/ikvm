using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Signatures: some values have another form in fields, parameters and results than on the operand stack. A byte is unsigned there, and Java
/// code works with an object where a signature has a value type of .NET or the value type of a ghost interface.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// Gets whether a value has to be converted when it is stored in a field, passed as an argument or returned.
    /// </summary>
    /// <remarks>
    /// This isn't necessary for a byte. .NET cuts off the upper bits itself.
    /// </remarks>
    /// <param name="type"></param>
    /// <returns></returns>
    bool NeedsConversionToSignature(TJvmType type) => !_system.IsUnloadable(type) && !_system.IsPrimitive(type) && (_system.IsGhost(type) || _system.IsNonPrimitiveValueType(type));

    /// <summary>
    /// Gets whether a value has to be converted when it comes from a field, an argument or a call. In addition to those that are converted in
    /// the other direction this is a byte, which gets its sign back.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool NeedsConversionFromSignature(TJvmType type) => _types.GetVerificationType(type).Kind switch
    {
        JvmTypeKind.Byte => true,
        JvmTypeKind.Object => NeedsConversionToSignature(type),
        _ => false,
    };

    /// <summary>
    /// Writes the conversion of the value on top of the stack to the form that it has in a signature, if there is one.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    void EmitConversionToSignature(TCodeEmitter il, TJvmType type)
    {
        if (NeedsConversionToSignature(type))
            _system.EmitConvStackTypeToSignatureType(type, il, type);
    }

    /// <summary>
    /// Writes the conversion of the value on top of the stack from the form that it has in a signature, if there is one.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    void EmitConversionFromSignature(TCodeEmitter il, TJvmType type)
    {
        if (NeedsConversionFromSignature(type))
            _system.EmitConvSignatureTypeToStackType(type, il);
    }

    /// <summary>
    /// Writes what brings the result of a call into the form that Java code works with.
    /// </summary>
    /// <param name="returnType"></param>
    void ConvertResult(TJvmType returnType)
    {
        EmitConversionFromSignature(_il, returnType);
        Round(_types.GetVerificationType(returnType));
    }

    /// <summary>
    /// Gets whether <see cref="ConvertResult"/> writes something, so that the call isn't the last thing that is executed.
    /// </summary>
    /// <param name="returnType"></param>
    /// <returns></returns>
    bool IsResultConverted(TJvmType returnType) => NeedsConversionFromSignature(returnType) || _system.UsesExtendedPrecision && _types.GetVerificationType(returnType).Kind is JvmTypeKind.Float or JvmTypeKind.Double;

}
