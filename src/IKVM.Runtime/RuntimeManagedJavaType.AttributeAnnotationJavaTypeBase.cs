/*
  Copyright (C) 2002-2015 Jeroen Frijters

  This software is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.

  Jeroen Frijters
  jeroen@frijters.net
  
*/
using System;
using System.Collections.Generic;

using IKVM.Attributes;

namespace IKVM.Runtime
{

    sealed partial class RuntimeManagedJavaType
    {

        internal abstract class AttributeAnnotationJavaTypeBase : FakeJavaType
        {

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="context"></param>
            /// <param name="name"></param>
            internal AttributeAnnotationJavaTypeBase(RuntimeContext context, string name) :
                base(context, Modifiers.Public | Modifiers.Interface | Modifiers.Abstract | Modifiers.Annotation, name, null)
            {

            }

            internal sealed override RuntimeClassLoader ClassLoader => DeclaringTypeWrapper.ClassLoader;

            internal sealed override RuntimeJavaType[] Interfaces => new RuntimeJavaType[] { Context.ClassLoaderFactory.GetBootstrapClassLoader().LoadClassByName("java.lang.annotation.Annotation") };

            internal sealed override bool IsFastClassLiteralSafe => true;

            internal abstract AttributeTargets AttributeTargets { get; }

            /// <inheritdoc />
            /// <remarks>
            /// <see cref="AttributeUsageAttribute.Inherited"/> doesn't mean the same as <c>java.lang.annotation.Inherited</c>.
            /// </remarks>
            internal sealed override object[] GetDeclaredAnnotations()
            {
                var annotations = new List<object>
                {
                    new object[]
                    {
                        AnnotationDefaultAttribute.TAG_ANNOTATION, "Ljava/lang/annotation/Retention;",
                        "value", new object[] { AnnotationDefaultAttribute.TAG_ENUM, "Ljava/lang/annotation/RetentionPolicy;", "RUNTIME" }
                    },
                    new object[] { AnnotationDefaultAttribute.TAG_ANNOTATION, "Ljava/lang/annotation/Target;", "value", GetTargets(AttributeTargets) }
                };

                foreach (var innerClass in InnerClasses)
                {
                    if (innerClass.Name == Name + AttributeAnnotationMultipleSuffix)
                    {
                        annotations.Add(new object[]
                        {
                            AnnotationDefaultAttribute.TAG_ANNOTATION, "Ljava/lang/annotation/Repeatable;",
                            "value", new object[] { AnnotationDefaultAttribute.TAG_CLASS, innerClass.SignatureName.Replace('.', '/') }
                        });
                    }
                }

                return annotations.ToArray();
            }

            /// <summary>
            /// Gets the kinds of Java elements that an attribute can be applied to.
            /// </summary>
            /// <param name="validOn">The kinds of .NET elements that the attribute can be applied to.</param>
            /// <returns>The value of the Target annotation in the format that <see cref="AnnotationDefaultAttribute"/> describes.</returns>
            static object[] GetTargets(AttributeTargets validOn)
            {
                var targets = new List<object> { AnnotationDefaultAttribute.TAG_ARRAY };

                void Add(AttributeTargets attributeTargets, string elementType)
                {
                    if ((validOn & attributeTargets) != 0)
                        targets.Add(new object[] { AnnotationDefaultAttribute.TAG_ENUM, "Ljava/lang/annotation/ElementType;", elementType });
                }

                Add(AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Delegate | AttributeTargets.Assembly, "TYPE");
                Add(AttributeTargets.Constructor, "CONSTRUCTOR");
                Add(AttributeTargets.Field, "FIELD");
                Add(AttributeTargets.Method | AttributeTargets.ReturnValue, "METHOD");
                Add(AttributeTargets.Parameter, "PARAMETER");

                return targets.ToArray();
            }

        }

    }

}
