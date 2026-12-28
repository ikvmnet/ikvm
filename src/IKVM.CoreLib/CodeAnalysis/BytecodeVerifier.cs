using System;

using IKVM.ByteCode;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Verification;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Decodes and verifies the methods of a class (JVMS 4.9 and 4.10), either by type checking (JVMS 4.10.1) or by type inference (JVMS
/// 4.10.2).
/// </summary>
/// <remarks>
/// <para>
/// Both go through the instructions from the first to the last one. One pass is enough, unless a branch backwards changes the types at a merge
/// point that the pass has already left behind. With inferred types that is any other type, with declared ones an object that isn't known to
/// have the declared type, or an int on the operand stack that isn't a boolean.
/// </para>
/// <para>
/// One object verifies one method after the other. What it returns is only valid until the next one.
/// </para>
/// </remarks>
/// <typeparam name="TJvmVerifierSystem">What answers the questions about classes.</typeparam>
/// <typeparam name="TJvmLinkerSystem">What the class file has been linked with. It answers the questions about fields and methods.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmMember">The common representation of JVM fields and methods.</typeparam>
/// <typeparam name="TJvmField">The representation of a JVM field.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
sealed partial class BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> : IDisposable
    where TJvmVerifierSystem : struct, IJvmVerifierSystem<TJvmType>
    where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
    where TJvmType : notnull
    where TJvmMember : class
    where TJvmField : class, TJvmMember
    where TJvmMethod : class, TJvmMember
{

    readonly TJvmVerifierSystem _system;
    readonly TJvmLinkerSystem _linker;
    readonly TJvmType _currentClass;
    readonly TJvmType _hostClass;
    readonly ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _classFile;
    readonly IJvmConstantPool _constantPool;

    readonly BytecodeDecoder _decoder;
    readonly MethodAnalysis<TJvmType> _analysis = new();
    readonly TypeState _state;
    readonly TypeStateMerger _merger;
    readonly InstructionVerifier _instructions;
    readonly StackMapTableReader _stackMapTable;

    /// <summary>
    /// The method that is being verified, as the class file has it.
    /// </summary>
    JvmMethod _method = null!;

    /// <summary>
    /// The code of the method.
    /// </summary>
    JvmCode _code = null!;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="system"></param>
    /// <param name="currentClass">The class whose methods are verified.</param>
    /// <param name="hostClass">The class that lends it its access rights, or nil if it doesn't come from Unsafe.defineAnonymousClass.</param>
    /// <param name="classFile">The class file, which has been linked.</param>
    public BytecodeVerifier(TJvmVerifierSystem system, TJvmType currentClass, TJvmType? hostClass, ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile)
    {
        _system = system;
        _linker = classFile.TypeSystem;
        _currentClass = currentClass;
        _hostClass = system.IsNil(hostClass) ? currentClass : hostClass;
        _classFile = classFile;
        _constantPool = classFile;

        Types = new(system, currentClass);
        _decoder = new(classFile);
        _state = new(this);
        _merger = new(this);
        _instructions = new(this);
        _stackMapTable = new(this);
    }

    /// <summary>
    /// Gets whether the method begins with an uninitialized "this". Only a constructor does, but not that of java.lang.Object, which has no
    /// superclass whose constructor would have to be called first.
    /// </summary>
    bool HasUninitializedThis => _method.IsConstructor && !_system.IsSameType(_currentClass, _system.TypeOfJavaLangObject);

    /// <summary>
    /// Gets what is known about the types of values.
    /// </summary>
    public VerificationTypeSystem<TJvmVerifierSystem, TJvmType> Types { get; }

    /// <summary>
    /// Verifies a method and returns what is known about its code.
    /// </summary>
    /// <param name="method">The method as the class file has it.</param>
    /// <param name="member">The method in the type system, which knows the types of its parameters.</param>
    /// <returns></returns>
    /// <exception cref="MalformedAttributeException">The exception table or the StackMapTable attribute can't be read.</exception>
    /// <exception cref="BytecodeVerificationException">The code is wrong.</exception>
    public MethodAnalysis<TJvmType> Verify(JvmMethod method, TJvmMethod member)
    {
        // older class files have no stack map frames, which type checking needs
        if (method.ClassFileVersion < ClassFormatVersion.Java6)
            return Verify(method, member, usesTypeChecking: false);

        try
        {
            return Verify(method, member, usesTypeChecking: true);
        }
        catch (Exception e) when (method.ClassFileVersion < ClassFormatVersion.Java7 && e is BytecodeVerificationException or MalformedAttributeException { IsOutdated: true })
        {
            // Some tools that didn't know the frames of Java 6 yet left wrong ones behind when they changed a class file. For this version a
            // JVM may ignore them (JVMS 4.10).
            return Verify(method, member, usesTypeChecking: false);
        }
    }

    /// <summary>
    /// Verifies a method by one of the two algorithms.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="member"></param>
    /// <param name="usesTypeChecking">Whether the class file has to declare the types at all branch targets.</param>
    /// <returns></returns>
    MethodAnalysis<TJvmType> Verify(JvmMethod method, TJvmMethod member, bool usesTypeChecking)
    {
        _method = method;
        _code = _decoder.Decode(method);
        _analysis.Begin(method, _code);
        _state.Begin(member);
        _instructions.Begin(member);

        CheckExceptionTable();

        // no stack map frame can describe what the local variables are in a subroutine that is called from several places
        if (usesTypeChecking && _code.HasSubroutines)
            throw new BytecodeVerificationException(0, "Bad instruction: jsr and ret can't be verified by type checking");

        if (usesTypeChecking)
            _stackMapTable.Read();
        else
            AddMergePoints();

        // The first pass works with the types that a merge point has when the pass comes there. If a branch backwards has changed some of them
        // afterwards, the final types of all merge points are found first. Then another pass records the results for them.
        VerifyAllInstructions(usesTypeChecking);
        while (_merger.NeedsAnotherPass)
        {
            VerifyUntilStable();
            VerifyAllInstructions(usesTypeChecking);
        }

        if (_code.HasSubroutines)
            ReplaceSubroutineInstructions();

        return _analysis;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _decoder.Dispose();
        _analysis.Dispose();
        _state.Dispose();
        _stackMapTable.Dispose();
    }

    #region Exception table and merge points

    /// <summary>
    /// Finds out what each exception handler catches, and checks that these are subclasses of Throwable.
    /// </summary>
    void CheckExceptionTable()
    {
        // the entries in the class file are more than those of the code if a subroutine that is never called has some
        foreach (var entry in _method.CodeAttribute.ExceptionTable)
        {
            if (_method.CodeAttribute.MaxStack == 0)
                throw new BytecodeVerificationException(entry.HandlerOffset, "Operand stack overflow");

            if (entry.CatchType.IsNotNil && Types.GetClassAssignability(GetCaughtClass(entry.CatchType.Slot, entry.HandlerOffset), _system.TypeOfJavaLangThrowable) == Assignability.NotAssignable)
                throw new BytecodeVerificationException(entry.HandlerOffset, "Catch type is not a subclass of Throwable in exception handler");
        }

        var exceptionTable = _code.ExceptionTable;
        var caughtTypes = _analysis.CaughtTypes;
        for (var i = 0; i < exceptionTable.Length; i++)
        {
            caughtTypes[i] = exceptionTable[i].CatchType == 0 ? Types.Throwable : new(_classFile.GetConstantPoolClassType(exceptionTable[i].CatchType));
            _analysis[exceptionTable[i].Start].BeginsExceptionRange = true;
        }
    }

    /// <summary>
    /// Gets the class that an entry of the exception table names.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <param name="handlerOffset"></param>
    /// <returns></returns>
    TJvmType GetCaughtClass(int constantIndex, int handlerOffset)
    {
        if (_constantPool.GetKind(constantIndex) != ConstantKind.Class)
            throw new MalformedAttributeException(handlerOffset, $"Illegal exception table catch_type {constantIndex}");

        return _classFile.GetConstantPoolClassType(constantIndex);
    }

    /// <summary>
    /// Adds a merge point for each instruction that a branch or an exception leads to.
    /// </summary>
    void AddMergePoints()
    {
        for (var i = 0; i <= _code.Count; i++)
            if (_code.GetIncomingBranchCount(i) > 0)
                _analysis.AddMergePoint(i, isDeclared: false);
    }

    #endregion

    #region Passes

    /// <summary>
    /// Goes through all instructions from the first one to the last one.
    /// </summary>
    /// <param name="usesTypeChecking"></param>
    void VerifyAllInstructions(bool usesTypeChecking)
    {
        _analysis.BeginPass();
        _merger.BeginPass();
        _state.SetToMethodEntry();

        // the end of the code counts, too, because it must not be reached
        for (var i = 0; i <= _code.Count; i++)
        {
            if (_analysis[i].MergePoint is { } mergePoint)
                PassMergePoint(mergePoint);

            if (_state.HasTypes)
                VerifyInstruction(i);
            else if (usesTypeChecking && i < _code.Count)
                throw new BytecodeVerificationException(_code[i].Offset, "Expecting a stack map frame");
        }
    }

    /// <summary>
    /// Goes on at a merge point that comes next in the code.
    /// </summary>
    /// <param name="mergePoint"></param>
    void PassMergePoint(MergePoint mergePoint)
    {
        if (_state.HasTypes)
            _merger.MergeInto(mergePoint);

        mergePoint.IsVisited = true;

        // without types nothing has arrived here so far
        if (mergePoint.HasTypes)
            _merger.Enter(mergePoint);
    }

    /// <summary>
    /// Verifies an instruction and records what is known about it.
    /// </summary>
    /// <param name="index"></param>
    void VerifyInstruction(int index)
    {
        _state.InstructionIndex = index;

        ref var state = ref _analysis[index];
        state.IsReachable = _state.IsReachable;
        state.IsThisUninitialized = _state.IsThisUninitialized;
        state.ConversionCount = 0;
        state.IncomingStackNode = _state.Stack.TopNode;

        if (_state.HaveLocalsChanged || state.BeginsExceptionRange)
            _merger.MergeIntoExceptionHandlers();

        _instructions.Verify();
        state.OutgoingStackNode = _state.Stack.TopNode;
    }

    /// <summary>
    /// Verifies the code after the merge points whose types have changed until none changes any more (the algorithm of JVMS 4.10.2.2). A pass
    /// over all instructions for each change would take forever for some methods.
    /// </summary>
    void VerifyUntilStable()
    {
        while (_merger.FindChanged() is { } mergePoint)
        {
            // only the types at the merge points count until the next pass over all instructions
            _analysis.BeginPass();
            _merger.Enter(mergePoint);

            var index = mergePoint.InstructionIndex;
            do
                VerifyInstruction(index++);
            while (_state.HasTypes && _analysis[index].MergePoint == null);

            if (_state.HasTypes)
                _merger.MergeInto(index);
        }
    }

    /// <summary>
    /// Replaces jsr and ret by goto. Every call of a subroutine has a copy of its own, so each of them always leads to the same
    /// instruction.
    /// </summary>
    void ReplaceSubroutineInstructions()
    {
        for (var i = 0; i < _code.Count; i++)
            if (_code[i].OpCode == OpCode.Jsr)
                _code.Replace(i, JvmInstruction.CreateBranch(OpCode.Goto, _code[i].Offset, _code[i].BranchTarget));

        foreach (var (index, target) in _instructions.ReturnTargets)
            _code.Replace(index, JvmInstruction.CreateBranch(OpCode.Goto, _code[index].Offset, target));
    }

    #endregion

    #region Fields and methods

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
