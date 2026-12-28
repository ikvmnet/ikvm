using System;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Signatures: some values have another form in fields, parameters and results than on the operand stack. A byte is unsigned there, and Java
/// code works with an object where a signature has a value type of .NET or the value type of a ghost interface.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    #region Types in a signature

    /// <summary>
    /// What <see cref="GetParameterTypes(int)"/> or <see cref="GetParameterTypes(TJvmMethod)"/> has returned last.
    /// </summary>
    readonly ArrayBuilder<TJvmType> _parameterTypes = new();

    /// <summary>
    /// Gets the types of the parameters that a constant names, without the object of an instance method.
    /// </summary>
    /// <param name="constantIndex">The constant for a method, a method type or a call site.</param>
    /// <returns>The types. They are only valid until the next call.</returns>
    ReadOnlySpan<TJvmType> GetParameterTypes(int constantIndex)
    {
        _parameterTypes.Clear();
        var count = _context.GetParameterCount(constantIndex);
        for (var i = 0; i < count; i++)
            _parameterTypes.Add(_context.GetParameterType(constantIndex, i));

        return _parameterTypes.AsSpan();
    }

    /// <summary>
    /// Gets the types of the parameters of a method, without the object of an instance method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns>The types. They are only valid until the next call.</returns>
    ReadOnlySpan<TJvmType> GetParameterTypes(TJvmMethod method)
    {
        _parameterTypes.Clear();
        var count = _context.GetParameterCount(method);
        for (var i = 0; i < count; i++)
            _parameterTypes.Add(_context.GetParameterType(method, i));

        return _parameterTypes.AsSpan();
    }

    /// <summary>
    /// Gets whether one of the types that a constant names can't be loaded now.
    /// </summary>
    /// <param name="constantIndex">The constant for a method, a method type or a call site.</param>
    /// <returns></returns>
    bool HasUnloadableType(int constantIndex) => HasUnloadableType(GetParameterTypes(constantIndex)) || _context.IsUnloadable(_context.GetReturnType(constantIndex));

    /// <summary>
    /// Gets whether one of the types in the signature of a method can't be loaded now.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool HasUnloadableType(TJvmMethod method) => HasUnloadableType(GetParameterTypes(method)) || _context.IsUnloadable(_context.GetReturnType(method));

    /// <summary>
    /// Gets whether one of several types can't be loaded now.
    /// </summary>
    /// <param name="types"></param>
    /// <returns></returns>
    bool HasUnloadableType(ReadOnlySpan<TJvmType> types)
    {
        foreach (var type in types)
            if (_context.IsUnloadable(type))
                return true;

        return false;
    }

    #endregion

    #region Conversions

    /// <summary>
    /// Gets whether a value has to be converted when it is stored in a field, passed as an argument or returned.
    /// </summary>
    /// <remarks>
    /// This isn't necessary for a byte. .NET cuts off the upper bits itself.
    /// </remarks>
    /// <param name="type"></param>
    /// <returns></returns>
    bool NeedsConversionToSignature(TJvmType type) => !_context.IsUnloadable(type) && !_context.IsPrimitive(type) && (_context.IsGhost(type) || _context.IsNonPrimitiveValueType(type));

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
    void EmitConversionToSignature(TCilGenerator il, TJvmType type)
    {
        if (NeedsConversionToSignature(type))
            _context.EmitConvStackTypeToSignatureType(type, il);
    }

    /// <summary>
    /// Writes the conversion of the value on top of the stack from the form that it has in a signature, if there is one.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    void EmitConversionFromSignature(TCilGenerator il, TJvmType type)
    {
        if (NeedsConversionFromSignature(type))
            _context.EmitConvSignatureTypeToStackType(type, il);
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
    bool IsResultConverted(TJvmType returnType) => NeedsConversionFromSignature(returnType) || _context.UsesExtendedPrecision && _types.GetVerificationType(returnType).Kind is JvmTypeKind.Float or JvmTypeKind.Double;

    #endregion

}
