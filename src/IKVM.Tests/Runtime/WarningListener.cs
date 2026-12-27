using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Linq;

using IKVM.CoreLib.Diagnostics.Tracing;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Collects the warnings that the runtime reports while the listener exists.
/// </summary>
sealed class WarningListener : EventListener
{

    readonly ConcurrentQueue<(string Name, object Subject)> _warnings = new();

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public WarningListener()
    {
        EnableEvents(DiagnosticEventSource.Instance, EventLevel.Warning);
    }

    /// <summary>
    /// Gets the names of the warnings about <paramref name="subject"/>, their first argument.
    /// </summary>
    public string[] About(string subject)
    {
        return _warnings.Where(i => subject.Equals(i.Subject)).Select(i => i.Name).ToArray();
    }

    /// <inheritdoc />
    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        _warnings.Enqueue((eventData.EventName, eventData.Payload.FirstOrDefault()));
    }

}
