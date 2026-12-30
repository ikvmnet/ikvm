using System;
using System.IO;

namespace IKVM.Runtime.Accessors.Java.Io
{

#if FIRST_PASS == false && EXPORTER == false && IMPORTER == false

    /// <summary>
    /// Provides runtime access to the 'java.io.FileDescriptor' type.
    /// </summary>
    internal sealed class FileDescriptorAccessor : Accessor<object>
    {

        FieldAccessor<object, Stream> stream;
        FieldAccessor<object, long> ptr;
        MethodAccessor<Func<object>> init;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="resolver"></param>
        public FileDescriptorAccessor(AccessorTypeResolver resolver) :
            base(resolver, "java.io.FileDescriptor")
        {

        }

        /// <summary>
        /// Invokes the constructor.
        /// </summary>
        /// <returns></returns>
        public object Init() => GetConstructor(ref init).Invoker();

        /// <summary>
        /// Gets the value for the 'obj' field.
        /// </summary>
        public Stream GetStream(object self) => GetField(ref stream, nameof(stream)).GetValue(self);

        /// <summary>
        /// Sets the value for the 'obj' field.
        /// </summary>
        public void SetStream(object self, Stream value) => GetField(ref stream, nameof(stream)).SetValue(self, value);

        /// <summary>
        /// Gets the value for the 'ptr' field.
        /// </summary>
        public long GetPtr(object self) => GetField(ref ptr, nameof(ptr)).GetValue(self);

        /// <summary>
        /// Sets the value for the 'ptr' field.
        /// </summary>
        public void SetPtr(object self, long value) => GetField(ref ptr, nameof(ptr)).SetValue(self, value);

    }

#endif

}
