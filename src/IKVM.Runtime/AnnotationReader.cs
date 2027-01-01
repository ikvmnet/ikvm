using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using IKVM.Attributes;
using IKVM.CoreLib.Runtime;

namespace IKVM.Runtime;

/// <summary>
/// Reads Java annotations from the .NET attributes that represent them.
/// </summary>
/// <remarks>
/// <para>
/// ikvmc has applied most of them, and stores each annotation as a whole. Other compilers, for example that of C#, set the
/// elements of an annotation one by one.
/// </para>
/// <para>
/// <see cref="AnnotationDefaultAttribute"/> describes the format in which the annotations are returned.
/// </para>
/// </remarks>
sealed class AnnotationReader
{

    /// <summary>
    /// Gets the annotations of a type, a member or a parameter.
    /// </summary>
    /// <param name="type">The type that is annotated, or that the member or parameter belongs to.</param>
    /// <param name="provider">The .NET type, member or parameter that the attributes are applied to, or <c>null</c>.</param>
    /// <returns>The annotations, or <c>null</c> if there are none.</returns>
    internal static object[] GetAnnotations(RuntimeJavaType type, ICustomAttributeProvider provider)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        try
        {
            if (provider == null || IsAnnotated(provider) == false)
                return null;

            var annotations = new List<object>();
            foreach (var attribute in provider is ParameterInfo parameter ? CustomAttributeData.GetCustomAttributes(parameter) : CustomAttributeData.GetCustomAttributes((MemberInfo)provider))
                if (GetAnnotation(type, attribute) is { } annotation)
                    annotations.Add(annotation);

            return annotations.ToArray();
        }
        catch (Exception e) when (e is IOException or TypeLoadException or BadImageFormatException or CustomAttributeFormatException)
        {
            // .NET can't read any attribute if the type of one of them is missing, and Java ignores annotations whose type is missing
            return null;
        }
#endif
    }

    /// <summary>
    /// Gets the annotations of parameters.
    /// </summary>
    /// <param name="type">The type that the method belongs to.</param>
    /// <param name="parameters">The .NET parameters that the attributes are applied to.</param>
    /// <returns>The annotations of each parameter, or <c>null</c> if no parameter has any.</returns>
    internal static object[][] GetParameterAnnotations(RuntimeJavaType type, ReadOnlySpan<ParameterInfo> parameters)
    {
        object[][] annotations = null;

        for (int i = 0; i < parameters.Length; i++)
        {
            var parameter = GetAnnotations(type, parameters[i]);
            if (parameter != null)
            {
                annotations ??= new object[parameters.Length][];
                annotations[i] = parameter;
            }
        }

        return annotations;
    }

    /// <summary>
    /// Gets the default value of an element of an annotation type.
    /// </summary>
    /// <param name="type">The annotation type.</param>
    /// <param name="method">The .NET method of the element, or <c>null</c>.</param>
    /// <returns>The default value, or <c>null</c> if there is none.</returns>
    internal static object GetAnnotationDefault(RuntimeJavaType type, MethodBase method)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        if (method == null)
            return null;

        var attributes = method.GetCustomAttributes(typeof(AnnotationDefaultAttribute), false);
        if (attributes.Length != 1)
            return null;

        var value = ((AnnotationDefaultAttribute)attributes[0]).Value;
        new AnnotationReader(type, type.TypeAsBaseType.Assembly, type.ClassLoader).ReplaceTypeNames(value);

        return value;
#endif
    }

