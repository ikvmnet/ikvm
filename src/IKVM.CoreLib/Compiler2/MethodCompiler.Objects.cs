using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Objects: .NET creates one when its constructor is called. Java has a reference to it before, which can already be on the stack several
/// times.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    #region The instruction new

    /// <summary>
    /// Writes the instruction new. Java initializes the class already now, before the arguments of the constructor are computed.
    /// </summary>
    /// <param name="index"></param>
    void CompileNew(int index)
    {
        var type = GetClass(_code[index]);
        if (FindInstantiationError(type) is { } error)
        {
            EmitError(error);
        }
        else if (_system.IsUnloadable(type))
        {
            EmitClass(_il, type);
            EmitCall(HelperMethod.DynamicNewCheckOnly);
        }
        else if (!_system.IsSameType(type, _currentClass) && !IsInitializationHidden(index))
        {
            // nothing has to be written for the current class, because its static initializer has already begun
            _system.EmitRunClassConstructor(type, _il);
        }
    }

    /// <summary>
    /// Finds the error that the JVM throws when no object of a class can be created.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    LinkageError? FindInstantiationError(TJvmType type)
    {
        if (FindError(type, createsObject: true) is { } error)
            return error;

        // an old class file can have an interface that isn't marked as abstract
        var isAbstract = !_system.IsUnloadable(type) && (_linker.GetAccessFlags(type) & (ClassFileAccessFlags.Abstract | ClassFileAccessFlags.Interface)) != 0;
        return isAbstract ? new(HardError.InstantiationError, _linker.GetName(type)) : null;
    }

    /// <summary>
    /// Gets whether it can't be noticed that the class is only initialized when the constructor is called. Until then no instruction may throw or
    /// do anything that can be seen outside of the method.
    /// </summary>
    /// <param name="index">The index of the instruction new.</param>
    /// <returns></returns>
    bool IsInitializationHidden(int index)
    {
        // if the initialization throws, an exception handler can see what is in the local variables
        var isInTryBlock = _layout.Blocks.IsInTryBlock(index);
        for (var i = index + 1; i < _rangeEnd && _analysis[i].MergePoint == null; i++)
        {
            ref readonly var next = ref _code[i];
            if (next.OpCode == OpCode.InvokeSpecial && _classFile.GetMethodref(next.ConstantIndex) is { Name: "<init>" } constructor)
            {
                // without a constructor that can be called, only an error is written there
                return _types.IsSame(GetReceiver(i, constructor).Type, _types.GetUninitialized(index))
                    && FindError(constructor, constructor.GetMethod(), next.OpCode) == null;
            }

            var isVisibleStore = isInTryBlock && (next.StoresLocal || next.OpCode == OpCode.Iinc);
            if (!next.AffectsOnlyFrame && !IsString(next) || isVisibleStore)
                return false;
        }

        return false;
    }

    #endregion

    #region Constructors

    /// <summary>
    /// Writes the call of a constructor that creates an object.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    /// <param name="constructor"></param>
    /// <param name="isThrown">Whether the object is an exception that is thrown at once.</param>
    void CompileObjectCreation(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, TJvmMethod constructor, bool isThrown)
    {
        ConvertArguments(index, _system.GetParameters(constructor));

        // the exception gets its stack trace when it is thrown, so the constructor needn't look for one
        var declaringType = _system.GetDeclaringType(constructor);
        if (isThrown && CapturesStackTrace(declaringType))
            EmitCall(HelperMethod.SuppressFillInStackTrace);

        if (!TryCompileIntrinsic(index, constructor))
        {
            _system.EmitNewobj(constructor, _il);

            // a handler has to get this object, not the Java exception that one of .NET is mapped to otherwise
            if (_system.IsSubTypeOf(declaringType, _system.TypeOfCliSystemException))
                EmitCall(HelperMethod.FixateException);
        }

        StoreCreatedObject(index, constant);
    }

    /// <summary>
    /// Gets whether the objects of a class capture the stack trace when they are created, and the class doesn't change how.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool CapturesStackTrace(TJvmType type) =>
        _system.IsSubTypeOf(type, _system.TypeOfJavaLangThrowable)
        && _system.IsSameType(_system.GetDeclaringType(_system.GetMethod(type, "fillInStackTrace", "()Ljava.lang.Throwable;", true)!), _system.TypeOfJavaLangThrowable);

    /// <summary>
    /// Writes the call of another constructor for the object that the method itself is initializing.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    /// <param name="constructor"></param>
    void CompileConstructorCall(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, TJvmMethod constructor)
    {
        ConvertArguments(index, _system.GetParameters(constructor));
        _system.EmitCall(constructor, _il);
        StoreInitializedThis(index, constant);
    }

    /// <summary>
    /// Stores "this" in the CIL variables for the local variables in which the Java code had stored it before it called another constructor.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    void StoreInitializedThis(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant)
    {
        if (constant.Name == StringConstants.INIT)
            StoreInitializedObject(index, isThis: true);
    }

    /// <summary>
    /// Stores an object in the CIL variables for the local variables in which the Java code had stored it before it called the constructor.
    /// </summary>
    /// <param name="index">The index of the constructor call.</param>
    /// <param name="isThis">Whether the object is "this". Otherwise it is on the stack, and stays there.</param>
    void StoreInitializedObject(int index, bool isThis)
    {
        foreach (var (constructorCall, variable) in _analysis.InitializedVariables.AsSpan())
        {
            if (constructorCall != index || _variables.GetLoadCount(variable) == 0)
                continue;

            if (isThis)
                _il.EmitLdarg(0);
            else
                _il.Emit(ILOpCode.Dup);

            EmitStore(variable);
        }
    }

    /// <summary>
    /// Puts an object that has just been created everywhere where the Java code has a reference to it.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    void StoreCreatedObject(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant)
    {
        StoreInitializedObject(index, isThis: false);

        // the Java code can still have several copies of the reference on the stack, with other values between them
        var uninitialized = GetReceiver(index, constant).Type;
        var stack = _analysis.GetIncomingStack(index).Pop(constant.GetArgTypes()!.Length + 1);
        int position = 0, copyCount = 0, deepest = 0;
        foreach (var entry in stack)
        {
            position++;
            if (!_types.IsSame(entry.Type, uninitialized))
                continue;

            copyCount++;
            deepest = position;
        }

        var areAdjacent = copyCount == deepest;
        if (areAdjacent)
            DuplicateObject(copyCount);
        else
            InsertObject(stack, deepest, uninitialized, _types.GetVerificationType(constant.GetClassType()!));
    }

    /// <summary>
    /// Leaves a number of references to the topmost object on the stack.
    /// </summary>
    /// <param name="count"></param>
    void DuplicateObject(int count)
    {
        if (count == 0)
            _il.Emit(ILOpCode.Pop);

        for (var i = 1; i < count; i++)
            _il.Emit(ILOpCode.Dup);
    }

    /// <summary>
    /// Pops the topmost object and puts it where the operand stack has references to it. There are other values between them.
    /// </summary>
    /// <param name="stack">The operand stack below the object.</param>
    /// <param name="count">How many values down there is the deepest reference.</param>
    /// <param name="uninitialized">The type of the references on the operand stack.</param>
    /// <param name="type">The type of the object.</param>
    void InsertObject(OperandStack<TJvmType> stack, int count, VerificationType<TJvmType> uninitialized, VerificationType<TJvmType> type)
    {
        var createdObject = _variables.AddWithValue(new(VariableOriginKind.OperandStack, stack.Count), type);
        EmitStore(createdObject);

        var spilled = Spill(stack, count);
        var entries = GetEntries(stack, count);
        for (var i = count - 1; i >= 0; i--)
            if (_types.IsSame(entries[i].Type, uninitialized))
                EmitLoad(createdObject);
            else
                Reload(entries[i], spilled[i]);
    }

    #endregion

}
