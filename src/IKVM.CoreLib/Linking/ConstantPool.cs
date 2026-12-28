using System;

using IKVM.ByteCode;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Linking
{

    /// <summary>
    /// Abstracts a class constant pool. We wrap the class file constants from the underlying decoder so we can track
    /// linking status of them, and so we can support constant pool patching and live objects.
    /// </summary>
    /// <typeparam name="TJvmLinkerSystem"></typeparam>
    /// <typeparam name="TJvmType"></typeparam>
    /// <typeparam name="TJvmMember"></typeparam>
    /// <typeparam name="TJvmField"></typeparam>
    /// <typeparam name="TJvmMethod"></typeparam>
    internal struct ConstantPool<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
        where TJvmType : notnull
        where TJvmMember : class
        where TJvmField : class, TJvmMember
        where TJvmMethod : class, TJvmMember
    {

        readonly ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _classFile;
        readonly ConstantPoolItem<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>[] _items;
        readonly string[] _utf8items;

        /// <summary>
        /// The kind of each constant. A patch doesn't change it: a class stays a class, and another object takes the place of a string.
        /// </summary>
        readonly ConstantKind[] _kinds;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="classFile"></param>
        /// <param name="decoder">The decoder of the class file, which is not kept.</param>
        /// <exception cref="ArgumentNullException"></exception>
        /// <exception cref="ClassFormatException"></exception>
        public ConstantPool(ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, ByteCode.Decoding.ClassFile decoder)
        {
            _classFile = classFile ?? throw new ArgumentNullException(nameof(classFile));
            _items = new ConstantPoolItem<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>[decoder.Constants.SlotCount];
            _utf8items = new string[decoder.Constants.SlotCount];
            _kinds = new ConstantKind[decoder.Constants.SlotCount];

            Read(decoder);
        }

        /// <summary>
        /// Reads the constants in.
        /// </summary>
        /// <param name="decoder"></param>
        /// <exception cref="ClassFormatException"></exception>
        readonly void Read(ByteCode.Decoding.ClassFile decoder)
        {
            foreach (var handle in decoder.Constants)
            {
                _kinds[handle.Slot] = handle.Kind;
                switch (handle.Kind)
                {
                    case ConstantKind.Class:
                        _items[handle.Slot] = new ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((ClassConstantHandle)handle));
                        break;
                    case ConstantKind.Double:
                        _items[handle.Slot] = new ConstantPoolItemDouble<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((DoubleConstantHandle)handle));
                        break;
                    case ConstantKind.Fieldref:
                        _items[handle.Slot] = new ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((FieldrefConstantHandle)handle));
                        break;
                    case ConstantKind.Float:
                        _items[handle.Slot] = new ConstantPoolItemFloat<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((FloatConstantHandle)handle));
                        break;
                    case ConstantKind.Integer:
                        _items[handle.Slot] = new ConstantPoolItemInteger<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((IntegerConstantHandle)handle));
                        break;
                    case ConstantKind.InterfaceMethodref:
                        _items[handle.Slot] = new ConstantPoolItemInterfaceMethodref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((InterfaceMethodrefConstantHandle)handle));
                        break;
                    case ConstantKind.Long:
                        _items[handle.Slot] = new ConstantPoolItemLong<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((LongConstantHandle)handle));
                        break;
                    case ConstantKind.Methodref:
                        _items[handle.Slot] = new ConstantPoolItemMethodref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((MethodrefConstantHandle)handle));
                        break;
                    case ConstantKind.NameAndType:
                        _items[handle.Slot] = new ConstantPoolItemNameAndType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((NameAndTypeConstantHandle)handle));
                        break;
                    case ConstantKind.MethodHandle:
                        if (decoder.Version < 51)
                            goto default;

                        _items[handle.Slot] = new ConstantPoolItemMethodHandle<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((MethodHandleConstantHandle)handle));
                        break;
                    case ConstantKind.MethodType:
                        if (decoder.Version < 51)
                            goto default;

                        _items[handle.Slot] = new ConstantPoolItemMethodType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((MethodTypeConstantHandle)handle));
                        break;
                    case ConstantKind.InvokeDynamic:
                        if (decoder.Version < 51)
                            goto default;

                        _items[handle.Slot] = new ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((InvokeDynamicConstantHandle)handle));
                        break;
                    case ConstantKind.String:
                        _items[handle.Slot] = new ConstantPoolItemString<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, decoder.Constants.Read((StringConstantHandle)handle));
                        break;
                    case ConstantKind.Utf8:
                        _utf8items[handle.Slot] = decoder.Constants.Read((Utf8ConstantHandle)handle).Value;
                        break;
                    default:
                        throw new ClassFormatException("Unknown constant type.");
                }
            }
        }

        /// <summary>
        /// Applies the given patches to the constants.
        /// </summary>
        /// <param name="inputClassName"></param>
        /// <param name="patches"></param>
        /// <exception cref="ClassFormatException"></exception>
        /// <exception cref="NotImplementedException"></exception>
        public readonly void Patch(string inputClassName, object[] patches)
        {
            for (int i = 1; i < patches.Length; i++)
            {
                if (patches[i] is { } cpp)
                {
                    if (_utf8items[i] != null)
                    {
                        if (cpp is not string stringV)
                            throw new ClassFormatException("Illegal utf8 patch at {0} in class file {1}", i, inputClassName);

                        _utf8items[i] = stringV;
                        continue;
                    }

                    if (_items[i] != null)
                    {
                        switch (_items[i].ConstantType)
                        {
                            case ConstantType.String:
                                _items[i] = new ConstantPoolItemLiveObject<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, cpp);
                                break;
                            case ConstantType.Class:
                                if (cpp is TJvmType clazz)
                                    _items[i] = new ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, _classFile.TypeSystem.GetName(clazz), clazz);
                                else if (cpp is string name)
                                    _items[i] = new ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, string.Intern(name.Replace('/', '.')), default);
                                else
                                    throw new ClassFormatException("Illegal class patch at {0} in class file {1}", i, inputClassName);

                                break;
                            case ConstantType.Integer:
                                if (cpp is int intV)
                                    ((ConstantPoolItemInteger<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>)_items[i])._value = intV;
                                else
                                    throw new ClassFormatException("Illegal class patch at {0} in class file {1}", i, inputClassName);
                                break;
                            case ConstantType.Long:
                                if (cpp is long longV)
                                    ((ConstantPoolItemLong<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>)_items[i])._value = longV;
                                else
                                    throw new ClassFormatException("Illegal class patch at {0} in class file {1}", i, inputClassName);
                                break;
                            case ConstantType.Float:
                                if (cpp is float floatV)
                                    ((ConstantPoolItemFloat<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>)_items[i])._value = floatV;
                                else
                                    throw new ClassFormatException("Illegal class patch at {0} in class file {1}", i, inputClassName);
                                break;
                            case ConstantType.Double:
                                if (cpp is double doubleV)
                                    ((ConstantPoolItemDouble<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>)_items[i])._value = doubleV;
                                else
                                    throw new ClassFormatException("Illegal class patch at {0} in class file {1}", i, inputClassName);
                                break;
                            default:
                                throw new NotImplementedException("ConstantPoolPatch: " + cpp);
                        }

                        continue;
                    }
                }
            }
        }

        /// <summary>
        /// Initiates a resolve of all of the constants.
        /// </summary>
        /// <exception cref="ClassFormatException"></exception>
        public readonly void Resolve(string inputClassName)
        {
            // slot 0, the slot after a long or double, and UTF-8 constants hold no item
            for (int slot = 1; slot < _items.Length; slot++)
            {
                if (_items[slot] != null)
                {
                    try
                    {
                        _items[slot].Resolve();
                    }
                    catch (ClassFormatException e)
                    {
                        // HACK at this point we don't yet have the class name, so any exceptions throw are missing the class name
                        throw new ClassFormatException("{0} ({1})", inputClassName, e.Message);
                    }
                    catch (IndexOutOfRangeException)
                    {
                        throw new ClassFormatException("{0} (Invalid constant pool item #{1})", inputClassName, slot);
                    }
                    catch (InvalidCastException)
                    {
                        throw new ClassFormatException("{0} (Invalid constant pool item #{1})", inputClassName, slot);
                    }
                }
            }
        }

        /// <summary>
        /// Links each of the constants to the given type.
        /// </summary>
        /// <param name="thisType"></param>
        /// <param name="mode"></param>
        internal readonly void Link(TJvmType thisType, LoadMode mode)
        {
            for (int slot = 1; slot < _items.Length; slot++)
                _items[slot]?.Link(thisType, mode);
        }

        /// <summary>
        /// Gets the runtime values of the constants, indexed by slot.
        /// </summary>
        /// <returns></returns>
        internal readonly object?[] GetRuntimeValues()
        {
            var cp = new object?[_items.Length];

            for (int slot = 1; slot < _items.Length; slot++)
                if (_items[slot] != null)
                    cp[slot] = _items[slot].GetRuntimeValue();

            return cp;
        }

        /// <summary>
        /// Gets the total count of constant slots.
        /// </summary>
        public readonly int SlotCount => _items.Length;

        /// <summary>
        /// Gets the kind of a constant, or <see cref="ConstantKind.Unknown"/> if there is none with this index.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public readonly ConstantKind GetKind(int index) => index < _kinds.Length ? _kinds[index] : ConstantKind.Unknown;

        /// <summary>
        /// Gets the value of an int constant, or the bits of a float constant.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly int GetInt32Bits(int index) => _items[index] switch
        {
            ConstantPoolItemInteger<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Value,
            ConstantPoolItemFloat<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => BitConverter.ToInt32(BitConverter.GetBytes(constant.Value), 0),
            _ => throw new ArgumentException("The constant is neither an int nor a float.", nameof(index)),
        };

        /// <summary>
        /// Gets the value of a long constant, or the bits of a double constant.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly long GetInt64Bits(int index) => _items[index] switch
        {
            ConstantPoolItemLong<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Value,
            ConstantPoolItemDouble<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => BitConverter.DoubleToInt64Bits(constant.Value),
            _ => throw new ArgumentException("The constant is neither a long nor a double.", nameof(index)),
        };

        /// <summary>
        /// Gets the name of the class, field, method or call site that a constant stands for.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly string GetName(int index) => _items[index] switch
        {
            ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Name,
            ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Name,
            ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Name,
            _ => throw new ArgumentException("The constant has no name.", nameof(index)),
        };

        /// <summary>
        /// Gets the descriptor of the field, method, method type or call site that a constant stands for, with dots instead of slashes.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly string GetDescriptor(int index) => _items[index] switch
        {
            ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Signature,
            ConstantPoolItemMethodType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Signature,
            ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Signature,
            _ => throw new ArgumentException("The constant has no descriptor.", nameof(index)),
        };

        /// <summary>
        /// Gets the name of the class to which the field or the method belongs that a constant stands for.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly string GetClassName(int index) => _items[index] switch
        {
            ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.Class,
            _ => throw new ArgumentException("The constant stands for neither a field nor a method.", nameof(index)),
        };

        /// <summary>
        /// Gets the class that a constant names, or the one to which the field or the method belongs that it names. The constant has to be linked.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly TJvmType GetClassType(int index) => _items[index] switch
        {
            ConstantPoolItemClass<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetClassType(),
            ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetClassType(),
            _ => throw new ArgumentException("The constant names no class.", nameof(index)),
        };

        /// <summary>
        /// Gets the types of the parameters of the method, method type or call site that a constant stands for. The constant has to be linked.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly TJvmType[] GetParameterTypes(int index) => _items[index] switch
        {
            ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetArgTypes()!,
            ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetArgTypes(),
            ConstantPoolItemMethodType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetArgTypes(),
            _ => throw new ArgumentException("The constant has no parameters.", nameof(index)),
        };

        /// <summary>
        /// Gets the type of the result of the method, method type or call site that a constant stands for. The constant has to be linked.
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public readonly TJvmType GetReturnType(int index) => _items[index] switch
        {
            ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetRetType()!,
            ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetRetType(),
            ConstantPoolItemMethodType<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant => constant.GetRetType(),
            _ => throw new ArgumentException("The constant has no result.", nameof(index)),
        };

        /// <summary>
        /// Gets the constant pool item associated with the given handle.
        /// </summary>
        /// <param name="handle"></param>
        /// <returns></returns>
        public readonly ConstantPoolItem<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> this[ConstantHandle handle] => _items[handle.Slot];

        /// <summary>
        /// Gets the UTF8 constant value.
        /// </summary>
        /// <param name="handle"></param>
        /// <returns></returns>
        public readonly string GetUtf8(Utf8ConstantHandle handle) => _utf8items[handle.Slot];

        /// <summary>
        /// Creates explicit constant pool items for cached UTF8 items.
        /// </summary>
        internal readonly void CreateUtf8ConstantPoolItems()
        {
            for (int slot = 1; slot < _items.Length; slot++)
                if (_items[slot] == null && _utf8items[slot] != null)
                    _items[slot] = new ConstantPoolItemUtf8<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>(_classFile, _utf8items[slot]);
        }

        /// <summary>
        /// Returns whether a Fieldref constant refers to the given field.
        /// </summary>
        /// <param name="className"></param>
        /// <param name="name"></param>
        /// <param name="signature"></param>
        /// <returns></returns>
        internal readonly bool HasFieldref(string className, string name, string signature)
        {
            foreach (var item in _items)
                if (item is ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> fieldref && fieldref.Class == className && fieldref.Name == name && fieldref.Signature == signature)
                    return true;

            return false;
        }

    }

}
