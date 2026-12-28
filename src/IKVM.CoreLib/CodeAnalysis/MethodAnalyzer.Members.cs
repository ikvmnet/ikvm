using IKVM.ByteCode;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.CodeAnalysis;

partial class MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    #region Fields

    /// <summary>
    /// Verifies the access to a field.
    /// </summary>
    /// <param name="instruction"></param>
    void AccessField(in JvmInstruction instruction)
    {
        var field = _classFile.GetFieldref((ushort)instruction.ConstantIndex);
        var type = _types.GetVerificationType(GetFieldType(field));
        if (_classFile.IsDisabledAssertionStatus(field))
            _assertionStatusAccesses.Add(_index);

        var isStore = instruction.OpCode is OpCode.PutField or OpCode.PutStatic;
        if (isStore)
            CheckStoredValue(type);

        var hasObject = instruction.OpCode is OpCode.GetField or OpCode.PutField;
        if (hasObject)
            CheckFieldObject(field, isStore);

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
    /// <param name="field"></param>
    /// <param name="isStore">Whether there is a value above the object on the stack, which will be stored in the field.</param>
    void CheckFieldObject(ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> field, bool isStore)
    {
        var type = field.GetClassType()!;
        if (_types.IsArray(type))
            throw CreateException($"Bad type in constant pool: {_system.GetName(type)} has no fields");

        // a constructor may store into the fields of its own class before it calls another constructor (JVMS 4.9.2)
        var stackIndex = isStore ? 1 : 0;
        if (isStore && Peek(stackIndex).Type.Kind == JvmTypeKind.UninitializedThis && _system.IsSameType(type, _currentClass) && IsDeclaredByCurrentClass(field.GetField()))
            return;

        CheckOperand(stackIndex, IsProtectedInOtherPackage(field.GetField(), type) ? _types.CurrentClass : _types.GetVerificationType(type));
    }

    /// <summary>
    /// Gets whether the current class declares a field itself.
    /// </summary>
    /// <param name="field">The field, or <c>null</c> if there is none.</param>
    /// <returns></returns>
    bool IsDeclaredByCurrentClass(TJvmField? field) => field != null && _system.IsSameType(_linker.GetDeclaringType(field), _currentClass);

    #endregion

    #region Methods

    /// <summary>
    /// Verifies the call of a method.
    /// </summary>
    /// <param name="instruction"></param>
    void Invoke(in JvmInstruction instruction)
    {
        var method = _classFile.GetMethodref(instruction.ConstantIndex);
        var parameterTypes = method.GetArgTypes()!;
        if (instruction.OpCode == OpCode.InvokeInterface && instruction.InterfaceArgumentSize != 1 + _types.GetArgumentSize(parameterTypes))
            throw CreateException("Inconsistent args count operand in invokeinterface");

        CheckArguments(parameterTypes);

        var isConstructor = method.Name == StringConstants.INIT;
        var hasObject = instruction.OpCode != OpCode.InvokeStatic;
        if (hasObject && !isConstructor)
            CheckMethodObject(method, instruction.OpCode);

        PopArguments(parameterTypes);
        if (isConstructor)
        {
            InitializeObject(method);
            return;
        }

        if (hasObject)
            Pop();

        PushResult(GetReturnType(method));
    }

    /// <summary>
    /// Verifies invokedynamic. It has arguments and a result, but no class and no object.
    /// </summary>
    /// <param name="instruction"></param>
    void InvokeDynamically(in JvmInstruction instruction)
    {
        var callSite = _classFile.GetInvokeDynamic(new((ushort)instruction.ConstantIndex));
        CheckArguments(callSite.GetArgTypes());
        PopArguments(callSite.GetArgTypes());
        PushResult(callSite.GetRetType());
    }

    /// <summary>
    /// Checks the arguments of a call. The last one is on top of the stack.
    /// </summary>
    /// <param name="types"></param>
    void CheckArguments(TJvmType[] types)
    {
        for (var i = 0; i < types.Length; i++)
            CheckOperand(types.Length - 1 - i, _types.GetVerificationType(types[i]));
    }

    /// <summary>
    /// Pops the arguments of a call.
    /// </summary>
    /// <param name="types"></param>
    void PopArguments(TJvmType[] types)
    {
        for (var i = 0; i < types.Length; i++)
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
    /// <param name="method"></param>
    /// <param name="opCode"></param>
    void CheckMethodObject(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, OpCode opCode)
    {
        var type = method.GetClassType()!;
        var stackIndex = method.GetArgTypes()!.Length;
        if (opCode == OpCode.InvokeSpecial)
        {
            CheckOperand(stackIndex, _types.GetVerificationType(GetInvokeSpecialClass(type)));
            return;
        }

        // clone is protected in java.lang.Object, but arrays have a public one (JVMS 4.10.1.8)
        var isCloneOfArray = method.Name == StringConstants.CLONE && _types.IsArray(Peek(stackIndex).Type);
        CheckOperand(stackIndex, !isCloneOfArray && IsProtectedInOtherPackage(method.GetMethod(), type) ? _types.CurrentClass : _types.GetVerificationType(type));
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

        if (CanInvokeSpecially(_hostClass, type))
            return _hostClass;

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

    #region Constants of fields and methods

    /// <summary>
    /// Gets the type of the field that a constant names.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    TJvmType GetFieldType(ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> field)
    {
        // the class loader of the declaring class may not find the type of the field, even if that of the current class does
        if (field.GetField() is { } member && _linker.GetFieldType(member) is var declaredType && _linker.IsUnloadable(declaredType))
            return declaredType;

        return field.GetFieldType()!;
    }

    /// <summary>
    /// Gets the type of the result of the method that a constant names.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    TJvmType GetReturnType(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method)
    {
        if (method.GetMethod() is { } member && _linker.GetReturnType(member) is var declaredType && _linker.IsUnloadable(declaredType))
            return declaredType;

        return method.GetRetType()!;
    }

    /// <summary>
    /// Gets whether the current class can only use a field or method with its own objects, because a superclass in another package declares it
    /// as protected (JVMS 4.10.1.8).
    /// </summary>
    /// <param name="member">The field or method, or <c>null</c> if there is none.</param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <returns></returns>
    public bool IsProtectedInOtherPackage(TJvmMember? member, TJvmType referencedType) =>
        member != null
        && _linker.IsProtected(member)
        && !_linker.IsStatic(member)
        && !_linker.IsUnloadable(referencedType)
        && _linker.IsSubTypeOf(_currentClass, referencedType)
        && !_linker.IsAccessibleFrom(member, referencedType, _currentClass, referencedType)
        && _linker.IsAccessibleFrom(member, referencedType, _currentClass, _currentClass);

    #endregion

}
