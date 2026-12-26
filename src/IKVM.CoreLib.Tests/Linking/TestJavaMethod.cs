#nullable enable

using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Linking
{

    class TestJavaMethod : TestJavaMember
    {

        public TestJavaMethod(TestJavaType declaringType, ClassFileAccessFlags accessFlags, string name, string signature, TestJavaType[] parameters, TestJavaType returnType) :
            base(declaringType, accessFlags, name, signature)
        {
            Parameters = parameters;
            ReturnType = returnType;
        }

        public TestJavaType[] Parameters { get; }

        public TestJavaType ReturnType { get; }

    }

}
