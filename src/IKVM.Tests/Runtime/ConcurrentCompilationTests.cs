using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;

using FluentAssertions;

using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that several threads can compile classes into the same dynamic module.
/// </summary>
/// <remarks>
/// .NET doesn't take the lock of the module everywhere, so the runtime has to. Each round has a module of its own: if threads wait for each other forever, the
/// other tests can still use theirs.
/// </remarks>
[TestClass]
public class ConcurrentCompilationTests
{

    /// <summary>
    /// The number of modules that each test writes. Without the lock, one of the first few goes wrong.
    /// </summary>
    const int Rounds = 10;

    /// <summary>
    /// Defines a dynamic module in an assembly of its own.
    /// </summary>
    /// <returns>The module.</returns>
    static ModuleBuilder DefineModule()
    {
        return AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(nameof(ConcurrentCompilationTests)), AssemblyBuilderAccess.Run).DefineDynamicModule("module");
    }

    /// <summary>
    /// Creates an emitter for a new static method in a type of its own.
    /// </summary>
    /// <param name="module">The module to define the type in.</param>
    /// <param name="name">The name of the type.</param>
    /// <param name="type">The type.</param>
    /// <returns>The emitter.</returns>
    static CodeEmitter DefineMethod(ModuleBuilder module, string name, out TypeBuilder type)
    {
        type = module.DefineType(name);
        return JVM.Context.CodeEmitterFactory.Create(type.DefineMethod("Method", MethodAttributes.Public | MethodAttributes.Static));
    }

    /// <summary>
    /// Runs all actions at the same time, each on a thread of its own.
    /// </summary>
    /// <param name="actions">The actions.</param>
    internal static void RunTogether(params Action[] actions)
    {
        var start = new Barrier(actions.Length);
        Exception exception = null;

        var threads = Array.ConvertAll(actions, action => new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                action();
            }
            catch (Exception e)
            {
                Interlocked.CompareExchange(ref exception, e, null);
            }
        }) { IsBackground = true });

        foreach (var thread in threads)
            thread.Start();

        foreach (var thread in threads)
            thread.Join(TimeSpan.FromSeconds(20)).Should().BeTrue("the threads should not wait for each other");

        if (exception != null)
            ExceptionDispatchInfo.Capture(exception).Throw();
    }

    /// <summary>
    /// The lock is an internal property of .NET, so a future version could rename it. While somebody holds it, no other thread can write to the module.
    /// </summary>
    [TestMethod]
    public void FindsLockThatDotNetTakes()
    {
        var module = DefineModule();
        var thread = new Thread(() => module.DefineType("Type")) { IsBackground = true };

        lock (ReflectUtil.GetSyncRoot(module))
        {
            thread.Start();
            thread.Join(TimeSpan.FromMilliseconds(500)).Should().BeFalse("the other thread needs the lock");
        }

        thread.Join(TimeSpan.FromSeconds(20)).Should().BeTrue("the lock is free again");
    }

    /// <summary>
    /// Code can refer to a member of a finished type, whose module is another object than the builder. Both need the same lock.
    /// </summary>
    [TestMethod]
    public void FindsSameLockForFinishedTypes()
    {
        var module = DefineModule();
        var type = module.DefineType("Type").CreateType();

        type.Module.Should().NotBeSameAs(module);
        ReflectUtil.GetSyncRoot(type.Module).Should().BeSameAs(ReflectUtil.GetSyncRoot(module));
    }

    /// <summary>
    /// Returns whether code can pass zero or <c>null</c> for a parameter without mentioning its type.
    /// </summary>
    /// <param name="type">The type of the parameter.</param>
    /// <returns><c>true</c> if one of the two will do.</returns>
    static bool AcceptsZeroOrNull(Type type)
    {
        return type == typeof(int) || type == typeof(bool) || (type.IsEnum && type.GetEnumUnderlyingType() == typeof(int)) || (!type.IsValueType && !type.IsPointer && !type.IsByRef);
    }

    /// <summary>
    /// The types in the signature of a constructor are added to the module when code refers to it. While other threads define types, each has to keep its name
    /// and its namespace. The JIT compiler doesn't find the constructor otherwise.
    /// </summary>
    [TestMethod]
    public void CanReferToConstructorsWhileOthersDefineTypes()
    {
        var constructors = new[] { typeof(object), typeof(Uri), typeof(System.Xml.XmlDocument), typeof(System.Linq.Expressions.Expression) }
            .SelectMany(type => type.Assembly.GetExportedTypes())
            .Where(type => type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters)
            .SelectMany(type => type.GetConstructors())
            .Where(constructor => constructor.GetParameters().Length > 0 && constructor.GetParameters().All(parameter => AcceptsZeroOrNull(parameter.ParameterType)))
            .ToArray();

        for (int round = 0; round < Rounds; round++)
        {
            var module = DefineModule();
            var callers = new TypeBuilder[2];

            void ReferToConstructors(int thread)
            {
                var ilgen = DefineMethod(module, "Caller" + thread, out callers[thread]);

                for (int i = thread; i < constructors.Length; i += callers.Length)
                {
                    foreach (var parameter in constructors[i].GetParameters())
                        ilgen.Emit(parameter.ParameterType.IsValueType ? OpCodes.Ldc_I4_0 : OpCodes.Ldnull);

                    ilgen.Emit(OpCodes.Newobj, constructors[i]);
                    ilgen.Emit(OpCodes.Pop);
                }

                ilgen.Emit(OpCodes.Ret);
                ilgen.DoEmit();
            }

            void DefineTypes(int thread)
            {
                for (int i = 0; i < constructors.Length; i++)
                    module.DefineType($"namespace{thread}_{i}.Type{thread}_{i}");
            }

            RunTogether(() => ReferToConstructors(0), () => ReferToConstructors(1), () => DefineTypes(0), () => DefineTypes(1));

            // .NET can also loop forever in a damaged module, so this has a time limit as well
            RunTogether(() => Array.ForEach(callers, caller => RuntimeHelpers.PrepareMethod(caller.CreateType().GetMethod("Method").MethodHandle)));
        }
    }

    /// <summary>
    /// The methods of a type get their tokens under a lock of the type, for which .NET also needs the lock of the module. Another thread that refers to one of the
    /// methods takes the two locks in the opposite order.
    /// </summary>
    [TestMethod]
    public void CanReferToMethodsWhileOthersDefineThem()
    {
        for (int round = 0; round < Rounds; round++)
        {
            var module = DefineModule();
            var methods = new MethodBuilder[100];
            var ilgen = DefineMethod(module, "Caller", out _);

            for (int i = 0; i < methods.Length; i++)
            {
                var type = module.DefineType("Callee" + i);

                // the last method gets its token after all others of the type, so this takes a while
                for (int j = 0; j < 20; j++)
                    methods[i] = type.DefineMethod("Method" + j, MethodAttributes.Public | MethodAttributes.Static, typeof(void), [typeof(string), typeof(Version)]);

                ilgen.Emit(OpCodes.Call, methods[i]);
            }

            RunTogether(() => Array.ForEach(methods, JVM.Context.AttributeHelper.HideFromJava), ilgen.DoEmit);
        }
    }

    /// <summary>
    /// A method can override one in another module, which gets its token at that moment. That needs the lock of the other module, too, while another thread writes
    /// to it.
    /// </summary>
    [TestMethod]
    public void CanOverrideMethodsOfAnotherModuleWhileOthersDefineThem()
    {
        for (int round = 0; round < Rounds; round++)
        {
            var module = DefineModule();
            var otherModule = DefineModule();
            var types = new TypeBuilder[100];
            var bodies = new MethodBuilder[types.Length];
            var declarations = new MethodBuilder[types.Length];

            for (int i = 0; i < types.Length; i++)
            {
                var type = otherModule.DefineType("Base" + i, TypeAttributes.Public | TypeAttributes.Abstract);

                // the last method gets its token after all others of the type, so this takes a while
                for (int j = 0; j < 20; j++)
                    declarations[i] = type.DefineMethod("Method" + j, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Abstract, typeof(void), [typeof(string), typeof(Version)]);

                types[i] = module.DefineType("Class" + i, TypeAttributes.Public | TypeAttributes.Abstract, type);
                bodies[i] = types[i].DefineMethod("Body", MethodAttributes.Private | MethodAttributes.Virtual | MethodAttributes.NewSlot, typeof(void), [typeof(string), typeof(Version)]);
            }

            void Override()
            {
                for (int i = 0; i < types.Length; i++)
                    ReflectUtil.DefineMethodOverride(types[i], bodies[i], declarations[i]);
            }

            RunTogether(() => Array.ForEach(declarations, JVM.Context.AttributeHelper.HideFromJava), Override);
        }
    }

}
