using System;
using System.Collections.Concurrent;

using IKVM.CoreLib.Diagnostics;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Symbols;

#if IMPORTER
using IKVM.Tools.Importer;
#endif

#if EXPORTER
using IKVM.Tools.Exporter;
#endif

#if IMPORTER == false
using IKVM.Runtime.StubGen;
#endif

namespace IKVM.Runtime
{

    /// <summary>
    /// Maintains services relevant to an instance of the IKVM runtime.
    /// </summary>
    class RuntimeContext
    {

        readonly RuntimeContextOptions options;
        readonly IDiagnosticHandler diagnostics;
        readonly ISymbolResolver resolver;
        readonly bool bootstrap;
        readonly ConcurrentDictionary<Type, object> singletons = new();

        Types types;
        CoreClasses javaBase;
        AttributeHelper attributeHelper;
        RuntimeClassLoaderFactory classLoaderFactory;
        RuntimeAssemblyClassLoaderFactory assemblyClassLoaderFactory;
        RuntimeManagedJavaTypeFactory managedJavaTypeFactory;
        RuntimeManagedByteCodeJavaTypeFactory managedByteCodeJavaTypeFactory;
        RuntimePrimitiveJavaTypeFactory primitiveJavaTypeFactory;
        RuntimeVerifierJavaTypeFactory verifierJavaTypeFactory;
        Intrinsics intrinsics;

#if IMPORTER == false && EXPORTER == false
        ExceptionHelper exceptionHelper;
#endif

#if IMPORTER == false
        StubGenerator stubGenerator;
#endif

#if EXPORTER == false
        CodeEmitterFactory codeEmitterFactory;
        DynamicClassLoaderFactory dynamicClassLoaderFactory;
        ByteCodeHelperMethods byteCodeHelperMethods;
        Serialization serialization;
        InterlockedMethods interlockedMethods;
        CompilerFactory compilerFactory;
        MethodAnalyzerFactory methodAnalyzerFactory;
        MethodHandleUtil methodHandleUtil;
        Boxer boxer;
#endif

#if IMPORTER
        ProxyGenerator proxyGenerator;
#endif

#if IMPORTER || EXPORTER
        StaticCompiler staticCompiler;
        FakeTypes fakeTypes;
#endif

#if IMPORTER || EXPORTER

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="resolver"></param>
        /// <param name="diagnostics"></param>
        /// <param name="bootstrap"></param>
        /// <param name="staticCompiler"></param>
        public RuntimeContext(RuntimeContextOptions options, IDiagnosticHandler diagnostics, ISymbolResolver resolver, bool bootstrap, StaticCompiler staticCompiler)
        {
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            this.resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            this.bootstrap = bootstrap;
            this.staticCompiler = staticCompiler;
        }

#else

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="options"></param>
        /// <param name="diagnostics"></param>
        /// <param name="resolver"></param>
        /// <param name="bootstrap"></param>
        public RuntimeContext(RuntimeContextOptions options, IDiagnosticHandler diagnostics, ISymbolResolver resolver, bool bootstrap)
        {
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            this.resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));
            this.bootstrap = bootstrap;
        }

