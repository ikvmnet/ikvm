using IKVM.ByteCode;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The instructions that access a field or call a method.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    #region Fields

    /// <summary>
    /// Verifies the access to a field.
    /// </summary>
    /// <param name="instruction"></param>
    void AccessField(in JvmInstruction instruction)
    {
        var constantIndex = instruction.ConstantIndex;
        var type = _types.GetVerificationType(GetTypeOfFieldValue(constantIndex));
        if (_context.IsDisabledAssertionStatus(constantIndex))
            _assertionStatusAccesses.Add(_index);

        var isStore = instruction.StoresField;
        if (isStore)
            CheckStoredValue(type);

        var hasObject = instruction.OpCode is OpCode.GetField or OpCode.PutField;
        if (hasObject)
            CheckFieldObject(constantIndex, isStore);

        if (isStore)
            Pop();

        if (hasObject)
            Pop();

        if (!isStore)
            Push(_types.ToStackType(type));
    }

    /// <summary>
    /// Checks the object whose field is accessed.
    /// </summary>
    /// <param name="constantIndex">The constant that names the field.</param>
    /// <param name="isStore">Whether there is a value above the object on the stack, which will be stored in the field.</param>
    void CheckFieldObject(int constantIndex, bool isStore)
    {
        var type = _context.GetClass(constantIndex);
        if (_types.IsArray(type))
            throw CreateException($"Bad type in constant pool: {_context.GetName(type)} has no fields");

        // a constructor may store into the fields of its own class before it calls another constructor (JVMS 4.9.2)
        var field = _context.GetField(constantIndex);
        var stackIndex = isStore ? 1 : 0;
        if (isStore && Peek(stackIndex).Type.Kind == JvmTypeKind.UninitializedThis && _context.IsSameType(type, _currentClass) && IsDeclaredByCurrentClass(field))
            return;

        var needsOwnObject = !_context.IsNil(field) && _context.IsProtectedInOtherPackage(field, type);
        CheckOperand(stackIndex, needsOwnObject ? _types.CurrentClass : _types.GetVerificationType(type));
    }

    /// <summary>
    /// Gets whether the current class declares a field itself.
    /// </summary>
    /// <param name="field">The field, or nil if there is none.</param>
    /// <returns></returns>
    bool IsDeclaredByCurrentClass(TJvmField? field) => !_context.IsNil(field) && _context.IsSameType(_context.GetDeclaringType(field), _currentClass);

    #endregion

    #region Methods

    /// <summary>
    /// Verifies the call of a method.
    /// </summary>
    /// <param name="instruction"></param>
    void Invoke(in JvmInstruction instruction)
    {
        var constantIndex = instruction.ConstantIndex;
        if (instruction.OpCode == OpCode.InvokeInterface && instruction.InterfaceArgumentSize != 1 + GetArgumentSize(constantIndex))
            throw CreateException("Inconsistent args count operand in invokeinterface");

        CheckArguments(constantIndex);

        // the decoder has made sure that no other instruction calls a constructor
        var isConstructor = instruction.OpCode == OpCode.InvokeSpecial && _context.GetConstantName(constantIndex) == StringConstants.INIT;
        var hasObject = instruction.OpCode != OpCode.InvokeStatic;
        if (hasObject && !isConstructor)
            CheckMethodObject(constantIndex, instruction.OpCode);

        PopArguments(constantIndex);
        if (isConstructor)
        {
            InitializeObject(constantIndex);
            return;
        }

        if (hasObject)
            Pop();

        PushResult(GetTypeOfReturnValue(constantIndex));
    }

    /// <summary>
    /// Verifies invokedynamic. It has arguments and a result, but no class and no object.
    /// </summary>
    /// <param name="instruction"></param>
    void InvokeDynamically(in JvmInstruction instruction)
    {
        CheckArguments(instruction.ConstantIndex);
        PopArguments(instruction.ConstantIndex);
        PushResult(_context.GetReturnType(instruction.ConstantIndex));
    }

    /// <summary>
    /// Gets how much the arguments of a call add to the depth of the operand stack, without the object of an instance method.
    /// </summary>
    /// <param name="constantIndex">The constant that names the method.</param>
    /// <returns></returns>
    int GetArgumentSize(int constantIndex)
    {
        var size = 0;
        for (var i = 0; i < _context.GetParameterCount(constantIndex); i++)
            size += _types.GetVerificationType(_context.GetParameterType(constantIndex, i)).Size;

        return size;
    }

    /// <summary>
    /// Checks the arguments of a call. The last one is on top of the stack.
    /// </summary>
    /// <param name="constantIndex">The constant that names the method or the call site.</param>
    void CheckArguments(int constantIndex)
    {
        var count = _context.GetParameterCount(constantIndex);
        for (var i = 0; i < count; i++)
            CheckOperand(count - 1 - i, _types.GetVerificationType(_context.GetParameterType(constantIndex, i)));
    }

    /// <summary>
    /// Pops the arguments of a call.
    /// </summary>
    /// <param name="constantIndex">The constant that names the method or the call site.</param>
    void PopArguments(int constantIndex)
    {
        for (var count = _context.GetParameterCount(constantIndex); count > 0; count--)
            Pop();
    }

    /// <summary>
    /// Pushes the result of a call, if there is one.
    /// </summary>
    /// <param name="returnType"></param>
    void PushResult(TJvmType returnType)
    {
        var type = _types.GetVerificationType(returnType);
        if (type.Kind != JvmTypeKind.Void)
            Push(_types.ToStackType(type));
    }

    /// <summary>
    /// Checks the object that a method is called on. The arguments are above it on the stack.
    /// </summary>
    /// <param name="constantIndex">The constant that names the method.</param>
    /// <param name="opCode"></param>
    void CheckMethodObject(int constantIndex, OpCode opCode)
    {
        var type = _context.GetClass(constantIndex);
        var stackIndex = _context.GetParameterCount(constantIndex);
        if (opCode == OpCode.InvokeSpecial)
        {
            CheckOperand(stackIndex, _types.GetVerificationType(GetInvokeSpecialClass(type)));
            return;
        }

        // clone is protected in java.lang.Object, but arrays have a public one (JVMS 4.10.1.8)
        var isCloneOfArray = _context.GetConstantName(constantIndex) == StringConstants.CLONE && _types.IsArray(Peek(stackIndex).Type);
        var needsOwnObject = !isCloneOfArray && _context.GetMethod(constantIndex) is var method && !_context.IsNil(method) && _context.IsProtectedInOtherPackage(method, type);
        CheckOperand(stackIndex, needsOwnObject ? _types.CurrentClass : _types.GetVerificationType(type));
    }

    /// <summary>
    /// Gets the class that an object must have so that invokespecial can call a method on it: the current one, or the one that lends it its
    /// access rights.
    /// </summary>
    /// <param name="type">The class that the method belongs to.</param>
    /// <returns></returns>
    TJvmType GetInvokeSpecialClass(TJvmType type)
    {
        if (CanInvokeSpecially(_currentClass, type))
            return _currentClass;

        if (CanInvokeSpecially(_context.HostClass, type))
            return _context.HostClass;

        throw CreateException(_types.IsInterface(type)
            ? "Bad invokespecial instruction: interface method to invoke is not in a direct superinterface."
            : "Bad invokespecial instruction: current class isn't assignable to reference class.");
    }

    /// <summary>
    /// Gets whether a class can call the methods of another one with invokespecial: its own, those of its superclasses, and those of the
    /// interfaces that it names itself (JVMS 4.9.2).
    /// </summary>
    /// <param name="caller"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool CanInvokeSpecially(TJvmType caller, TJvmType target)
    {
        if (_types.IsSameClass(caller, target) || _types.IsDirectSuperinterface(caller, target))
            return true;

        return !_types.IsInterface(target) && _types.GetClassAssignability(caller, target) != Assignability.NotAssignable;
    }

    #endregion

    #region Types of values from elsewhere

    /// <summary>
    /// Gets the type of the values in the field that a constant names. If the class that declares the field can't load their class, it is one that
    /// can't be loaded, even if the current class finds it.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    TJvmType GetTypeOfFieldValue(int constantIndex)
    {
        var field = _context.GetField(constantIndex);
        if (!_context.IsNil(field) && _context.GetFieldType(field) is var declaredType && _context.IsUnloadable(declaredType))
            return declaredType;

        return _context.GetFieldType(constantIndex);
    }

    /// <summary>
    /// Gets the type of the values that the method returns which a constant names. If the class that declares the method can't load their class, it is
    /// one that can't be loaded, even if the current class finds it.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    TJvmType GetTypeOfReturnValue(int constantIndex)
    {
        var method = _context.GetMethod(constantIndex);
        if (!_context.IsNil(method) && _context.GetReturnType(method) is var declaredType && _context.IsUnloadable(declaredType))
            return declaredType;

        return _context.GetReturnType(constantIndex);
    }

    #endregion

}
