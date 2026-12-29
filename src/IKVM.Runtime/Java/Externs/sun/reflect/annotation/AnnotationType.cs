using System;

using IKVM.CoreLib.Exceptions;
using IKVM.Runtime;

namespace IKVM.Java.Externs.sun.reflect.annotation;

/// <summary>
/// Implements the native methods for 'sun.reflect.annotation.AnnotationType'.
/// </summary>
static class AnnotationType
{

    /// <summary>
    /// Implements the native method 'getSelectAnnotations'.
    /// </summary>
    /// <param name="container">The class whose annotations to get.</param>
    /// <param name="selectAnnotationClasses">The types of the annotations to get.</param>
    /// <returns>A map of the annotations by their types.</returns>
    public static object getSelectAnnotations(global::java.lang.Class container, global::java.lang.Class[] selectAnnotationClasses)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        var type = RuntimeJavaType.FromClass(container);

        try
        {
            type.Finish();
        }
        catch (TranslatableJavaException e)
        {
            throw JVM.Context.ExceptionHelper.MapException<Exception>(e, true, false);
        }

        return java.lang.Class.AnnotationsToMap(type.ClassLoader, type.GetDeclaredAnnotations(selectAnnotationClasses));
#endif
    }

}
