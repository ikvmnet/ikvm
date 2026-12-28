using System;

using IKVM.ByteCode;
using IKVM.CoreLib.Collections;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Verification;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Verifies the methods of a class (JVMS 4.9 and 4.10), and notes for each instruction what the compiler needs to know about it: whether it can
/// be executed, the types of all values, and the CIL variable for each local variable.
/// </summary>
/// <remarks>
/// <para>
/// All of that is found in one walk over the instructions, from the first one to the last. The walk carries the type state with it: what each local
/// variable holds, and the operand stack. Every instruction changes it as the JVM specification says. Where control flow paths meet, the type state
/// is merged into the merge point, and the walk goes on with what is known there. A second walk is only necessary if a branch backwards changes the
/// types at a merge point that the walk has already passed.
/// </para>
/// <para>
/// A class file since Java 6 declares the types at all merge points in stack map frames, and only has to be checked against them (type checking,
/// JVMS 4.10.1). For older ones they are whatever arrives there (type inference, JVMS 4.10.2).
/// </para>
/// <para>
/// One object verifies one method after the other. What it returns is only valid until the next one.
/// </para>
/// </remarks>
/// <typeparam name="TJvmClassSystem">What answers the questions about the class file.</typeparam>
/// <typeparam name="TJvmVerifierSystem">What answers the questions about types.</typeparam>
/// <typeparam name="TJvmLinkerSystem">What the class file has been linked with. It answers the questions about fields and methods.</typeparam>
/// <typeparam name="TJvmClass">The representation of a class file.</typeparam>
/// <typeparam name="TJvmClassMethod">The representation of a method in a class file.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmMember">The common representation of JVM fields and methods.</typeparam>
/// <typeparam name="TJvmField">The representation of a JVM field.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
sealed partial class MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod> : IDisposable
    where TJvmClassSystem : struct, IJvmClassSystem<TJvmClass, TJvmClassMethod>
    where TJvmVerifierSystem : struct, IJvmVerifierSystem<TJvmType>
    where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
    where TJvmClass : struct
    where TJvmClassMethod : struct
    where TJvmType : notnull
    where TJvmMember : class
    where TJvmField : class, TJvmMember
    where TJvmMethod : class, TJvmMember
{

    readonly TJvmClassSystem _classSystem;
    readonly TJvmVerifierSystem _system;
    readonly TJvmLinkerSystem _linker;
    readonly TJvmClass _class;
    readonly ClassFormatVersion _version;
    readonly TJvmType _currentClass;
    readonly TJvmType _hostClass;
    readonly ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _classFile;
    readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;
    readonly CilVariables<TJvmVerifierSystem, TJvmType> _variables;

    /// <summary>
    /// The notes about the method.
    /// </summary>
    readonly MethodAnalysis<TJvmType> _analysis = new();

    /// <summary>
    /// The notes about each instruction, and about the end of the code.
    /// </summary>
    readonly ArrayBuilder<InstructionState> _states;

    #region Method

    /// <summary>
    /// The method that is being verified, as the class file has it.
    /// </summary>
    TJvmClassMethod _method;

    /// <summary>
    /// The instructions of the method. After the walk, some of them may be replaced.
    /// </summary>
    JvmCode _code = null!;

    /// <summary>
    /// The number of local variables (max_locals in JVMS 4.7.3).
    /// </summary>
    int _maxLocals;

    /// <summary>
    /// The greatest depth that the operand stack can have (max_stack in JVMS 4.7.3).
    /// </summary>
    int _maxStack;

    /// <summary>
    /// The types of the parameters, without the object of an instance method.
    /// </summary>
    TJvmType[] _parameterTypes = [];

    /// <summary>
    /// The type of the result, which can be void.
    /// </summary>
    VerificationType<TJvmType> _returnType;

    /// <summary>
    /// Whether the class file has to declare the types at all merge points.
    /// </summary>
    bool _usesTypeChecking;

    #endregion

    #region Type state

    /// <summary>
    /// The index of the instruction that the walk has reached.
    /// </summary>
    int _index;

    /// <summary>
    /// What the local variables hold.
    /// </summary>
    StoredValue<TJvmType>[] _locals = [];

    /// <summary>
    /// The number of the topmost value on the operand stack in <see cref="_stackEntries"/>, or 0 if the stack is empty.
    /// </summary>
    int _stack;

    /// <summary>
    /// All values that have been on the operand stack so far.
    /// </summary>
    readonly ArrayBuilder<OperandStackEntry<TJvmType>> _stackEntries;

    /// <summary>
    /// Whether anything leads to the instruction. After a goto or a return nothing does, until the next merge point (afterGoto in JVMS 4.10.1.6).
    /// </summary>
    bool _hasTypes;

    /// <summary>
    /// Whether the instruction can be executed if something leads to it. After a merge point that is unreachable
    /// (<see cref="MergePoint.IsUnreachable"/>) it can't, but the code there has to be correct all the same.
    /// </summary>
    bool _isReachable;

    /// <summary>
    /// Whether this is a constructor that hasn't called another constructor yet.
    /// </summary>
    bool _isThisUninitialized;

    /// <summary>
    /// Whether a local variable has changed since they were last merged into the exception handlers.
    /// </summary>
    bool _haveLocalsChanged;

    /// <summary>
    /// Whether an object whose constructor hasn't been called yet has ever been in a local variable of the method. Java compilers don't store one,
    /// so usually it isn't necessary to look for it. In a constructor it is "this".
    /// </summary>
    bool _hasStoredUninitialized;

    #endregion

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="classSystem"></param>
    /// <param name="system"></param>
    /// <param name="jvmClass">The class file whose methods are verified.</param>
    /// <param name="currentClass">Its class in the type system.</param>
    /// <param name="hostClass">The class that lends it its access rights, or nil if it doesn't come from Unsafe.defineAnonymousClass.</param>
    /// <param name="classFile">The same class file, which has been linked. It says which types, fields and methods its constants stand for.</param>
    /// <param name="namesVariables">Whether there is a debugger that shows the variables of the source.</param>
    public MethodAnalyzer(TJvmClassSystem classSystem, TJvmVerifierSystem system, TJvmClass jvmClass, TJvmType currentClass, TJvmType? hostClass, ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, bool namesVariables)
    {
        _classSystem = classSystem;
        _system = system;
        _linker = classFile.TypeSystem;
        _class = jvmClass;
        _version = classSystem.GetVersion(jvmClass);
        _currentClass = currentClass;
        _hostClass = system.IsNil(hostClass) ? currentClass : hostClass;
        _classFile = classFile;
        _namesVariables = namesVariables;

        _types = new(system, currentClass);
        _variables = new(_types);
        _states = _analysis.States;
        _stackEntries = _analysis.StackEntries;
    }

    /// <summary>
    /// Gets what is known about the types of values.
    /// </summary>
    public VerificationTypeSystem<TJvmVerifierSystem, TJvmType> Types => _types;

    /// <summary>
    /// Gets the CIL variables of the method that was verified last.
    /// </summary>
    public CilVariables<TJvmVerifierSystem, TJvmType> Variables => _variables;

    /// <summary>
    /// Gets whether the method begins with an uninitialized "this". Only a constructor does, but not that of java.lang.Object, which has no
    /// superclass whose constructor would have to be called first.
    /// </summary>
    bool HasUninitializedThis => _classSystem.IsConstructor(_method) && !_system.IsSameType(_currentClass, _system.TypeOfJavaLangObject);

    /// <summary>
    /// Verifies a method and returns the notes about it.
    /// </summary>
    /// <param name="code">The decoded code of the method.</param>
    /// <param name="method">The method as the class file has it.</param>
    /// <param name="parameterTypes">The types of its parameters, without the object of an instance method.</param>
    /// <param name="returnType">The type of its result, which can be void.</param>
    /// <returns></returns>
    /// <exception cref="MalformedAttributeException">The exception table or the StackMapTable attribute can't be read.</exception>
    /// <exception cref="BytecodeVerificationException">The code is wrong.</exception>
    public MethodAnalysis<TJvmType> Analyze(JvmCode code, TJvmClassMethod method, TJvmType[] parameterTypes, TJvmType returnType)
    {
        _code = code;
        _method = method;
        _parameterTypes = parameterTypes;
        _returnType = _types.GetVerificationType(returnType);

        // older class files have no stack map frames, which type checking needs
        if (_version < ClassFormatVersion.Java6)
            return Analyze(usesTypeChecking: false);

        try
        {
            return Analyze(usesTypeChecking: true);
        }
        catch (Exception e) when (_version < ClassFormatVersion.Java7 && e is BytecodeVerificationException or MalformedAttributeException { IsOutdated: true })
        {
            // Some tools that didn't know the frames of Java 6 yet left wrong ones behind when they changed a class file. For this version a
            // JVM may ignore them (JVMS 4.10).
            return Analyze(usesTypeChecking: false);
        }
    }

    /// <summary>
    /// Verifies the method by one of the two algorithms.
    /// </summary>
    /// <param name="usesTypeChecking">Whether the class file has to declare the types at all merge points.</param>
    /// <returns></returns>
    MethodAnalysis<TJvmType> Analyze(bool usesTypeChecking)
    {
        _maxLocals = _classSystem.GetMaxLocals(_method);
        _maxStack = _classSystem.GetMaxStack(_method);
        _usesTypeChecking = usesTypeChecking;
        _hasStoredUninitialized = HasUninitializedThis;
        _analysis.Begin(_code);
        _subroutineStackCounts.Clear();
        _returnTargets.Clear();
        if (_locals.Length < _maxLocals)
            _locals = new StoredValue<TJvmType>[_maxLocals * 2];

        CheckExceptionTable();

        // no stack map frame can describe what the local variables are in a subroutine that is called from several places
        if (usesTypeChecking && _code.HasSubroutines)
            throw new BytecodeVerificationException(default, "Bad instruction: jsr and ret can't be verified by type checking");

        if (usesTypeChecking)
            ReadStackMapTable();
        else
            AddMergePoints();

        // The first walk works with the types that a merge point has when the walk comes there. If a branch backwards has changed some of them
        // afterwards, the final types of all merge points are found first. Then another walk makes the notes.
        VerifyAllInstructions();
        while (_needsAnotherWalk)
        {
            VerifyUntilStable();
            _analysis.ClearVariables();
            VerifyAllInstructions();
        }

        // whatever isn't executed as the class file says gets other instructions, before anybody sees the result
        if (_code.HasSubroutines)
            ReplaceSubroutineInstructions();

        if (_assertionStatusAccesses.Count > 0)
            RemoveAssertions();

        _scopes.Clear();
        if (_namesVariables)
            NameVariables();

        _analysis.Code = _code;
        _analysis.Scopes = [.. _scopes];
        return _analysis;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _analysis.Dispose();
        _variables.Dispose();
        _assertionStatusAccesses.Dispose();
        _frameLocals.Dispose();
        _frameStack.Dispose();
    }

    #region Walk

    /// <summary>
    /// Goes through all instructions, from the first one to the last.
    /// </summary>
    void VerifyAllInstructions()
    {
        BeginWalk();
        SetToMethodEntry();

        // the end of the code counts, too, because it must not be reached
        var end = _code.Count;
        for (var i = 0; i <= end; i++)
        {
            if (_states[i].MergePoint is { } mergePoint)
                PassMergePoint(mergePoint);

            if (_hasTypes)
                VerifyInstruction(i);
            else if (_usesTypeChecking && i < end)
                throw new BytecodeVerificationException(_code[i].Offset, "Expecting a stack map frame");
        }
    }

    /// <summary>
    /// Verifies an instruction and makes the notes about it.
    /// </summary>
    /// <param name="index"></param>
    void VerifyInstruction(int index)
    {
        _index = index;
        ref var state = ref _states[index];
        state.IsReachable = _isReachable;
        state.IsThisUninitialized = _isThisUninitialized;
        state.ConversionCount = 0;
        state.IncomingStack = _stack;

        // the instruction may throw, so the handlers around it have to accept the local variables as they are now
        if (_haveLocalsChanged || state.BeginsExceptionRange)
            MergeIntoExceptionHandlers();

        ref readonly var instruction = ref _code[index];
        if (InstructionSignature.Find(instruction.OpCode) is { } signature)
            ApplySignature(signature);
        else
            VerifyWithoutSignature(instruction);

        state.OutgoingStack = _stack;
        FollowControlFlow(instruction);
    }

    /// <summary>
    /// Merges the type state into the merge points that an instruction branches to, and finds out whether the next instruction can follow it.
    /// </summary>
    /// <param name="instruction"></param>
    void FollowControlFlow(in JvmInstruction instruction)
    {
        switch (instruction.OpCode)
        {
            case >= OpCode.Ifeq and <= OpCode.IfAcmpne or OpCode.IfNull or OpCode.IfNonNull:
                MergeInto(instruction.BranchTarget);
                break;
            case OpCode.Goto or OpCode.Jsr:
                MergeInto(instruction.BranchTarget);
                _hasTypes = false;
                break;
            case OpCode.LookupSwitch:
                MergeInto(_code.GetDefaultTarget(instruction));
                foreach (var switchCase in _code.GetSwitchCases(instruction))
                    MergeInto(switchCase.Target);

                _hasTypes = false;
                break;
            case OpCode.Ret or OpCode.Athrow or >= OpCode.Ireturn and <= OpCode.Return:
                _hasTypes = false;
                break;
        }
    }

    /// <summary>
    /// Verifies the code after the merge points whose types have changed until none changes any more (the algorithm of JVMS 4.10.2.2). A walk over
    /// all instructions for each change would take forever for some methods.
    /// </summary>
    void VerifyUntilStable()
    {
        while (FindChangedMergePoint() is { } mergePoint)
        {
            // only the types at the merge points count until the next walk over all instructions
            _analysis.BeginPass();
            EnterMergePoint(mergePoint);
            _assignsVariables = false;

            var index = mergePoint.InstructionIndex;
            do
                VerifyInstruction(index++);
            while (_hasTypes && _states[index].MergePoint == null);

            if (_hasTypes)
                MergeInto(index);
        }
    }

    #endregion

    #region Exception table

    /// <summary>
    /// Finds out what each exception handler catches, and checks that these are subclasses of Throwable.
    /// </summary>
    void CheckExceptionTable()
    {
        // the entries in the class file are more than those of the code if a subroutine that is never called has some
        foreach (var entry in _classSystem.GetExceptionTable(_method))
        {
            if (_maxStack == 0)
                throw new BytecodeVerificationException(new(entry.HandlerOffset), "Operand stack overflow");

            if (entry.CatchType.IsNotNil && _types.GetClassAssignability(GetCaughtClass(entry.CatchType.Slot, new(entry.HandlerOffset)), _system.TypeOfJavaLangThrowable) == Assignability.NotAssignable)
                throw new BytecodeVerificationException(new(entry.HandlerOffset), "Catch type is not a subclass of Throwable in exception handler");
        }

        var exceptionTable = _code.ExceptionTable;
        var caughtTypes = _analysis.CaughtTypes;
        for (var i = 0; i < exceptionTable.Length; i++)
        {
            caughtTypes[i] = exceptionTable[i].CatchType == 0 ? _types.Throwable : _types.GetVerificationType(_classFile.GetConstantPoolClassType(exceptionTable[i].CatchType));
            _states[exceptionTable[i].Start].BeginsExceptionRange = true;
        }
    }

    /// <summary>
    /// Gets the class that an entry of the exception table names.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <param name="handlerOffset"></param>
    /// <returns></returns>
    TJvmType GetCaughtClass(int constantIndex, BytecodeOffset handlerOffset)
    {
        if (_classSystem.GetConstantKind(_class, constantIndex) != ConstantKind.Class)
            throw new MalformedAttributeException(handlerOffset, $"Illegal exception table catch_type {constantIndex}");

        return _classFile.GetConstantPoolClassType(constantIndex);
    }

    #endregion

    #region Errors

    /// <summary>
    /// Creates the exception for an error in the instruction that the walk has reached.
    /// </summary>
    /// <param name="message"></param>
    /// <returns></returns>
    BytecodeVerificationException CreateException(string message) => new(_code[_index].Offset, message);

    /// <summary>
    /// Gets how an error message names a type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    string GetDisplayName(in VerificationType<TJvmType> type) => type.Kind == JvmTypeKind.Uninitialized ? $"uninitialized({_code[type.Instruction].Offset})" : _types.GetDisplayName(type);

    #endregion

}