#endif

        /// <summary>
        /// Gets the <see cref="IDiagnosticHandler"/> where events should be sent.
        /// </summary>
        public IDiagnosticHandler Diagnostics => diagnostics;

        /// <summary>
        /// Gets or creates a new instance in a thread safe manner.
        /// </summary>
        /// <remarks>
        /// Check the field before calling this. Passing <paramref name="create"/> allocates a delegate, and the compiler
        /// reads some of these properties several times for every instruction.
        /// </remarks>
        /// <typeparam name="T"></typeparam>
        /// <param name="value"></param>
        /// <param name="create"></param>
        /// <returns></returns>
        T GetOrCreateSingleton<T>(ref T value, Func<T> create)
        {
            if (value == null)
                lock (this)
                    value ??= create();

            return value;
        }

        /// <summary>
        /// Gets or creates an object of type <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="create"></param>
        /// <returns></returns>
        public T GetOrCreateSingleton<T>(Func<T> create) => (T)singletons.GetOrAdd(typeof(T), _ => create());

        /// <summary>
        /// Gets the <see cref="RuntimeContextOptions"/> associated with this instance of the runtime.
        /// </summary>
        public RuntimeContextOptions Options => options;

        /// <summary>
        /// Gets the <see cref="ISymbolResolver"/> associated with this instance of the runtime.
        /// </summary>
        public ISymbolResolver Resolver => resolver;

        /// <summary>
        /// Gets whether or not the runtime is running in bootstrap mode; that is, we are compiling the Java base assembly itself.
        /// </summary>
        public bool Bootstrap => bootstrap;

        /// <summary>
        /// Gets the <see cref="Types"/> associated with this instance of the runtime.
        /// </summary>
        public Types Types => types ?? GetOrCreateSingleton(ref types, () => new Types(this));

        /// <summary>
        /// Gets the <see cref="CoreClasses"/> associated with this instance of the runtime.
        /// </summary>
        public CoreClasses JavaBase => javaBase ?? GetOrCreateSingleton(ref javaBase, () => new CoreClasses(this));

        /// <summary>
        /// Gets the <see cref="AttributeHelper"/> associated with this instance of the runtime.
        /// </summary>
        public AttributeHelper AttributeHelper => attributeHelper ?? GetOrCreateSingleton(ref attributeHelper, () => new AttributeHelper(this));

        /// <summary>
        /// Gets the <see cref="RuntimePrimitiveJavaTypeFactory"/> associated with this instance of the runtime.
        /// </summary>
        public RuntimePrimitiveJavaTypeFactory PrimitiveJavaTypeFactory => primitiveJavaTypeFactory ?? GetOrCreateSingleton(ref primitiveJavaTypeFactory, () => new RuntimePrimitiveJavaTypeFactory(this));

        /// <summary>
        /// Gets the <see cref="RuntimeVerifierJavaTypeFactory"/> associated with this instance of the runtime.
        /// </summary>
        public RuntimeVerifierJavaTypeFactory VerifierJavaTypeFactory => verifierJavaTypeFactory ?? GetOrCreateSingleton(ref verifierJavaTypeFactory, () => new RuntimeVerifierJavaTypeFactory(this));

        /// <summary>
        /// Gets the <see cref="Intrinsics"/> associated with this instance.
        /// </summary>
        public Intrinsics Intrinsics => intrinsics ?? GetOrCreateSingleton(ref intrinsics, () => new Intrinsics(this));

#if IMPORTER == false

        /// <summary>
        /// Gets the <see cref="StubGenerator"/> associated with this instance of the runtime.
        /// </summary>
        public StubGenerator StubGenerator => stubGenerator ?? GetOrCreateSingleton(ref stubGenerator, () => new StubGenerator(this));

#endif

#if EXPORTER == false

        /// <summary>
        /// Gets the type system through which linking, the verifier and the compiler see the Java types of this instance of the
        /// runtime.
        /// </summary>
        public RuntimeJvmTypeSystem TypeSystem => new(this);

        /// <summary>
        /// Gets the <see cref="CodeEmitterFactory"/> associated with this instance of the runtime.
        /// </summary>
        public CodeEmitterFactory CodeEmitterFactory => codeEmitterFactory ?? GetOrCreateSingleton(ref codeEmitterFactory, () => new CodeEmitterFactory(this));

        /// <summary>
        /// Gets the <see cref="DynamicClassLoaderFactory"/> associated with this instance of the runtime.
        /// </summary>
        public DynamicClassLoaderFactory DynamicClassLoaderFactory => dynamicClassLoaderFactory ?? GetOrCreateSingleton(ref dynamicClassLoaderFactory, () => new DynamicClassLoaderFactory(this));

        /// <summary>
        /// Gets the <see cref="ByteCodeHelperMethods"/> associated with this instance of the runtime.
        /// </summary>
        public ByteCodeHelperMethods ByteCodeHelperMethods => byteCodeHelperMethods ?? GetOrCreateSingleton(ref byteCodeHelperMethods, () => new ByteCodeHelperMethods(this));

        /// <summary>
        /// Gets the <see cref="Serialization"/> associated with this instance of the runtime.
        /// </summary>
        public Serialization Serialization => serialization ?? GetOrCreateSingleton(ref serialization, () => new Serialization(this));

        /// <summary>
        /// Gets the <see cref="CompilerFactory"/> associated with this instance of the runtime.
        /// </summary>
        /// 
        public CompilerFactory CompilerFactory => compilerFactory ?? GetOrCreateSingleton(ref compilerFactory, () => new CompilerFactory(this, bootstrap));

        /// <summary>
        /// Gets the <see cref="InterlockedMethods"/> associated with this instance of the runtime.
        /// </summary>
        public InterlockedMethods InterlockedMethods => interlockedMethods ?? GetOrCreateSingleton(ref interlockedMethods, () => new InterlockedMethods(this));

        /// <summary>
        /// Gets the <see cref="MethodAnalyzerFactory"/> associated with this instance of the runtime.
        /// </summary>
        public MethodAnalyzerFactory MethodAnalyzerFactory => methodAnalyzerFactory ?? GetOrCreateSingleton(ref methodAnalyzerFactory, () => new MethodAnalyzerFactory(this));

        /// <summary>
        /// Gets the <see cref="MethodHandleUtil"/> associated with this instance of the runtime.
        /// </summary>
        public MethodHandleUtil MethodHandleUtil => methodHandleUtil ?? GetOrCreateSingleton(ref methodHandleUtil, () => new MethodHandleUtil(this));

        /// <summary>
        /// Gets the <see cref="Boxer"/> associated with this instance of the runtime.
        /// </summary>
        public Boxer Boxer => boxer ?? GetOrCreateSingleton(ref boxer, () => new Boxer(this));

