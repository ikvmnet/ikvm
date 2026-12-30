using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The variables of the CIL of a method while the analyzer finds them. Each becomes a local variable or an argument. In the end
/// <see cref="CilVariableInfo{TJvmType}"/> says what is known about each of them.
/// </summary>
/// <remarks>
/// <para>
/// They aren't the local variables of the Java code, because that uses one and the same for things that have nothing to do with each
/// other. So the analyzer makes a new variable of each store, and one of several where instructions can load what any of them has stored. By that
/// each variable can have an exact type.
/// </para>
/// <para>
/// If two variables turn out to be the same, they are united, and one of them represents the other from then on. This is a union-find
/// structure.
/// </para>
/// </remarks>
/// <typeparam name="TContext">What answers the questions about types.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class CilVariables<TContext, TJvmType>
    where TContext : IVerificationTypeSystemContext<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// What is known about a variable.
    /// </summary>
    struct Variable
    {

        /// <summary>
        /// Another variable that this one has been united with, or the variable itself. In the first case only that one counts.
        /// </summary>
        public CilVariable Representative;

        /// <summary>
        /// What the values are in the Java code.
        /// </summary>
        public VariableOrigin Origin;

        /// <summary>
        /// The most specific type that all values have which are stored in the variable: null as long as there are no others, top if they are
        /// objects that have nothing in common for sure.
        /// </summary>
        public VerificationType<TJvmType> Type;

        /// <summary>
        /// How many instructions of the Java code load the variable.
        /// </summary>
        public int LoadCount;

        /// <summary>
        /// The variable of the same local variable before this store, or <see cref="CilVariable.None"/> if there was none.
        /// </summary>
        public CilVariable Previous;

        /// <summary>
        /// Whether the only value that isn't null is an object that has just been created.
        /// </summary>
        public bool HoldsNewObject;

    }

    /// <summary>
    /// How many variables of a method may have a local variable of their own because of a new object.
    /// </summary>
    /// <remarks>
    /// The JIT of .NET 10 keeps such an object in the stack frame, and clears the whole frame whenever the method is called, even if a switch then only executes a
    /// small part of the method. With more than 2,000 local variables it doesn't optimize the method at all, and .NET allows 65,535.
    /// </remarks>
    const int MaxNewObjectCount = 50;

    readonly VerificationTypeSystem<TContext, TJvmType> _types;
    readonly ArrayBuilder<Variable> _variables = new();

    /// <summary>
    /// The types of the parameters in the signature of the method. In an instance method "this" is the first one.
    /// </summary>
    readonly ArrayBuilder<VerificationType<TJvmType>> _parameterTypes = new();

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="types"></param>
    public CilVariables(VerificationTypeSystem<TContext, TJvmType> types)
    {
        _types = types;
    }

    /// <summary>
    /// Removes all variables, to begin with another method.
    /// </summary>
    public void Clear()
    {
        _parameterTypes.Clear();
        _variables.Clear();
        _variables.Add(default);        // for CilVariable.None
    }

    /// <summary>
    /// Gets the number of variables, with <see cref="CilVariable.None"/>.
    /// </summary>
    public int Count => _variables.Count;

    /// <summary>
    /// Gets the number of parameters. Their variables are the first ones.
    /// </summary>
    public int ParameterCount => _parameterTypes.Count;

    #region Adding variables

    /// <summary>
    /// Adds the variable of the next parameter.
    /// </summary>
    /// <param name="type">The type in the signature.</param>
    /// <param name="localIndex">The local variable that the argument is in.</param>
    /// <returns></returns>
    public CilVariable AddParameter(VerificationType<TJvmType> type, int localIndex)
    {
        _parameterTypes.Add(type);
        return AddWithValue(new(VariableOriginKind.LocalVariable, localIndex), type);
    }

    /// <summary>
    /// Adds a variable in which nothing has been stored yet.
    /// </summary>
    /// <param name="origin"></param>
    /// <returns></returns>
    public CilVariable Add(VariableOrigin origin) => AddWithValue(origin, _types.Null);

    /// <summary>
    /// Adds a variable for a value.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="valueType"></param>
    /// <param name="previous">The variable that the same local variable of the Java code was before, if there was one.</param>
    /// <param name="isNewObject">Whether the value is an object that has just been created.</param>
    /// <returns></returns>
    public CilVariable AddWithValue(VariableOrigin origin, VerificationType<TJvmType> valueType, CilVariable previous = default, bool isNewObject = false)
    {
        var variable = new CilVariable(_variables.Count);
        _variables.Add(new() { Representative = variable, Origin = origin, Type = GetCertainType(valueType), Previous = previous, HoldsNewObject = isNewObject });
        return variable;
    }

    #endregion

    #region Uniting variables

    /// <summary>
    /// Gets the variable that represents all those which have been united with it.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    CilVariable GetRepresentative(CilVariable variable)
    {
        while (Get(variable).Representative != variable)
        {
            // path halving: it makes the way shorter for the next search
            ref var next = ref Get(variable).Representative;
            next = Get(next).Representative;
            variable = next;
        }

        return variable;
    }

    /// <summary>
    /// Gets what is known about a variable, or about all variables that have been united with it if it represents them.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    ref Variable Get(CilVariable variable) => ref _variables[variable.Number];

    /// <summary>
    /// Makes one variable of two.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="mergedType">What is known about a value that can come from either of them.</param>
    public void Unite(CilVariable first, CilVariable second, VerificationType<TJvmType> mergedType)
    {
        (first, second) = (GetRepresentative(first), GetRepresentative(second));
        if (first == second)
            return;

        // the one with the lower number stays, so that a parameter is still one afterwards
        if (second.Number < first.Number)
            (first, second) = (second, first);

        ref var variable = ref Get(first);
        variable.HoldsNewObject = Get(second).Type.Kind == JvmTypeKind.Null ? variable.HoldsNewObject : variable.Type.Kind == JvmTypeKind.Null && Get(second).HoldsNewObject;
        variable.Type = GetCommonType(variable.Type, Get(second).Type, mergedType);
        variable.LoadCount += Get(second).LoadCount;
        Get(second).Representative = first;
    }

    /// <summary>
    /// Makes one variable of those of two values that arrive at a merge point.
    /// </summary>
    /// <param name="known">The variable at the merge point, or <see cref="CilVariable.None"/> if this is the first value that arrives.</param>
    /// <param name="arriving"></param>
    /// <param name="mergedType"></param>
    /// <returns>The variable at the merge point.</returns>
    public CilVariable Merge(CilVariable known, CilVariable arriving, in VerificationType<TJvmType> mergedType)
    {
        if (known.IsNone)
            return arriving;

        if (!known.Equals(arriving))
            Unite(known, arriving, mergedType);

        return known;
    }

    /// <summary>
    /// Makes one variable of two that have the same name in the source. If the class file is wrong and one of them is a number and the other
    /// an object, they stay as they are.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    public void UniteNamed(CilVariable first, CilVariable second)
    {
        var (firstType, secondType) = (GetType(first), GetType(second));
        if (firstType.IsObject && secondType.IsObject)
            Unite(first, second, _types.GetCommonSuperclass(firstType, secondType));
        else if (_types.IsSame(_types.ToComputationalType(firstType), _types.ToComputationalType(secondType)) || HoldsReferences(firstType) && HoldsReferences(secondType))
            Unite(first, second, VerificationType<TJvmType>.Top);
    }

    /// <summary>
    /// Gets whether a variable of a type holds references to objects of any class.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool HoldsReferences(VerificationType<TJvmType> type) => type.IsObjectOrNull || type.IsTop;

    /// <summary>
    /// Notes that a value is stored in a variable.
    /// </summary>
    /// <param name="variable"></param>
    /// <param name="valueType"></param>
    /// <param name="mergedType">What is known about the variable afterwards, whatever has been stored in it.</param>
    public void AddValue(CilVariable variable, VerificationType<TJvmType> valueType, VerificationType<TJvmType> mergedType)
    {
        ref var representative = ref Get(GetRepresentative(variable));
        representative.Type = GetCommonType(representative.Type, GetCertainType(valueType), mergedType);
    }

    /// <summary>
    /// Gets what is certain about a value: if the analyzer hasn't checked its class, it can be any object.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    VerificationType<TJvmType> GetCertainType(VerificationType<TJvmType> type) => type.IsUnchecked ? VerificationType<TJvmType>.Top : type;

    /// <summary>
    /// Gets the most specific type that two types have in common.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="mergedType">
    /// The type that the analyzer has found for both, which may be a superclass of them. It can't be taken without a look, because the analyzer
    /// doesn't check interfaces.
    /// </param>
    /// <returns></returns>
    VerificationType<TJvmType> GetCommonType(VerificationType<TJvmType> first, VerificationType<TJvmType> second, VerificationType<TJvmType> mergedType)
    {
        if (_types.IsSame(first, second) || second.Kind == JvmTypeKind.Null)
            return first;

        if (first.Kind == JvmTypeKind.Null)
            return second;

        if (first.IsTop || second.IsTop)
            return VerificationType<TJvmType>.Top;

        if (first.IsInt)
            return _types.Int;

        if (IsCertainlyAssignable(second, first))
            return first;

        if (IsCertainlyAssignable(first, second))
            return second;

        mergedType = GetCertainType(mergedType);
        return mergedType.IsObject && IsCertainlyAssignable(first, mergedType) && IsCertainlyAssignable(second, mergedType) ? mergedType : VerificationType<TJvmType>.Top;
    }

    /// <summary>
    /// Gets whether every object of one type is certain to be one of another type.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsCertainlyAssignable(VerificationType<TJvmType> source, VerificationType<TJvmType> target) => _types.GetAssignability(source, target) == Assignability.Assignable;

    #endregion

    #region Loads and stores

    /// <summary>
    /// Notes that an instruction of the Java code loads a variable.
    /// </summary>
    /// <param name="variable"></param>
    public void AddLoad(CilVariable variable) => Get(GetRepresentative(variable)).LoadCount++;

    /// <summary>
    /// Notes that an instruction which loads a variable is never executed.
    /// </summary>
    /// <param name="variable"></param>
    public void RemoveLoad(CilVariable variable) => Get(GetRepresentative(variable)).LoadCount--;

    /// <summary>
    /// Gets how many instructions of the Java code load a variable. If there are none, it doesn't matter what is stored in it.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    int GetLoadCount(CilVariable variable) => Get(GetRepresentative(variable)).LoadCount;

    /// <summary>
    /// Finds the variable in which null has to be stored if the Java code stores it in a variable that is never loaded. Returns
    /// <see cref="CilVariable.None"/> if there is none.
    /// </summary>
    /// <remarks>
    /// Such a store means that the program doesn't need an object any more, so that the garbage collector can free it. As long as code isn't
    /// optimized, .NET keeps everything alive that is in a local variable. So null has to replace the object in the variable that still
    /// has it.
    /// </remarks>
    /// <param name="variable"></param>
    /// <returns></returns>
    CilVariable FindVariableToClear(CilVariable variable)
    {
        var loaded = variable;
        while (loaded != CilVariable.None && GetLoadCount(loaded) == 0)
            loaded = Get(loaded).Previous;

        // code that stores null again and again shouldn't go back all the way each time
        while (variable != loaded)
        {
            var previous = Get(variable).Previous;
            Get(variable).Previous = loaded;
            variable = previous;
        }

        return loaded != CilVariable.None && GetType(loaded).Kind is JvmTypeKind.Object or JvmTypeKind.Top ? loaded : CilVariable.None;
    }

    #endregion

    #region Results

    /// <summary>
    /// Gets the most specific type that all values have which are stored in a variable.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    VerificationType<TJvmType> GetType(CilVariable variable) => Get(GetRepresentative(variable)).Type;

    /// <summary>
    /// Gets whether a variable holds a value that exists in .NET. What an instruction new or jsr pushes only exists for the analyzer.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    public bool HasValue(CilVariable variable) => variable != CilVariable.None && GetType(variable).Kind is not (JvmTypeKind.Uninitialized or JvmTypeKind.ReturnAddress);

    /// <summary>
    /// Gets what the values of a variable are in the Java code.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    public VariableOrigin GetOrigin(CilVariable variable) => Get(GetRepresentative(variable)).Origin;

    /// <summary>
    /// Gives a variable a name for a debugger. Then no other variable may share its place, and it counts as loaded, because the debugger
    /// looks at it.
    /// </summary>
    /// <param name="variable"></param>
    /// <param name="index">The index of the name, which is different for every variable.</param>
    public void SetNamed(CilVariable variable, int index)
    {
        ref var representative = ref Get(GetRepresentative(variable));
        representative.Origin = new(VariableOriginKind.NamedLocalVariable, index);
        representative.LoadCount++;
    }

    /// <summary>
    /// Gets how many instructions load each variable in the end, by its number.
    /// </summary>
    /// <returns></returns>
    public int[] GetLoadCounts()
    {
        var counts = new int[_variables.Count];
        for (var i = 1; i < counts.Length; i++)
            counts[i] = GetLoadCount(new(i));

        return counts;
    }

    /// <summary>
    /// Gets what is known about each variable in the end, by its number. The same is true for all that have been united.
    /// </summary>
    /// <returns></returns>
    public CilVariableInfo<TJvmType>[] ToArray()
    {
        var infos = new CilVariableInfo<TJvmType>[_variables.Count];
        var newObjectCount = 0;
        for (var i = 1; i < infos.Length; i++)
        {
            var variable = new CilVariable(i);
            var representative = GetRepresentative(variable);
            ref var known = ref Get(representative);

            // the representative comes first, because it has the lowest number
            if (known.HoldsNewObject && representative == variable && ++newObjectCount > MaxNewObjectCount)
                known.HoldsNewObject = false;

            var origin = known.HoldsNewObject ? new(VariableOriginKind.NewObject, representative.Number) : known.Origin;
            infos[i] = new(origin, known.Type, GetArgumentIndex(representative), known.LoadCount == 0 ? FindVariableToClear(variable) : CilVariable.None);
        }

        return infos;
    }

    /// <summary>
    /// Gets <see cref="CilVariableInfo{TJvmType}.ArgumentIndex"/> of a variable.
    /// </summary>
    /// <param name="representative">A variable that represents itself.</param>
    /// <returns></returns>
    int GetArgumentIndex(CilVariable representative)
    {
        // the variables of the parameters are the first ones
        var index = representative.Number - CilVariable.FromParameter(0).Number;
        return index < _parameterTypes.Count && _types.IsSame(_parameterTypes[index], Get(representative).Type) ? index : CilVariableInfo<TJvmType>.NoArgument;
    }

    #endregion

}
