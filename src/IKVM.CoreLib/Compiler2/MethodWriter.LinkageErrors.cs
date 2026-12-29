using System.Reflection.Metadata;
using System.Text;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Linkage errors: Java only finds out that an instruction refers to something that it can't use when the instruction is executed. So the code
/// throws the error there. Some of it is known before, the rest is looked for when the code is executed.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    #region Throwing

    /// <summary>
    /// Writes an instruction that throws an error instead of what the Java code wants, and tells the user of ikvmc about it.
    /// </summary>
    /// <param name="error"></param>
    void EmitError(in LinkageError error)
    {
        _context.ReportError(error, _method);
        if (error.Error == HardError.IllegalAccessException)
            EmitThrowIllegalAccess(error.Message);
        else
            EmitThrow(_il, "java.lang." + error.Error, error.Message);
    }

    /// <summary>
    /// Writes the throw of a new exception.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="className"></param>
    /// <param name="message"></param>
    void EmitThrow(TCilGenerator il, string className, string? message = null) => _context.EmitThrow(_context.LoadClass(className), il, message);

    /// <summary>
    /// Writes the throw of the error that the JDK throws if a method handle constant can't be used: an IncompatibleClassChangeError with an
    /// IllegalAccessException as its cause.
    /// </summary>
    /// <param name="message"></param>
    void EmitThrowIllegalAccess(string message)
    {
        _context.EmitNewobj(GetLibraryMethod("java.lang.IncompatibleClassChangeError", StringConstants.INIT, StringConstants.SIG_VOID), _il);
        _il.EmitLdstr(message);
        _context.EmitNewobj(GetLibraryMethod("java.lang.IllegalAccessException", StringConstants.INIT, "(Ljava.lang.String;)V"), _il);
        _context.EmitCallvirt(GetLibraryMethod("java.lang.Throwable", "initCause", "(Ljava.lang.Throwable;)Ljava.lang.Throwable;"), _il);
        _il.Emit(ILOpCode.Throw);
    }

    /// <summary>
    /// Gets a method of the class library.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    TJvmMethod GetLibraryMethod(string className, string name, string descriptor) => GetLibraryMethod(_context.LoadClass(className), name, descriptor);

    /// <summary>
    /// Gets a method that a class of the class library is certain to have.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    TJvmMethod GetLibraryMethod(TJvmType type, string name, string descriptor) => _context.GetMethod(type, name, descriptor, inherit: false)!;

    #endregion

    #region Classes

    /// <summary>
    /// Finds the error for something that needs a class which can't be loaded. Usually it is looked for again when the code is executed, but the
    /// user can want to know at once.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    LinkageError? FindMissingClass(TJvmType type) => !_context.BindsDynamically && _context.IsUnloadable(type) ? new(HardError.NoClassDefFoundError, _context.GetName(type)) : null;

    /// <summary>
    /// Finds the error for a method type with a class that can't be loaded.
    /// </summary>
    /// <param name="constantIndex">The constant for the method type.</param>
    /// <returns></returns>
    LinkageError? FindMissingClassInDescriptor(int constantIndex)
    {
        foreach (var type in GetParameterTypes(constantIndex))
            if (FindMissingClass(type) is { } error)
                return error;

        return FindMissingClass(_context.GetReturnType(constantIndex));
    }

    /// <summary>
    /// Finds the error that the JVM throws when an instruction uses a class that it can't use.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="createsObject">
    /// Whether an object or an array is created. The other instructions also accept null, so they only need the class if there is an object.
    /// </param>
    /// <returns><c>null</c> if the class can be used.</returns>
    LinkageError? FindClassError(TJvmType type, bool createsObject)
    {
        if (_context.IsUnloadable(type))
            return createsObject ? FindMissingClass(type) : null;

        return IsAccessible(type) ? null : new(HardError.IllegalAccessError, $"Try to access class {_context.GetName(type)} from class {_context.GetName(_currentClass)}");
    }

    /// <summary>
    /// Gets whether the current class or its host class can use a class (JVMS 5.4.4).
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsAccessible(TJvmType type) => _context.IsAccessibleFrom(type, _currentClass) || _context.IsAccessibleFrom(type, _context.HostClass);

    #endregion

    #region Fields

    /// <summary>
    /// Finds the error that the JVM throws when an instruction accesses a field that it can't access (JVMS 5.4.3.2 and 6.5).
    /// </summary>
    /// <param name="instruction"></param>
    /// <param name="directField">Receives the field if .NET can access it directly (see <see cref="GetDirectField"/>), otherwise nil.</param>
    /// <returns><c>null</c> if the field can be accessed.</returns>
    LinkageError? FindFieldError(in JvmInstruction instruction, out TJvmField? directField)
    {
        directField = default;
        var constantIndex = instruction.ConstantIndex;
        var type = _context.GetClass(constantIndex);
        if (_context.IsUnloadable(type))
            return FindMissingClass(type);

        var field = _context.GetField(constantIndex);
        if (_context.IsNil(field))
            return new(HardError.NoSuchFieldError, $"{_context.GetConstantClassName(constantIndex)}.{_context.GetConstantName(constantIndex)}");

        if (_context.IsStatic(field) != (instruction.OpCode is OpCode.GetStatic or OpCode.PutStatic))
            return new(HardError.IncompatibleClassChangeError, "Static field access to non-static field (or v.v.)");

        if (IsAccessibleWithoutHostRights(field, type))
            directField = field;
        else if (!_context.IsAccessibleFrom(field, type, _context.HostClass))
            return new(HardError.IllegalAccessError, $"Try to access field {GetDisplayName(field)} from class {_context.GetName(_currentClass)}");

        var isForbidden = instruction.StoresField && _context.IsFinal(field) && !CanStoreFinal(field);
        return isForbidden ? new(HardError.IllegalAccessError, $"Field {GetDisplayName(field)} is final") : null;
    }

    /// <summary>
    /// Gets whether the current class itself can use a field. If only the host class can, the field is looked for when the code is executed, with the
    /// rights of that class.
    /// </summary>
    /// <param name="field"></param>
    /// <param name="type">The class that the constant names.</param>
    /// <returns></returns>
    bool IsAccessibleWithoutHostRights(TJvmField field, TJvmType type) =>
        _context.IsAccessibleFrom(field, type, _currentClass)
        || _context.IsProtectedInOtherPackage(field, type);       // the analyzer has made sure that the object is one of the current class

    /// <summary>
    /// Gets whether the method can store into a final field: the field has to belong to the class, and if
    /// <see cref="IMethodWriterContext{TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod}.ChecksFinalStores"/>
    /// says so, the method has to be an initializer.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    bool CanStoreFinal(TJvmField field)
    {
        if (!_context.IsSameType(_context.GetDeclaringType(field), _currentClass))
            return false;

        return !_context.ChecksFinalStores || (_context.IsStatic(field) ? _context.IsStaticInitializer(_method) : _context.IsConstructor(_method));
    }

    /// <summary>
    /// Gets the name of a field with that of its class, for a message.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    string GetDisplayName(TJvmField field) => _context.GetName(_context.GetDeclaringType(field)) + "." + _context.GetName(field);

    #endregion

    #region Methods

    /// <summary>
    /// Finds the error that the JVM throws when an instruction calls a method that it can't call (JVMS 5.4.3.3, 5.4.3.4 and 6.5).
    /// </summary>
    /// <param name="instruction">The instruction. The class that it names has to be there.</param>
    /// <param name="method">The method, or nil if there is none.</param>
    /// <param name="usesHostRights">Receives whether only the host class can call the method.</param>
    /// <returns><c>null</c> if the method can be called.</returns>
    LinkageError? FindMethodError(in JvmInstruction instruction, TJvmMethod? method, out bool usesHostRights)
    {
        usesHostRights = false;
        var constantIndex = instruction.ConstantIndex;
        var type = _context.GetClass(constantIndex);
        var isStatic = instruction.OpCode == OpCode.InvokeStatic;
        var isSpecial = instruction.OpCode == OpCode.InvokeSpecial;
        var isInterface = instruction.OpCode == OpCode.InvokeInterface;

        if (isInterface && !_context.IsInterface(type))
            return new(HardError.IncompatibleClassChangeError, "invokeinterface on non-interface");

        // since Java 8 interfaces can have static and private methods, for which there are the other two instructions
        var allowsInterfaceMethods = _context.Version >= ClassFormatVersion.Java8;
        if (!isInterface && _context.IsInterface(type) && !(allowsInterfaceMethods && (isStatic || isSpecial)))
            return new(HardError.IncompatibleClassChangeError, allowsInterfaceMethods
                ? "interface method must be invoked using invokeinterface, invokespecial or invokestatic"
                : "interface method must be invoked using invokeinterface");

        if (_context.IsNil(method))
            return new(HardError.NoSuchMethodError, GetDisplayName(constantIndex));

        if (_context.FindLoaderConstraintViolation(method, constantIndex) is { } violation)
            return new(HardError.LinkageError, violation);

        if (_context.IsStatic(method) != isStatic)
            return new(HardError.IncompatibleClassChangeError, "static call to non-static method (or v.v.)");

        if (isSpecial && _context.IsAbstract(method))
            return new(HardError.AbstractMethodError, GetDisplayName(constantIndex));

        usesHostRights = !IsAccessibleWithoutHostRights(method, type);
        if (usesHostRights && !_context.IsAccessibleFrom(method, type, _context.HostClass))
            return new(HardError.IllegalAccessError, $"tried to access method {ToInternalName(_context.GetName(_context.GetDeclaringType(method)))}.{_context.GetConstantName(constantIndex)}{ToInternalName(_context.GetConstantDescriptor(constantIndex))} from class {ToInternalName(_context.GetName(_currentClass))}");

        return null;
    }

    /// <summary>
    /// Gets whether the current class itself can call a method. If only the host class can, the method is looked for when the code is executed, with
    /// the rights of that class.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="type">The class that the constant names.</param>
    /// <returns></returns>
    bool IsAccessibleWithoutHostRights(TJvmMethod method, TJvmType type) =>
        _context.IsAccessibleFrom(method, type, _currentClass)
        || _context.IsProtectedInOtherPackage(method, type);       // the analyzer has made sure that the object is one of the current class

    /// <summary>
    /// Gets the name of a method as a constant has it, for a message.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    string GetDisplayName(int constantIndex) => $"{_context.GetConstantClassName(constantIndex)}.{_context.GetConstantName(constantIndex)}{_context.GetConstantDescriptor(constantIndex)}";

    /// <summary>
    /// Gets a name as class files contain it (JVMS 4.2.1).
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    static string ToInternalName(string name) => name.Replace('.', '/');

    #endregion

    #region Method handles

    /// <summary>
    /// Finds the error that the JVM throws when a method handle constant can't be resolved (JVMS 5.4.3.5).
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <returns><c>null</c> if it can be resolved.</returns>
    LinkageError? FindMethodHandleError(int constantIndex)
    {
        var kind = _context.GetMethodHandleKind(constantIndex);
        var reference = _context.GetMethodHandleReference(constantIndex);
        var type = _context.GetClass(reference);
        if (_context.IsUnloadable(type))
            return FindMissingClass(type);

        if (!_context.IsAccessibleFrom(type, _currentClass))
            return new(HardError.IllegalAccessError, $"tried to access class {_context.GetConstantClassName(reference)} from class {_context.GetName(_currentClass)}");

        if (kind == MethodHandleKind.InvokeVirtual && _context.GetConstantName(reference) is "invoke" or "invokeExact" && _context.IsSameType(type, _context.TypeOfJavaLangInvokeMethodHandle))
            return null;

        var isStatic = kind is MethodHandleKind.GetStatic or MethodHandleKind.PutStatic or MethodHandleKind.InvokeStatic;
        bool isAccessible;
        if (kind is >= MethodHandleKind.GetField and <= MethodHandleKind.PutStatic)
        {
            var field = _context.GetField(reference);
            if (_context.IsNil(field) || _context.IsStatic(field) != isStatic)
                return new(HardError.NoSuchFieldError, _context.GetConstantName(reference));

            isAccessible = _context.IsAccessibleFrom(field, type, _currentClass) || _context.IsProtected(field) && _context.IsSubTypeOf(_currentClass, _context.GetDeclaringType(field));
        }
        else
        {
            var method = _context.GetMethod(reference);
            if (_context.IsNil(method) || _context.IsStatic(method) != isStatic)
                return new(HardError.NoSuchMethodError, GetDisplayName(reference));

            // a protected method of a superclass can only be called on objects of the current class, and the method handle makes sure of that
            isAccessible = _context.IsAccessibleFrom(method, type, _currentClass) || _context.IsProtected(method) && _context.IsSubTypeOf(_currentClass, _context.GetDeclaringType(method));
        }

        return isAccessible ? null : new(HardError.IllegalAccessException, $"member is private: {_context.GetConstantClassName(reference)}.{_context.GetConstantName(reference)}/{ToSourceDescriptor(_context.GetConstantDescriptor(reference))}/{kind}, from {_context.GetName(_currentClass)}");
    }

    /// <summary>
    /// Gets a descriptor with the names of the types in the Java language, as messages of the JDK contain it: (ILjava.lang.String;)[J becomes
    /// (int,java.lang.String)long[].
    /// </summary>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    static string ToSourceDescriptor(string descriptor)
    {
        var text = new StringBuilder();
        for (var i = 0; i < descriptor.Length; i++)
        {
            if (descriptor[i] is '(' or ')')
            {
                text.Append(descriptor[i]);
                continue;
            }

            if (text.Length > 0 && text[text.Length - 1] is not ('(' or ')'))
                text.Append(',');

            var dimensionCount = 0;
            for (; descriptor[i] == '['; i++)
                dimensionCount++;

            var end = descriptor[i] == 'L' ? descriptor.IndexOf(';', i) : i;
            text.Append(descriptor[i] switch
            {
                'V' => "void",
                'Z' => "boolean",
                'B' => "byte",
                'C' => "char",
                'S' => "short",
                'I' => "int",
                'J' => "long",
                'F' => "float",
                'D' => "double",
                _ => descriptor.Substring(i + 1, end - i - 1),
            });

            for (; dimensionCount > 0; dimensionCount--)
                text.Append("[]");

            i = end;
        }

        return text.ToString();
    }

    #endregion

}