#endif

#if IMPORTER == false && EXPORTER == false

        /// <summary>
        /// Gets the <see cref="ExceptionHelper"/> associated with this instance of the runtime.
        /// </summary>
        public ExceptionHelper ExceptionHelper => exceptionHelper ?? GetOrCreateSingleton(ref exceptionHelper, () => new ExceptionHelper(this));

#endif

        /// <summary>
        /// Gets the <see cref="RuntimeClassLoaderFactory"/> associated with this instance of the runtime.
        /// </summary>
        public RuntimeClassLoaderFactory ClassLoaderFactory => classLoaderFactory ?? GetOrCreateSingleton(ref classLoaderFactory, () => new RuntimeClassLoaderFactory(this));

        /// <summary>
        /// Gets the <see cref="RuntimeAssemblyClassLoaderFactory"/> associated with this instance of the runtime.
        /// </summary>
        public RuntimeAssemblyClassLoaderFactory AssemblyClassLoaderFactory => assemblyClassLoaderFactory ?? GetOrCreateSingleton(ref assemblyClassLoaderFactory, () => new RuntimeAssemblyClassLoaderFactory(this));

        /// <summary>
        /// Gets the <see cref="RuntimeManagedJavaTypeFactory"/> associated with this instance of the runtime.
        /// </summary>
        public RuntimeManagedJavaTypeFactory ManagedJavaTypeFactory => managedJavaTypeFactory ?? GetOrCreateSingleton(ref managedJavaTypeFactory, () => new RuntimeManagedJavaTypeFactory(this));

        /// <summary>
        /// Gets the <see cref="RuntimeManagedJavaTypeFactory"/> associated with this instance of the runtime.
        /// </summary>
        public RuntimeManagedByteCodeJavaTypeFactory ManagedByteCodeJavaTypeFactory => managedByteCodeJavaTypeFactory ?? GetOrCreateSingleton(ref managedByteCodeJavaTypeFactory, () => new RuntimeManagedByteCodeJavaTypeFactory(this));

#if IMPORTER || EXPORTER

        /// <summary>
        /// Gets the <see cref="StaticCompiler"/> associated with this instance of the runtime.
        /// </summary>
        public StaticCompiler StaticCompiler => staticCompiler;

        /// <summary>
        /// Gets the <see cref="FakeTypes"/> associated with this instance of the runtime.
        /// </summary>
        public FakeTypes FakeTypes => fakeTypes ?? GetOrCreateSingleton(ref fakeTypes, () => new FakeTypes(this));

#endif

#if IMPORTER

        /// <summary>
        /// Gets the <see cref="ProxyGenerator"/> associated with this instance of the runtime.
        /// </summary>
        public ProxyGenerator ProxyGenerator => proxyGenerator ?? GetOrCreateSingleton(ref proxyGenerator, () => new ProxyGenerator(this));

#endif

    }

}
