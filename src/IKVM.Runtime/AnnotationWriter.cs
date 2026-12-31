using IKVM.Attributes;
using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;

namespace IKVM.Runtime;

/// <summary>
/// Writes annotations in the format of the class file.
/// </summary>
/// <remarks>
/// <see cref="AnnotationDefaultAttribute"/> describes the format in which the runtime has the annotations.
/// </remarks>
static class AnnotationWriter
{

    /// <summary>
    /// Writes the contents of a RuntimeVisibleAnnotations attribute.
    /// </summary>
    /// <param name="constants">The constant pool that the contents refer to.</param>
    /// <param name="annotations">The annotations, or <c>null</c>.</param>
    /// <returns>The contents, or <c>null</c> if there are no annotations.</returns>
    internal static byte[] WriteAnnotations(IConstantPool constants, object[] annotations)
    {
        if (annotations == null || annotations.Length == 0)
            return null;

        var blob = new BlobBuilder();
        var encoder = new AnnotationTableEncoder(blob);
        WriteAnnotations(constants, ref encoder, annotations);

        return blob.ToArray();
    }

    /// <summary>
    /// Writes the contents of a RuntimeVisibleParameterAnnotations attribute.
    /// </summary>
    /// <param name="constants">The constant pool that the contents refer to.</param>
    /// <param name="annotations">The annotations of each parameter, or <c>null</c>.</param>
    /// <returns>The contents, or <c>null</c> if there are no annotations.</returns>
    internal static byte[] WriteParameterAnnotations(IConstantPool constants, object[][] annotations)
    {
        if (annotations == null)
            return null;

        var blob = new BlobBuilder();
        var encoder = new ParameterAnnotationTableEncoder(blob);
        foreach (var parameter in annotations)
        {
            encoder.ParameterAnnotation(e =>
            {
                if (parameter != null)
                    WriteAnnotations(constants, ref e, parameter);
            });
        }

        return blob.ToArray();
    }

    /// <summary>
    /// Writes the contents of an AnnotationDefault attribute.
    /// </summary>
    /// <param name="constants">The constant pool that the contents refer to.</param>
    /// <param name="value">The default value, or <c>null</c>.</param>
    /// <returns>The contents, or <c>null</c> if there is no default value.</returns>
    internal static byte[] WriteAnnotationDefault(IConstantPool constants, object value)
    {
        if (value == null)
            return null;

        var blob = new BlobBuilder();
        WriteElementValue(constants, new ElementValueEncoder(blob), value);

        return blob.ToArray();
    }

    /// <summary>
    /// Adds annotations to a table.
    /// </summary>
    /// <param name="constants">The constant pool that the table refers to.</param>
    /// <param name="encoder">The table.</param>
    /// <param name="annotations">The annotations.</param>
    static void WriteAnnotations(IConstantPool constants, ref AnnotationTableEncoder encoder, object[] annotations)
    {
        foreach (object[] annotation in annotations)
            encoder.Annotation(e => WriteAnnotation(constants, e, annotation));
    }

    /// <summary>
    /// Writes an annotation.
    /// </summary>
    /// <param name="constants">The constant pool that the annotation refers to.</param>
    /// <param name="encoder">Receives the annotation.</param>
    /// <param name="annotation">The annotation.</param>
    static void WriteAnnotation(IConstantPool constants, AnnotationEncoder encoder, object[] annotation)
    {
        encoder.Annotation(GetUtf8(constants, annotation[1]), e =>
        {
            for (int i = 2; i < annotation.Length; i += 2)
            {
                var value = annotation[i + 1];
                e.Element(GetUtf8(constants, annotation[i]), e2 => WriteElementValue(constants, e2, value));
            }
        });
    }

    /// <summary>
    /// Writes the value of an element of an annotation.
    /// </summary>
    /// <param name="constants">The constant pool that the value refers to.</param>
    /// <param name="encoder">Receives the value.</param>
    /// <param name="value">The value.</param>
    static void WriteElementValue(IConstantPool constants, ElementValueEncoder encoder, object value)
    {
        switch (value)
        {
            case bool z:
                encoder.Boolean(constants.Get(new IntegerConstant(z ? 1 : 0)));
                break;
            case byte b:
                encoder.Byte(constants.Get(new IntegerConstant(unchecked((sbyte)b))));
                break;
            case char c:
                encoder.Char(constants.Get(new IntegerConstant(c)));
                break;
            case short s:
                encoder.Short(constants.Get(new IntegerConstant(s)));
                break;
            case int i:
                encoder.Integer(constants.Get(new IntegerConstant(i)));
                break;
            case long j:
                encoder.Long(constants.Get(new LongConstant(j)));
                break;
            case float f:
                encoder.Float(constants.Get(new FloatConstant(f)));
                break;
            case double d:
                encoder.Double(constants.Get(new DoubleConstant(d)));
                break;
            case string text:
                encoder.String(GetUtf8(constants, text));
                break;
            case object[] v when v[0] is AnnotationDefaultAttribute.TAG_ENUM:
                encoder.Enum(GetUtf8(constants, v[1]), GetUtf8(constants, v[2]));
                break;
            case object[] v when v[0] is AnnotationDefaultAttribute.TAG_CLASS:
                encoder.Class(GetUtf8(constants, v[1]));
                break;
            case object[] v when v[0] is AnnotationDefaultAttribute.TAG_ANNOTATION:
                encoder.Annotation(e => WriteAnnotation(constants, e, v));
                break;
            case object[] v when v[0] is AnnotationDefaultAttribute.TAG_ARRAY:
                encoder.Array(e =>
                {
                    for (int i = 1; i < v.Length; i++)
                    {
                        var element = v[i];
                        e.ElementValue(e2 => WriteElementValue(constants, e2, element));
                    }
                });
                break;
            default:
                // the class file refers to a constant of another kind here, so what is written has to be invalid as well
                encoder.String(Utf8ConstantHandle.Nil);
                break;
        }
    }

    /// <summary>
    /// Gets the constant for a string.
    /// </summary>
    /// <param name="constants">The constant pool.</param>
    /// <param name="value">The string.</param>
    /// <returns></returns>
    static Utf8ConstantHandle GetUtf8(IConstantPool constants, object value)
    {
        return constants.Get(new Utf8Constant((string)value));
    }

}
