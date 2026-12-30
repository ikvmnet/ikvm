using System;
using System.Threading;

namespace IKVM.Runtime.Accessors
{

#if FIRST_PASS == false && EXPORTER == false && IMPORTER == false

    /// <summary>
    /// Provides a way to access classes at runtime.
    /// </summary>
    internal abstract partial class Accessor
    {

        readonly string typeName;
        readonly AccessorTypeResolver resolver;
        Type type;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="resolver"></param>
        /// <param name="typeName"></param>
        /// <exception cref="ArgumentNullException"></exception>
        public Accessor(AccessorTypeResolver resolver, string typeName)
        {
            this.resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            this.typeName = typeName ?? throw new ArgumentNullException(nameof(typeName));
        }

        /// <summary>
        /// Gets the type being accessed.
        /// </summary>
        public Type Type => AccessorUtil.LazyGet(ref type, this, static self => self.Resolve(self.typeName));

        /// <summary>
        /// Resolves the given type name.
        /// </summary>
        /// <param name="typeName"></param>
        /// <returns></returns>
        protected Type Resolve(string typeName) => typeName != null ? resolver(typeName) : null;

        /// <summary>
        /// Resolves the given type name.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="typeName"></param>
        /// <returns></returns>
        protected Type Resolve(ref Type type, string typeName) => AccessorUtil.LazyGet(ref type, (Accessor: this, TypeName: typeName), static s => s.Accessor.Resolve(s.TypeName));

        /// <summary>
        /// Creates a new array of the accessed type.
        /// </summary>
        /// <param name="length"></param>
        /// <returns></returns>
        public object[] InitArray(int length) => (object[])Array.CreateInstance(Type, length);

        /// <summary>
        /// Creates a new array of the accessed type from the elements in the given array.
        /// </summary>
        /// <param name="source"></param>
        /// <returns></returns>
        public object[] InitArray(params object[] source)
        {
            var a = InitArray(source.Length);
            Array.Copy(source, a, source.Length);
            return a;
        }

    }

    /// <summary>
    /// Provides a way to access classes at runtime.
    /// </summary>
    internal abstract partial class Accessor<TObject> : Accessor
    {

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="resolver"></param>
        /// <param name="typeName"></param>
        public Accessor(AccessorTypeResolver resolver, string typeName) :
             base(resolver, typeName)
        {

        }

        /// <summary>
        /// Initializes a field accessor.
        /// </summary>
        /// <param name="accessor"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        protected FieldAccessor<TField> GetField<TField>(ref FieldAccessor<TField> accessor, string name) => accessor ?? FieldAccessor<TField>.LazyGet(ref accessor, Type, name);

        /// <summary>
        /// Initializes a field accessor.
        /// </summary>
        /// <param name="accessor"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        protected FieldAccessor<TObject, TField> GetField<TField>(ref FieldAccessor<TObject, TField> accessor, string name) => accessor ?? FieldAccessor<TObject, TField>.LazyGet(ref accessor, Type, name);

        /// <summary>
        /// Initializes a property accessor.
        /// </summary>  
        /// <param name="accessor"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        protected PropertyAccessor<TField> GetProperty<TField>(ref PropertyAccessor<TField> accessor, string name) => accessor ?? PropertyAccessor<TField>.LazyGet(ref accessor, Type, name);

        /// <summary>
        /// Initializes a property accessor.
        /// </summary>
        /// <param name="accessor"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        protected PropertyAccessor<TObject, TField> GetProperty<TField>(ref PropertyAccessor<TObject, TField> accessor, string name) => accessor ?? PropertyAccessor<TObject, TField>.LazyGet(ref accessor, Type, name);

        // GetConstructor and GetMethod have overloads for up to four parameter types, so that a call that finds its accessor
        // already initialized doesn't allocate the params array. Their arguments are still evaluated on every call, so they
        // must be cheap: constants, typeof, or a type resolved through Resolve(ref Type, string).

        /// <summary>
        /// Initializes a constructor accessor.
        /// </summary>
        /// <param name="accessor"></param>
        /// <returns></returns>
        protected MethodAccessor<TDelegate> GetConstructor<TDelegate>(ref MethodAccessor<TDelegate> accessor) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, ".ctor", typeof(void), Type.EmptyTypes);

        /// <summary>
        /// Initializes a constructor accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetConstructor<TDelegate>(ref MethodAccessor<TDelegate> accessor, Type p0) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, ".ctor", typeof(void), [p0]);

        /// <summary>
        /// Initializes a constructor accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetConstructor<TDelegate>(ref MethodAccessor<TDelegate> accessor, Type p0, Type p1) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, ".ctor", typeof(void), [p0, p1]);

        /// <summary>
        /// Initializes a constructor accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetConstructor<TDelegate>(ref MethodAccessor<TDelegate> accessor, Type p0, Type p1, Type p2) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, ".ctor", typeof(void), [p0, p1, p2]);

        /// <summary>
        /// Initializes a constructor accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetConstructor<TDelegate>(ref MethodAccessor<TDelegate> accessor, Type p0, Type p1, Type p2, Type p3) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, ".ctor", typeof(void), [p0, p1, p2, p3]);

        /// <summary>
        /// Initializes a constructor accessor. Allocates its array on every call: add an overload instead of using it.
        /// </summary>
        /// <param name="accessor"></param>
        /// <param name="parameterTypes"></param>
        /// <returns></returns>
        protected MethodAccessor<TDelegate> GetConstructor<TDelegate>(ref MethodAccessor<TDelegate> accessor, params Type[] parameterTypes) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, ".ctor", typeof(void), parameterTypes);

        /// <summary>
        /// Initializes a method accessor.
        /// </summary>
        /// <param name="accessor"></param>
        /// <param name="name"></param>
        /// <param name="returnType"></param>
        /// <returns></returns>
        protected MethodAccessor<TDelegate> GetMethod<TDelegate>(ref MethodAccessor<TDelegate> accessor, string name, Type returnType) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, name, returnType, Type.EmptyTypes);

        /// <summary>
        /// Initializes a method accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetMethod<TDelegate>(ref MethodAccessor<TDelegate> accessor, string name, Type returnType, Type p0) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, name, returnType, [p0]);

        /// <summary>
        /// Initializes a method accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetMethod<TDelegate>(ref MethodAccessor<TDelegate> accessor, string name, Type returnType, Type p0, Type p1) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, name, returnType, [p0, p1]);

        /// <summary>
        /// Initializes a method accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetMethod<TDelegate>(ref MethodAccessor<TDelegate> accessor, string name, Type returnType, Type p0, Type p1, Type p2) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, name, returnType, [p0, p1, p2]);

        /// <summary>
        /// Initializes a method accessor.
        /// </summary>
        protected MethodAccessor<TDelegate> GetMethod<TDelegate>(ref MethodAccessor<TDelegate> accessor, string name, Type returnType, Type p0, Type p1, Type p2, Type p3) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, name, returnType, [p0, p1, p2, p3]);

        /// <summary>
        /// Initializes a method accessor. Allocates its array on every call: add an overload instead of using it.
        /// </summary>
        /// <param name="accessor"></param>
        /// <param name="name"></param>
        /// <param name="returnType"></param>
        /// <param name="parameterTypes"></param>
        /// <returns></returns>
        protected MethodAccessor<TDelegate> GetMethod<TDelegate>(ref MethodAccessor<TDelegate> accessor, string name, Type returnType, params Type[] parameterTypes) where TDelegate : Delegate => accessor ?? MethodAccessor<TDelegate>.LazyGet(ref accessor, Type, name, returnType, parameterTypes);

    }

#endif

}