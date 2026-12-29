using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// Objects between the instruction new and the call of their constructor. Hardly any instruction may use them yet (JVMS 4.10.2.4).
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// What <see cref="FindLocalsWith"/> has found last.
    /// </summary>
    readonly List<int> _foundLocals = [];

    /// <summary>
    /// Verifies the instruction new.
    /// </summary>
    void CreateObject()
    {
        // in a loop there may still be the last object of the same instruction, and the two would have the same type
        var type = _types.GetUninitialized(_index);
        for (var number = _stackTop; number != 0; number = _stackEntries[number].Below)
            if (_types.IsSame(_stackEntries[number].Type, type))
                throw CreateException("The last object of this instruction is still uninitialized on the operand stack");

        FindLocalsWith(type);
        foreach (var localIndex in _foundLocals)
            SetLocal(localIndex, default);

        Push(type);
    }

    /// <summary>
    /// Verifies the call of a constructor, whose arguments have been popped already. Afterwards every copy of the reference to the object
    /// can be used.
    /// </summary>
    /// <param name="constant">The constant that names the constructor.</param>
    void InitializeObject(RefConstantHandle constant)
    {
        var uninitialized = Pop();
        var initialized = GetInitializedType(constant, uninitialized);
        var isThis = uninitialized.Kind == JvmTypeKind.UninitializedThis;

        // if the constructor throws, the exception handlers can't use the object (ExceptionStackFrame in JVMS 4.10.1.9)
        FindLocalsWith(uninitialized);
        foreach (var localIndex in _foundLocals)
            SetLocal(localIndex, default);

        if (_haveLocalsChanged)
            MergeIntoExceptionHandlers();

        foreach (var localIndex in _foundLocals)
            SetLocal(localIndex, new(initialized, GetInitializedVariable(localIndex, initialized, isThis)));

        ReplaceOnStack(uninitialized, initialized);
        if (isThis)
            _isThisUninitialized = false;
    }

    /// <summary>
    /// Finds the local variables that hold an uninitialized object. Usually there are none, because Java compilers don't store one.
    /// </summary>
    /// <param name="type"></param>
    void FindLocalsWith(in VerificationType<TJvmType> type)
    {
        _foundLocals.Clear();
        for (var i = 0; _hasStoredUninitialized && i < _maxLocals; i++)
            if (_types.IsSame(_locals[i].Type, type))
                _foundLocals.Add(i);
    }

    /// <summary>
    /// Gets the CIL variable for a local variable that holds the object whose constructor has just been called. In .NET the object only exists
    /// now, so it can't have been stored before, except for "this", which is in its argument.
    /// </summary>
    /// <param name="localIndex"></param>
    /// <param name="type"></param>
    /// <param name="isThis"></param>
    /// <returns></returns>
    CilVariable GetInitializedVariable(int localIndex, in VerificationType<TJvmType> type, bool isThis)
    {
        if (isThis && localIndex == 0 && !_code.StoresIntoLocal0)
            return CilVariable.FromParameter(0);

        if (!_assignsVariables)
            return CilVariable.None;

        var variable = _variables.AddWithValue(new(VariableOriginKind.LocalVariable, localIndex), type);
        _initializedVariables.Add(new(_index, variable));
        return variable;
    }

    /// <summary>
    /// Gets the type that an object has after a constructor has been called on it, and throws if it can't be called.
    /// </summary>
    /// <param name="constant">The constant that names the constructor.</param>
    /// <param name="uninitialized">The type of the object before.</param>
    /// <returns></returns>
    VerificationType<TJvmType> GetInitializedType(RefConstantHandle constant, VerificationType<TJvmType> uninitialized)
    {
        var type = _context.GetClass(constant);
        switch (uninitialized.Kind)
        {
            case JvmTypeKind.UninitializedThis:
                if (!_types.IsSameClass(type, _currentClass) && !IsSuperclass(type))
                    throw CreateException("Bad <init> method call: it is neither one of this class nor of its superclass");

                return _types.CurrentClass;

            case JvmTypeKind.Uninitialized:
                if (!_types.IsSameClass(type, _context.GetClass(_code[uninitialized.Instruction].Class)))
                    throw CreateException("Call to wrong <init> method");

                var constructor = _context.GetMethod(constant);
                if (!_context.IsNil(constructor) && _context.IsProtectedInOtherPackage(constructor, type))
                    throw CreateException("Bad access to protected <init> method");

                return _types.GetVerificationType(type);

            default:
                throw CreateException($"Bad operand type when invoking <init>: {GetDisplayName(uninitialized)}");
        }
    }

    /// <summary>
    /// Gets whether a class is the superclass of the current one.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsSuperclass(TJvmType type)
    {
        var superclass = _context.GetBaseType(_currentClass);
        return !_context.IsNil(superclass) && _types.IsSameClass(type, superclass);
    }

}
