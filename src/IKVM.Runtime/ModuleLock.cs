#if !IMPORTER

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace IKVM.Runtime;

/// <summary>
/// Takes the locks of all dynamic modules that a thread needs at the same time, see <see cref="ReflectUtil.GetSyncRoot"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each class loader whose classes can be unloaded has a module of its own. A thread needs the locks of several modules in two cases:
/// </para>
/// <list type="bullet">
/// <item>Code refers to a member of a class in another module. .NET gives that member its token, for which it needs the lock of the other module, and reads its
/// signature from the metadata there without that lock. If another thread writes to the other module meanwhile, names get mixed up or the process ends.</item>
/// <item>.NET creates a type, which it does with the lock of the module, and needs another type for it that nobody has finished yet. The runtime finishes such types
/// before, except for one kind: a structure for native functions in a field of another one, which .NET Framework asks for. To finish it, the runtime needs the lock
/// of the module that it is in.</item>
/// </list>
/// <para>
/// Two threads would wait for each other forever if each of them had a lock that the other one needs. So only one thread at a time has more than one: whoever
/// needs several takes <see cref="Several"/> first. That is no stricter than the single lock that all classes in one module share.
/// </para>
/// <para>
/// As with a single module, one case is left: .NET Framework asks for such a structure while a second thread is finishing it. The first thread waits for the second
/// one to be done, which can't go on without one of these locks.
/// </para>
/// </remarks>
static class ModuleLock
{

    /// <summary>
    /// The lock to take before those of several modules.
    /// </summary>
    internal static readonly object Several = new();

    /// <summary>
    /// Adds the lock that is needed to refer to a member, if the member is in another dynamic module.
    /// </summary>
    /// <param name="locks">The locks so far, or <c>null</c> as long as the lock of the written module is enough.</param>
    /// <param name="module">The module that is written.</param>
    /// <param name="member">The method, constructor or field that the module refers to.</param>
    internal static void Add(ref List<object> locks, Module module, MemberInfo member)
    {
        // nobody writes to a module that isn't dynamic
        var other = member.Module;
        if (ReferenceEquals(other, module) || (other is not ModuleBuilder && other.Assembly.IsDynamic == false))
            return;

        // the builder of a module and the module of its finished types are different objects with the same lock
        var own = ReflectUtil.GetSyncRoot(module);
        var needed = ReflectUtil.GetSyncRoot(other);
        if (ReferenceEquals(needed, own))
            return;

        locks ??= [own];
        if (locks.Contains(needed) == false)
            locks.Add(needed);
    }

    /// <summary>
    /// Does something while it holds several locks.
    /// </summary>
    /// <param name="locks">The locks.</param>
    /// <param name="action">What to do.</param>
    internal static void Hold(List<object> locks, Action action)
    {
        lock (Several)
            Hold(locks, 0, action);
    }

    /// <summary>
    /// Takes a lock, and the ones that follow it while it is held.
    /// </summary>
    /// <param name="locks">The locks.</param>
    /// <param name="index">The position of the lock to take.</param>
    /// <param name="action">What to do when all are held.</param>
    static void Hold(List<object> locks, int index, Action action)
    {
        if (index == locks.Count)
        {
            action();
            return;
        }

        lock (locks[index])
            Hold(locks, index + 1, action);
    }

}

#endif
