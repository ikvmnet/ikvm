#nullable enable

using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Linking
{

    abstract class TestJavaMember
    {

        protected TestJavaMember(TestJavaType declaringType, ClassFileAccessFlags accessFlags, string name, string signature)
        {
            DeclaringType = declaringType;
            AccessFlags = accessFlags;
            Name = name;
            Signature = signature;
        }

        public TestJavaType DeclaringType { get; }

        public ClassFileAccessFlags AccessFlags { get; }

        public string Name { get; }

        public string Signature { get; }

        public override string ToString() => DeclaringType + "." + Name + Signature;

    }

}