#if !FIRST_PASS

    /// <summary>
    /// Gets whether there is an attribute that represents a Java annotation.
    /// </summary>
    /// <param name="provider">The .NET type, member or parameter that the attribute is applied to.</param>
    /// <returns></returns>
    static bool IsAnnotated(ICustomAttributeProvider provider)
    {
        // most parameters have no attribute at all, so one question is enough for them
        if (provider is ParameterInfo && provider.IsDefined(typeof(Attribute), false) == false)
            return false;

        return provider.IsDefined(typeof(global::ikvm.@internal.AnnotationAttributeBase), false) || provider.IsDefined(typeof(DynamicAnnotationAttribute), false);
    }

    /// <summary>
    /// Gets the annotation that an attribute represents.
    /// </summary>
    /// <param name="type">The type that is annotated, or whose member or parameter is.</param>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The annotation, or <c>null</c> if the attribute doesn't represent one.</returns>
    static object[] GetAnnotation(RuntimeJavaType type, CustomAttributeData attribute)
    {
        var attributeType = attribute.Constructor.DeclaringType;

        // ikvmc applies this one if it doesn't find the type of the annotation
        if (attributeType == typeof(DynamicAnnotationAttribute))
            return new AnnotationReader(type, type.TypeAsBaseType.Assembly, type.ClassLoader).GetStoredAnnotation(attribute.ConstructorArguments[0]);

        if (attributeType.BaseType != typeof(global::ikvm.@internal.AnnotationAttributeBase))
            return null;

        var reader = new AnnotationReader(type, attributeType.Assembly, type.Context.AssemblyClassLoaderFactory.FromAssembly(attributeType.Assembly));
        if (attribute.ConstructorArguments.Count == 1 && attribute.ConstructorArguments[0].ArgumentType == typeof(object[]))
            return reader.GetStoredAnnotation(attribute.ConstructorArguments[0]);

        return reader.GetAnnotationFromElements(attribute);
    }

    readonly RuntimeJavaType type;
    readonly Assembly assembly;
    readonly RuntimeClassLoader classLoader;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="type">The type that is annotated, or whose member or parameter is.</param>
    /// <param name="assembly">The assembly of the annotation type.</param>
    /// <param name="classLoader">The class loader of the annotation type.</param>
    AnnotationReader(RuntimeJavaType type, Assembly assembly, RuntimeClassLoader classLoader)
    {
        this.type = type;
        this.assembly = assembly;
        this.classLoader = classLoader;
    }

    /// <summary>
    /// Gets the annotation that ikvmc has stored.
    /// </summary>
    /// <param name="argument">The argument of the attribute.</param>
    /// <returns></returns>
    object[] GetStoredAnnotation(CustomAttributeTypedArgument argument)
    {
        var annotation = (object[])AnnotationDefaultAttribute.Unescape(GetStoredValue(argument));
        ReplaceTypeNames(annotation);

        return annotation;
    }

    /// <summary>
    /// Gets a value that ikvmc has stored.
    /// </summary>
    /// <param name="argument">The argument of the attribute, or an element of it.</param>
    /// <returns></returns>
    static object GetStoredValue(CustomAttributeTypedArgument argument)
    {
        if (argument.Value is not IList<CustomAttributeTypedArgument> elements)
            return argument.Value;

        var array = new object[elements.Count];
        for (int i = 0; i < array.Length; i++)
            array[i] = GetStoredValue(elements[i]);

        return array;
    }

    /// <summary>
    /// Replaces the names of the types in a stored value by the descriptors of these types.
    /// </summary>
    /// <param name="value">The value.</param>
    void ReplaceTypeNames(object value)
    {
        if (value is not object[] v)
            return;

        switch (v[0])
        {
            case AnnotationDefaultAttribute.TAG_ENUM:
            case AnnotationDefaultAttribute.TAG_CLASS:
                v[1] = GetDescriptor((string)v[1]);
                break;
            case AnnotationDefaultAttribute.TAG_ANNOTATION:
                v[1] = GetDescriptor((string)v[1]);
                for (int i = 3; i < v.Length; i += 2)
                    ReplaceTypeNames(v[i]);
                break;
            case AnnotationDefaultAttribute.TAG_ARRAY:
                for (int i = 1; i < v.Length; i++)
                    ReplaceTypeNames(v[i]);
                break;
        }
    }

    /// <summary>
    /// Gets the descriptor of a type that ikvmc has stored the name of.
    /// </summary>
    /// <param name="name">The descriptor. If ikvmc has found the type, it is its assembly qualified name between 'L' and ';' instead, with '/' for '.'.</param>
    /// <returns></returns>
    string GetDescriptor(string name)
    {
        var comma = name.IndexOf(',');
        if (comma == -1)
        {
            // the class loader of the annotated type finds its own types without help
            if (classLoader == type.ClassLoader || ClassFile.IsValidFieldDescriptor(name) == false)
                return name;

            var found = classLoader.FieldTypeWrapperFromSig(name.Replace('/', '.'), LoadMode.LoadOrNull | LoadMode.SuppressExceptions);
            return found != null ? GetDescriptor(found) : name;
        }

        var referencedType = FindType(name.Substring(1, name.Length - 2).Replace('/', '.'));
        if (referencedType != null && type.Context.ClassLoaderFactory.GetJavaTypeFromType(referencedType) is { } javaType)
            return GetDescriptor(javaType);

        // reflection doesn't find it either, and says so when a program asks for this value
        return name.Substring(0, comma).Replace('+', '$') + ";";
    }

    /// <summary>
    /// Finds a .NET type.
    /// </summary>
    /// <param name="name">The assembly qualified name of the type.</param>
    /// <returns>The type, or <c>null</c> if it, or something that it needs, is missing.</returns>
    Type FindType(string name)
    {
        try
        {
            return Type.GetType(name, ResolveAssembly, null);
        }
        catch (Exception e) when (e is IOException or TypeLoadException or BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Gets the descriptor of a type, and makes sure that reflection finds the type by it.
    /// </summary>
    /// <remarks>
    /// OpenJDK looks for the type with the class loader of the annotated type. This one can't find a type in an assembly that .NET
    /// doesn't find by its name, for example if a program has loaded a plug-in from a folder of its own.
    /// </remarks>
    /// <param name="referencedType">The type that the annotation refers to.</param>
    /// <returns></returns>
    string GetDescriptor(RuntimeJavaType referencedType)
    {
        var elementType = referencedType.IsArray ? referencedType.GetUltimateElementTypeWrapper() : referencedType;
        if (elementType.IsPrimitive == false)
            type.ClassLoader.RegisterInitiatingLoader(elementType);

        return referencedType.SignatureName.Replace('.', '/');
    }

    /// <summary>
    /// Gets the assembly that the name of a type refers to.
    /// </summary>
    /// <param name="name">The name of the assembly.</param>
    /// <returns></returns>
    Assembly ResolveAssembly(AssemblyName name)
    {
        // most types are in the assembly of the annotation type or of the annotated type, which .NET may not find by name
        if (assembly.FullName == name.FullName)
            return assembly;

        var annotatedAssembly = type.TypeAsBaseType.Assembly;
        return annotatedAssembly.FullName == name.FullName ? annotatedAssembly : Assembly.Load(name);
    }

    /// <summary>
    /// Gets the annotation whose elements another compiler has set.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The annotation, or <c>null</c> if the annotation type is unknown.</returns>
    object[] GetAnnotationFromElements(CustomAttributeData attribute)
    {
        var implements = attribute.Constructor.DeclaringType.GetCustomAttributes(typeof(ImplementsAttribute), false);
        if (implements.Length != 1 || ((ImplementsAttribute)implements[0]).Interfaces is not { Length: 1 } interfaces)
            return null;

        var annotation = new List<object>
        {
            AnnotationDefaultAttribute.TAG_ANNOTATION,
            GetDescriptor("L" + interfaces[0].Replace('.', '/') + ";")
        };

        var parameters = attribute.Constructor.GetParameters();
        for (int i = 0; i < parameters.Length; i++)
            AddElement(annotation, parameters[i].Name, attribute.ConstructorArguments[i]);

        foreach (var argument in attribute.NamedArguments)
            AddElement(annotation, argument.MemberInfo.Name, argument.TypedValue);

        return annotation.ToArray();
    }

    /// <summary>
    /// Adds an element to an annotation.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="name">The name of the element.</param>
    /// <param name="argument">The argument of the attribute that has the value.</param>
    void AddElement(List<object> annotation, string name, CustomAttributeTypedArgument argument)
    {
        // Java has no null in annotations, so the element isn't set
        if (GetElementValue(argument) is not { } value)
            return;

        annotation.Add(name);
        annotation.Add(value);
    }

    /// <summary>
    /// Gets the value of an element from an argument of an attribute.
    /// </summary>
    /// <param name="argument">The argument.</param>
    /// <returns>The value, or <c>null</c> if Java has no such value.</returns>
    object GetElementValue(CustomAttributeTypedArgument argument)
    {
        if (argument.ArgumentType.IsEnum)
        {
            // ikvmc nests a .NET enum in each Java enum, which isn't visible to Java
            var factory = type.Context.ClassLoaderFactory;
            var enumType = factory.GetJavaTypeFromType(argument.ArgumentType) ?? factory.GetJavaTypeFromType(argument.ArgumentType.DeclaringType);
            var constantName = Enum.GetName(argument.ArgumentType, argument.Value) ?? argument.Value.ToString();
            return new object[] { AnnotationDefaultAttribute.TAG_ENUM, GetDescriptor(enumType), constantName };
        }

        if (argument.Value is Type referencedType)
        {
            var referencedClass = IKVM.Java.Externs.ikvm.runtime.Util.getFriendlyClassFromType(referencedType);
            return referencedClass != null ? new object[] { AnnotationDefaultAttribute.TAG_CLASS, GetDescriptor(RuntimeJavaType.FromClass(referencedClass)) } : null;
        }

        if (argument.Value is IList<CustomAttributeTypedArgument> elements)
        {
            var array = new List<object> { AnnotationDefaultAttribute.TAG_ARRAY };
            foreach (var element in elements)
                if (GetElementValue(element) is { } value)
                    array.Add(value);

            return array.ToArray();
        }

        return argument.Value;
    }

#endif

}
