#nullable enable

using System;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Linking
{

    /// <summary>
    /// A type of the test type system. Instances are compared by reference, so each type must be created once.
    /// </summary>
    class TestJavaType
    {

        TestJavaType? _arrayType;
        TestJavaType? _uncheckedType;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="baseType"></param>
        /// <param name="interfaces"></param>
        /// <param name="isInterface"></param>
        /// <param name="isPrimitive"></param>
        /// <param name="isValueType"></param>
        /// <param name="isUnloadable"></param>
        public TestJavaType(string name, TestJavaType? baseType = null, TestJavaType[]? interfaces = null, bool isInterface = false, bool isPrimitive = false, bool isValueType = false, bool isUnloadable = false)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            BaseType = baseType;
            Interfaces = interfaces ?? [];
            IsInterface = isInterface;
            IsPrimitive = isPrimitive;
            IsValueType = isValueType;
            IsUnloadable = isUnloadable;
        }

        /// <summary>
        /// Initializes a new instance for a value that only a verifier knows.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="kind"></param>
        /// <param name="instruction">The index of the instruction that the type belongs to, if there is one.</param>
        public TestJavaType(string name, JvmTypeKind kind, int instruction = 0) :
            this(name)
        {
            Kind = kind;
            Instruction = instruction;
        }

        /// <summary>
        /// Initializes a new array type.
        /// </summary>
        /// <param name="elementType"></param>
        TestJavaType(TestJavaType elementType) :
            this("[" + elementType.SignatureName, TestTypes.Object, [TestTypes.Cloneable, TestTypes.Serializable])
        {
            ElementType = elementType;
        }

        public string Name { get; }

        public TestJavaType? BaseType { get; }

        public TestJavaType[] Interfaces { get; }

        public bool IsInterface { get; }

        public bool IsPrimitive { get; }

        public bool IsValueType { get; }

        public bool IsUnloadable { get; }

        public TestJavaType? ElementType { get; }

        /// <summary>
        /// Gets the access flags of the class.
        /// </summary>
        public ClassFileAccessFlags AccessFlags { get; set; } = ClassFileAccessFlags.Public;

        /// <summary>
        /// Gets the kind of the values that have the type.
        /// </summary>
        public JvmTypeKind Kind { get; set; } = JvmTypeKind.Object;

        /// <summary>
        /// Gets the index of the instruction that a type of the verifier belongs to.
        /// </summary>
        public int Instruction { get; }

        /// <summary>
        /// Gets the type that the values are only said to be of, or <c>null</c> if this isn't the <see cref="UncheckedType"/> of another one.
        /// </summary>
        public TestJavaType? CheckedType { get; private set; }

        /// <summary>
        /// Gets the single type of the values that are said to be of this type, but haven't been checked.
        /// </summary>
        public TestJavaType UncheckedType => _uncheckedType ??= new TestJavaType(Name) { CheckedType = this };

        /// <summary>
        /// Gets the package that the class belongs to.
        /// </summary>
        public string Package => Name.Substring(0, Math.Max(Name.LastIndexOf('.'), 0));

        /// <summary>
        /// Gets the name of the type as it appears in a field descriptor, with dots in place of slashes.
        /// </summary>
        public string SignatureName => IsPrimitive ? PrimitiveSignatureName! : ElementType is null ? "L" + Name + ";" : "[" + ElementType.SignatureName;

        /// <summary>
        /// Gets the descriptor character of a primitive type.
        /// </summary>
        public string? PrimitiveSignatureName { get; set; }

        public int ArrayRank => ElementType is null ? 0 : ElementType.ArrayRank + 1;

        /// <summary>
        /// Gets the innermost element type of an array type, or the type itself.
        /// </summary>
        public TestJavaType InnermostElementType => ElementType is null ? this : ElementType.InnermostElementType;

        /// <summary>
        /// Gets the single array type whose element type is this type.
        /// </summary>
        /// <returns></returns>
        public TestJavaType MakeArrayType() => _arrayType ??= new TestJavaType(this);

        /// <summary>
        /// Gets the single array type with the given number of dimensions whose element type is this type.
        /// </summary>
        /// <param name="rank"></param>
        /// <returns></returns>
        public TestJavaType MakeArrayType(int rank)
        {
            var type = this;
            for (int i = 0; i < rank; i++)
                type = type.MakeArrayType();

            return type;
        }

        public override string ToString() => Name;

    }

}
