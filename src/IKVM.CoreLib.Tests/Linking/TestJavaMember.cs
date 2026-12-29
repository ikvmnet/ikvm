#nullable enable

using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Linking
{

    abstract class TestJavaMember
    {

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        protected TestJavaMember(TestJavaType declaringType, ClassFileAccessFlags accessFlags, string name, string signature)
        {
            DeclaringType = declaringType;
            AccessFlags = accessFlags;
            Name = name;
            Signature = signature;
        }

        public TestJavaType DeclaringType { get; }

        /// <summary>
        /// Gets the access flags of the member.
        /// </summary>
        public ClassFileAccessFlags AccessFlags { get; }

        public string Name { get; }

        public string Signature { get; }

        /// <inheritdoc />
        public override string ToString() => DeclaringType + "." + Name + Signature;

    }

}
