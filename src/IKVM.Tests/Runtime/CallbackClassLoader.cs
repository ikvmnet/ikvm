using System;

namespace IKVM.Tests.Runtime;

/// <summary>
/// A class loader that executes code when it is asked for a class. Every class loader can do that, so the runtime must only ask for one when it is
/// ready for anything.
/// </summary>
/// <param name="className">The class, with dots.</param>
sealed class CallbackClassLoader(string className) : ByteArrayClassLoader
{

    /// <summary>
    /// Gets or sets what happens the next time when the class is asked for.
    /// </summary>
    public Action Callback { get; set; }

    /// <inheritdoc />
    protected override java.lang.Class loadClass(string name, bool resolve)
    {
        if (name == className && Callback is { } callback)
        {
            Callback = null;
            callback();
        }

        return base.loadClass(name, resolve);
    }

}
