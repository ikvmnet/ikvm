using System;
using System.Reflection.Metadata;
using System.Text;

using IKVM.ByteCode;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Linkage errors: Java only finds out that an instruction refers to something that it can't use when the instruction is executed. So the code
/// throws the error there. The type system finds some of it out before, the rest is looked for when the code is executed.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    #region Throwing

    /// <summary>
    /// Writes an instruction that throws an error instead of what the Java code wants, and tells the user of ikvmc about it.
    /// </summary>
    /// <param name="error"></param>
    void EmitError(in LinkageError error)
    {
        ReportError(error);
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
    void EmitThrow(TCodeEmitter il, string className, string? message = null) => _system.EmitThrow(_system.LoadClassCritical(className), il, message);

    /// <summary>
    /// Writes what the JDK throws if a method handle constant can't be used: an IncompatibleClassChangeError with an IllegalAccessException as
    /// its cause.
    /// </summary>
    /// <param name="message"></param>
    void EmitThrowIllegalAccess(string message)
    {
        _system.EmitNewobj(GetLinkedMethod("java.lang.IncompatibleClassChangeError", StringConstants.INIT, StringConstants.SIG_VOID), _il);
        _il.EmitLdstr(message);
        _system.EmitNewobj(GetLinkedMethod("java.lang.IllegalAccessException", StringConstants.INIT, "(Ljava.lang.String;)V"), _il);
        _system.EmitCallvirt(GetLinkedMethod("java.lang.Throwable", "initCause", "(Ljava.lang.Throwable;)Ljava.lang.Throwable;"), _il);
        _il.Emit(ILOpCode.Throw);
    }

    /// <summary>
    /// Gets a method of the class library.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    TJvmMethod GetLinkedMethod(string className, string name, string descriptor)
    {
        var method = _system.GetMethod(_system.LoadClassCritical(className), name, descriptor, false)!;
        _system.EnsureLinked(method, LoadMode.Link);
        return method;
    }

    /// <summary>
    /// Tells the user of ikvmc about an error.
    /// </summary>
    /// <param name="error"></param>
    void ReportError(in LinkageError error)
    {
        var diagnostics = _compilingClass.Diagnostics;
        var methodName = _classFile.Name + "." + _system.GetName(_member) + _system.GetSignature(_member);
        switch (error.Error)
        {
            case HardError.NoClassDefFoundError:
                diagnostics.EmittedNoClassDefFoundError(methodName, error.Message);
                break;
            case HardError.IllegalAccessError or HardError.IllegalAccessException:
                diagnostics.EmittedIllegalAccessError(methodName, error.Message);
                break;
            case HardError.InstantiationError:
                diagnostics.EmittedInstantiationError(methodName, error.Message);
                break;
            case HardError.IncompatibleClassChangeError:
                diagnostics.EmittedIncompatibleClassChangeError(methodName, error.Message);
                break;
            case HardError.NoSuchFieldError:
                diagnostics.EmittedNoSuchFieldError(methodName, error.Message);
                break;
            case HardError.AbstractMethodError:
                diagnostics.EmittedAbstractMethodError(methodName, error.Message);
                break;
            case HardError.NoSuchMethodError:
                diagnostics.EmittedNoSuchMethodError(methodName, error.Message);
                break;
            case HardError.LinkageError:
                diagnostics.EmittedLinkageError(methodName, error.Message);
                break;
            default:
                throw new InvalidOperationException();
        }
    }

    #endregion

    #region Classes

    /// <summary>
    /// Finds the error for something that needs a class which can't be loaded. Usually it is looked for again when the code is executed, but the
    /// user can want to know at once.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    LinkageError? FindMissingClass(TJvmType type) => !_options.BindsDynamically && _system.IsUnloadable(type) ? new(HardError.NoClassDefFoundError, _linker.GetName(type)) : null;

    /// <summary>
    /// Finds the error for a method type with a class that can't be loaded.
    /// </summary>
    /// <param name="methodType"></param>
    /// <returns></returns>
    LinkageError? FindMissingClass(ConstantPoolItemMethodType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> methodType)
    {
        foreach (var type in methodType.GetArgTypes())
            if (FindMissingClass(type) is { } error)
                return error;

        return FindMissingClass(methodType.GetRetType());
    }

    /// <summary>
    /// Finds the error that the JVM throws when an instruction uses a class that it can't use.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="createsObject">
    /// Whether an object or an array is created. The other instructions also accept null, so they only need the class if there is an object.
    /// </param>
    /// <returns><c>null</c> if the class can be used.</returns>
    LinkageError? FindError(TJvmType type, bool createsObject)
    {
        if (_system.IsUnloadable(type))
            return createsObject ? FindMissingClass(type) : null;

        return IsAccessible(type) ? null : new(HardError.IllegalAccessError, $"Try to access class {_linker.GetName(type)} from class {_linker.GetName(_currentClass)}");
    }

    /// <summary>
    /// Gets whether the current class or its host class can use a class (JVMS 5.4.4).
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsAccessible(TJvmType type) => _system.IsAccessibleFrom(type, _currentClass) || !_system.IsNil(_hostClass) && _system.IsAccessibleFrom(type, _hostClass);

    /// <summary>
    /// Gets whether the current class itself can use a field or a method. If only the host class can, the member is looked for when the code is
    /// executed, with the rights of that class.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="type">The class that the constant names.</param>
    /// <returns></returns>
    bool IsAccessibleWithoutHostRights(TJvmMember member, TJvmType type) =>
        _linker.IsAccessibleFrom(member, type, _currentClass, type)
        || _verifier.IsProtectedInOtherPackage(member, type);       // the verifier has made sure that the object is one of the current class

    /// <summary>
    /// Gets whether there is a host class, and it can use a field or a method.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="type">The class that the constant names.</param>
    /// <returns></returns>
    bool IsAccessibleFromHost(TJvmMember member, TJvmType type) => !_system.IsNil(_hostClass) && _linker.IsAccessibleFrom(member, type, _hostClass, type);

    #endregion

    #region Fields

    /// <summary>
    /// Finds the error that the JVM throws when an instruction accesses a field that it can't access (JVMS 5.4.3.2 and 6.5).
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="opCode"></param>
    /// <returns><c>null</c> if the field can be accessed.</returns>
    LinkageError? FindError(ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, OpCode opCode)
    {
        var type = constant.GetClassType()!;
        if (_system.IsUnloadable(type))
            return FindMissingClass(type);

        var field = constant.GetField();
        if (field == null)
            return new(HardError.NoSuchFieldError, $"{constant.Class}.{constant.Name}");

        if (_system.IsStatic(field) != (opCode is OpCode.GetStatic or OpCode.PutStatic))
            return new(HardError.IncompatibleClassChangeError, "Static field access to non-static field (or v.v.)");

        if (!IsAccessibleWithoutHostRights(field, type) && !IsAccessibleFromHost(field, type))
            return new(HardError.IllegalAccessError, $"Try to access field {GetDisplayName(field)} from class {_linker.GetName(_currentClass)}");

        var isForbidden = IsStore(opCode) && _system.IsFinal(field) && !CanStoreFinal(field, opCode);
        return isForbidden ? new(HardError.IllegalAccessError, $"Field {GetDisplayName(field)} is final") : null;
    }

    /// <summary>
    /// Gets whether the method can store into a final field: the field has to belong to the class, and with
    /// <see cref="CompilerOptions.ChecksFinalStores"/> the method has to be an initializer.
    /// </summary>
    /// <param name="field"></param>
    /// <param name="opCode"></param>
    /// <returns></returns>
    bool CanStoreFinal(TJvmField field, OpCode opCode)
    {
        if (!_system.IsSameType(_system.GetDeclaringType(field), _currentClass))
            return false;

        return !_options.ChecksFinalStores || _system.GetName(_member) == (opCode == OpCode.PutStatic ? StringConstants.CLINIT : StringConstants.INIT);
    }

    /// <summary>
    /// Gets the name of a field with that of its class, for a message.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    string GetDisplayName(TJvmField field) => _linker.GetName(_system.GetDeclaringType(field)) + "." + _system.GetName(field);

    #endregion

    #region Methods

    /// <summary>
    /// Finds the error that the JVM throws when an instruction calls a method that it can't call (JVMS 5.4.3.3, 5.4.3.4 and 6.5).
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="method">The method, or <c>null</c> if there is none.</param>
    /// <param name="opCode"></param>
    /// <returns><c>null</c> if the method can be called.</returns>
    LinkageError? FindError(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, TJvmMethod? method, OpCode opCode)
    {
        var type = constant.GetClassType()!;
        var isStatic = opCode == OpCode.InvokeStatic;
        var isSpecial = opCode == OpCode.InvokeSpecial;
        var isInterface = opCode == OpCode.InvokeInterface;

        if (isInterface && !_system.IsInterface(type))
            return new(HardError.IncompatibleClassChangeError, "invokeinterface on non-interface");

        // since Java 8 interfaces can have static and private methods, for which there are the other two instructions
        var allowsInterfaceMethods = _classFile.Version >= ClassFormatVersion.Java8;
        if (!isInterface && _system.IsInterface(type) && !(allowsInterfaceMethods && (isStatic || isSpecial)))
            return new(HardError.IncompatibleClassChangeError, allowsInterfaceMethods
                ? "interface method must be invoked using invokeinterface, invokespecial or invokestatic"
                : "interface method must be invoked using invokeinterface");

        if (method == null)
            return new(HardError.NoSuchMethodError, GetDisplayName(constant));

        if (_system.FindLoaderConstraintViolation(method, type, _currentClass, constant.GetArgTypes()!, constant.GetRetType()!) is { } violation)
            return new(HardError.LinkageError, violation);

        if (_system.IsStatic(method) != isStatic)
            return new(HardError.IncompatibleClassChangeError, "static call to non-static method (or v.v.)");

        if (isSpecial && _system.IsAbstract(method))
            return new(HardError.AbstractMethodError, GetDisplayName(constant));

        if (isInterface && _system.IsPrivate(method))
            return new(HardError.IncompatibleClassChangeError, $"private interface method requires invokespecial, not invokeinterface: method {GetDisplayName(constant)}");

        if (!IsAccessibleWithoutHostRights(method, type) && !IsAccessibleFromHost(method, type))
            return new(HardError.IllegalAccessError, $"tried to access method {ToInternalName(_linker.GetName(_system.GetDeclaringType(method)))}.{constant.Name}{ToInternalName(constant.Signature)} from class {ToInternalName(_linker.GetName(_currentClass))}");

        return null;
    }

    /// <summary>
    /// Gets the name of a method as a constant has it, for a message.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    static string GetDisplayName(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant) => $"{constant.Class}.{constant.Name}{constant.Signature}";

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
    /// <param name="constant"></param>
    /// <returns><c>null</c> if it can be resolved.</returns>
    LinkageError? FindError(ConstantPoolItemMethodHandle<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant)
    {
        var type = constant.GetClassType()!;
        if (_system.IsUnloadable(type))
            return FindMissingClass(type);

        if (!_system.IsAccessibleFrom(type, _currentClass))
            return new(HardError.IllegalAccessError, $"tried to access class {constant.Class} from class {_linker.GetName(_currentClass)}");

        if (constant.Kind == MethodHandleKind.InvokeVirtual && constant.Name is "invoke" or "invokeExact" && _system.IsSameType(type, _system.TypeOfJavaLangInvokeMethodHandle))
            return null;

        var isStatic = constant.Kind is MethodHandleKind.GetStatic or MethodHandleKind.PutStatic or MethodHandleKind.InvokeStatic;
        if (constant.Member is not { } member || _system.IsStatic(member) != isStatic)
            return constant.Kind is >= MethodHandleKind.GetField and <= MethodHandleKind.PutStatic
                ? new(HardError.NoSuchFieldError, constant.Name!)
                : new(HardError.NoSuchMethodError, $"{constant.Class}.{constant.Name}{constant.Signature}");

        // a protected member of a superclass can only be used with objects of the current class, and the method handle makes sure of that
        if (_linker.IsAccessibleFrom(member, type, _currentClass, type) || _system.IsProtected(member) && _system.IsSubTypeOf(_currentClass, _system.GetDeclaringType(member)))
            return null;

        return new(HardError.IllegalAccessException, $"member is private: {constant.Class}.{constant.Name}/{ToSourceDescriptor(constant.Signature!)}/{constant.Kind}, from {_linker.GetName(_currentClass)}");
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
