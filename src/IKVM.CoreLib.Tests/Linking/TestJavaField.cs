#nullable enable

using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Linking
{

    class TestJavaField : TestJavaMember
    {

        public TestJavaField(TestJavaType declaringType, ClassFileAccessFlags accessFlags, string name, string signature, TestJavaType fieldType) :
            base(declaringType, accessFlags, name, signature)
        {
            FieldType = fieldType;
        }

        public TestJavaType FieldType { get; }

    }

}
