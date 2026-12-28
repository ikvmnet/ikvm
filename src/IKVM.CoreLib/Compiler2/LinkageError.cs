using System;

using IKVM.CoreLib.Diagnostics;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// An error that Java throws when an instruction is executed which refers to something that it can't use (JVMS 5.4).
/// </summary>
/// <param name="Error"></param>
/// <param name="Message"></param>
readonly record struct LinkageError(HardError Error, string Message)
{

    /// <summary>
    /// Tells the user of ikvmc about the error.
    /// </summary>
    /// <param name="diagnostics"></param>
    /// <param name="methodName">The name of the method that the instruction belongs to, with its class and its descriptor.</param>
    public void ReportTo(IDiagnosticHandler diagnostics, string methodName)
    {
        switch (Error)
        {
            case HardError.NoClassDefFoundError:
                diagnostics.EmittedNoClassDefFoundError(methodName, Message);
                break;
            case HardError.IllegalAccessError or HardError.IllegalAccessException:
                diagnostics.EmittedIllegalAccessError(methodName, Message);
                break;
            case HardError.InstantiationError:
                diagnostics.EmittedInstantiationError(methodName, Message);
                break;
            case HardError.IncompatibleClassChangeError:
                diagnostics.EmittedIncompatibleClassChangeError(methodName, Message);
                break;
            case HardError.NoSuchFieldError:
                diagnostics.EmittedNoSuchFieldError(methodName, Message);
                break;
            case HardError.AbstractMethodError:
                diagnostics.EmittedAbstractMethodError(methodName, Message);
                break;
            case HardError.NoSuchMethodError:
                diagnostics.EmittedNoSuchMethodError(methodName, Message);
                break;
            case HardError.LinkageError:
                diagnostics.EmittedLinkageError(methodName, Message);
                break;
            default:
                throw new InvalidOperationException();
        }
    }

}
