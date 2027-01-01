#if !FIRST_PASS

using System;
using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.Runtime;

/// <summary>
/// The constant pool with which reflection reads the annotations of a class and its members.
/// </summary>
/// <remarks>
/// It has the constants that the type annotations of the class refer to, in the slots of the class file. Those of the other
/// annotations are added while they are written for reflection.
/// </remarks>
sealed class AnnotationConstantPool : global::sun.reflect.ConstantPool, IConstantPool
{

    readonly RuntimeJavaType type;
    readonly object syncRoot = new object();

    /// <summary>
    /// The slots of the constants that were added, by their values.
    /// </summary>
    Dictionary<object, ushort> slots;

    /// <summary>
    /// The values of the constants by their slots, or <c>null</c> as long as none is needed.
    /// </summary>
    object[] constants;

    /// <summary>
    /// The first slot that can be free. As in a class file, slot 0 is never used.
    /// </summary>
    int nextSlot = 1;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="type">The type of the class.</param>
    internal AnnotationConstantPool(RuntimeJavaType type)
    {
        this.type = type ?? throw new ArgumentNullException(nameof(type));
    }

    /// <summary>
    /// Gets the constants that the type annotations refer to, unless that has been done.
    /// </summary>
    void LoadConstants()
    {
        if (constants != null)
            return;

        var typeAnnotationConstants = type.GetConstantPool();
        lock (syncRoot)
            constants ??= (object[])typeAnnotationConstants?.Clone() ?? [];
    }

    /// <summary>
    /// Gets a constant of a certain type.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="slot">The slot of the constant.</param>
    /// <returns></returns>
    T GetValue<T>(int slot)
    {
        LoadConstants();

        lock (syncRoot)
            if (slot > 0 && slot < constants.Length && constants[slot] is T value)
                return value;

        throw WrongType();
    }

    /// <summary>
    /// Gets the slot of a constant, which is added if necessary.
    /// </summary>
    /// <param name="value">The value of the constant.</param>
    /// <returns></returns>
    ushort GetSlot(object value)
    {
        LoadConstants();

        lock (syncRoot)
        {
            slots ??= new Dictionary<object, ushort>();
            if (slots.TryGetValue(value, out var slot) == false)
                slots.Add(value, slot = Add(value));

            return slot;
        }
    }

    /// <summary>
    /// Adds a floating-point constant, and gets its slot.
    /// </summary>
    /// <remarks>
    /// There can be more than one for the same value. .NET says that -0.0 equals 0.0, so an existing one might be another value.
    /// </remarks>
    /// <param name="value">The value of the constant.</param>
    /// <returns></returns>
    ushort AddFloatingPoint(object value)
    {
        LoadConstants();

        lock (syncRoot)
            return Add(value);
    }

    /// <summary>
    /// Adds a constant to a slot that is free.
    /// </summary>
    /// <param name="value">The value of the constant.</param>
    /// <returns>The slot.</returns>
    ushort Add(object value)
    {
        // the type annotations refer to only some slots, the others are free
        while (nextSlot < constants.Length && constants[nextSlot] != null)
            nextSlot++;

        if (nextSlot >= constants.Length)
            Array.Resize(ref constants, Math.Max(constants.Length * 2, 16));

        constants[nextSlot] = value;
        return checked((ushort)nextSlot);
    }

    /// <summary>
    /// Creates the exception that the JVM throws for a constant of another type.
    /// </summary>
    /// <returns></returns>
    static Exception WrongType()
    {
        return new global::java.lang.IllegalArgumentException("Wrong type at constant pool index");
    }

    /// <inheritdoc />
    public override string getUTF8At(int index) => GetValue<string>(index);

    /// <inheritdoc />
    public override int getIntAt(int index) => GetValue<int>(index);

    /// <inheritdoc />
    public override long getLongAt(int index) => GetValue<long>(index);

    /// <inheritdoc />
    public override float getFloatAt(int index) => GetValue<float>(index);

    /// <inheritdoc />
    public override double getDoubleAt(int index) => GetValue<double>(index);

    /// <inheritdoc />
    /// <remarks>
    /// OpenJDK tries this for the types in class files of a preliminary format, which the runtime doesn't support.
    /// </remarks>
    public override global::java.lang.Class getClassAt(int index) => throw WrongType();

    /// <inheritdoc />
    public Utf8ConstantHandle Get(in Utf8Constant constant) => new Utf8ConstantHandle(GetSlot(constant.Value));

    /// <inheritdoc />
    public IntegerConstantHandle Get(in IntegerConstant constant) => new IntegerConstantHandle(GetSlot(constant.Value));

    /// <inheritdoc />
    public LongConstantHandle Get(in LongConstant constant) => new LongConstantHandle(GetSlot(constant.Value));

    /// <inheritdoc />
    public FloatConstantHandle Get(in FloatConstant constant) => new FloatConstantHandle(AddFloatingPoint(constant.Value));

    /// <inheritdoc />
    public DoubleConstantHandle Get(in DoubleConstant constant) => new DoubleConstantHandle(AddFloatingPoint(constant.Value));

    // annotations don't refer to constants of the other kinds

    /// <inheritdoc />
    public ConstantHandle Get(in Constant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public ClassConstantHandle Get(in ClassConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public StringConstantHandle Get(in StringConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FieldrefConstantHandle Get(in FieldrefConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public MethodrefConstantHandle Get(in MethodrefConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public InterfaceMethodrefConstantHandle Get(in InterfaceMethodrefConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public NameAndTypeConstantHandle Get(in NameAndTypeConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public MethodHandleConstantHandle Get(in MethodHandleConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public MethodTypeConstantHandle Get(in MethodTypeConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public DynamicConstantHandle Get(in DynamicConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public InvokeDynamicConstantHandle Get(in InvokeDynamicConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public ModuleConstantHandle Get(in ModuleConstant constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public PackageConstantHandle Get(in PackageConstant constant) => throw new NotSupportedException();

}

#endif
