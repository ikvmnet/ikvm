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
        var constant = instruction.Field;
        var type = _types.GetVerificationType(GetTypeOfFieldValue(constant));
        if (_context.IsDisabledAssertionStatus(constant))
            _assertionStatusAccesses.Add(_index);

        var isStore = instruction.StoresField;
        if (isStore)
            CheckStoredValue(type);

        var hasObject = instruction.OpCode is OpCode.GetField or OpCode.PutField;
        if (hasObject)
            CheckFieldObject(constant, isStore);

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
    /// <param name="constant">The constant that names the field.</param>
    /// <param name="isStore">Whether there is a value above the object on the stack, which will be stored in the field.</param>
    void CheckFieldObject(FieldrefConstantHandle constant, bool isStore)
    {
        var type = _context.GetClass(constant);
        if (_types.IsArray(type))
            throw CreateException($"Bad type in constant pool: {_context.GetName(type)} has no fields");

        // a constructor may store into the fields of its own class before it calls another constructor (JVMS 4.9.2)
        var field = _context.GetField(constant);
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
    /// Gets whether an instruction calls a constructor. The decoder has made sure that only invokespecial does.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool InvokesConstructor(in JvmInstruction instruction) => instruction.OpCode == OpCode.InvokeSpecial && _context.GetConstantName(instruction.Method) == StringConstants.INIT;

    /// <summary>
    /// Verifies the call of a method.
    /// </summary>
    /// <param name="instruction"></param>
    void Invoke(in JvmInstruction instruction)
    {
        var constant = instruction.Method;
        if (instruction.OpCode == OpCode.InvokeInterface && instruction.InterfaceArgumentSize != 1 + GetArgumentSize(constant))
            throw CreateException("Inconsistent args count operand in invokeinterface");

        CheckArguments(constant);

        var isConstructor = InvokesConstructor(instruction);
        var hasObject = instruction.OpCode != OpCode.InvokeStatic;
        if (hasObject && !isConstructor)
            CheckMethodObject(constant, instruction.OpCode);

        PopArguments(constant);
        if (isConstructor)
        {
            InitializeObject(constant);
            return;
        }

        if (hasObject)
            Pop();

        PushResult(GetTypeOfReturnValue(constant));
    }

    /// <summary>
    /// Verifies invokedynamic. It has arguments and a result, but no class and no object.
    /// </summary>
    /// <param name="instruction"></param>
    void InvokeDynamically(in JvmInstruction instruction)
    {
        var callSite = instruction.CallSite;
        CheckArguments(callSite);
        PopArguments(callSite);
        PushResult(_context.GetReturnType(callSite));
    }

    /// <summary>
    /// Gets how much the arguments of a call add to the depth of the operand stack, without the object of an instance method.
    /// </summary>
    /// <param name="constant">The constant that names the method.</param>
    /// <returns></returns>
    int GetArgumentSize(RefConstantHandle constant)
    {
        var size = 0;
        for (var i = 0; i < _context.GetParameterCount(constant); i++)
            size += _types.GetVerificationType(_context.GetParameterType(constant, i)).Size;

        return size;
    }

    /// <summary>
    /// Checks the arguments of a call. The last one is on top of the stack.
    /// </summary>
    /// <param name="constant">The constant that names the method or the call site.</param>
    void CheckArguments(ConstantHandle constant)
    {
        var count = _context.GetParameterCount(constant);
        for (var i = 0; i < count; i++)
            CheckOperand(count - 1 - i, _types.GetVerificationType(_context.GetParameterType(constant, i)));
    }

    /// <summary>
    /// Pops the arguments of a call.
    /// </summary>
    /// <param name="constant">The constant that names the method or the call site.</param>
    void PopArguments(ConstantHandle constant)
    {
        for (var count = _context.GetParameterCount(constant); count > 0; count--)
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
    /// <param name="constant">The constant that names the method.</param>
    /// <param name="opCode"></param>
    void CheckMethodObject(RefConstantHandle constant, OpCode opCode)
    {
        var type = _context.GetClass(constant);
        var stackIndex = _context.GetParameterCount(constant);
        if (opCode == OpCode.InvokeSpecial)
        {
            CheckOperand(stackIndex, _types.GetVerificationType(GetInvokeSpecialClass(type, Peek(stackIndex).Type)));
            return;
        }

        // clone is protected in java.lang.Object, but arrays have a public one (JVMS 4.10.1.8)
        var isCloneOfArray = _context.GetConstantName(constant) == StringConstants.CLONE && _types.IsArray(Peek(stackIndex).Type);
        var method = _context.GetMethod(constant);
        var needsOwnObject = !isCloneOfArray && !_context.IsNil(method) && _context.IsProtectedInOtherPackage(method, type);
        CheckOperand(stackIndex, needsOwnObject ? _types.CurrentClass : _types.GetVerificationType(type));
    }

    /// <summary>
    /// Gets the class that an object must have so that invokespecial can call a method on it: the current one, or the one that lends it its
    /// access rights.
    /// </summary>
    /// <param name="type">The class that the method belongs to.</param>
    /// <param name="objectType">The type of the object.</param>
    /// <returns></returns>
    TJvmType GetInvokeSpecialClass(TJvmType type, in VerificationType<TJvmType> objectType)
    {
        var canInvoke = CanInvokeSpecially(_currentClass, type);
        var canHostInvoke = CanInvokeSpecially(_context.HostClass, type);
        if (!canInvoke && !canHostInvoke)
            throw CreateException(_types.IsInterface(type)
                ? "Bad invokespecial instruction: interface method to invoke is not in a direct superinterface."
                : "Bad invokespecial instruction: current class isn't assignable to reference class.");

        // both classes have the methods of java.lang.Object, for example. Then it depends on the object
        if (canInvoke && canHostInvoke)
            return _types.GetAssignability(objectType, _types.CurrentClass) == Assignability.NotAssignable ? _context.HostClass : _currentClass;

        return canInvoke ? _currentClass : _context.HostClass;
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
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetTypeOfFieldValue(FieldrefConstantHandle constant)
    {
        var field = _context.GetField(constant);
        if (!_context.IsNil(field) && _context.IsUnloadable(_context.GetFieldType(field)))
            return _context.GetFieldType(field);

        return _context.GetFieldType(constant);
    }

    /// <summary>
    /// Gets the type of the values that the method returns which a constant names. If the class that declares the method can't load their class, it is
    /// one that can't be loaded, even if the current class finds it.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetTypeOfReturnValue(RefConstantHandle constant)
    {
        var method = _context.GetMethod(constant);
        if (!_context.IsNil(method) && _context.IsUnloadable(_context.GetReturnType(method)))
            return _context.GetReturnType(method);

        return _context.GetReturnType(constant);
    }

    #endregion

}
