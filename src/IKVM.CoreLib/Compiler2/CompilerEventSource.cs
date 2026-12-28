using System.Diagnostics.Tracing;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The events with which a tool such as PerfView or dotnet-trace can see which methods are compiled, and how long each step takes.
/// </summary>
/// <remarks>
/// The start and the stop of a method are informational, those of its steps are verbose. If the code of a method is wrong, the step that finds the
/// error has no stop, and that of the method comes next. As long as there is no listener, an event costs next to nothing. All events of a method
/// come from the thread that compiles it.
/// </remarks>
[EventSource(Name = "IKVM.Compiler")]
sealed class CompilerEventSource : EventSource
{

    const int MethodStartId = 1;
    const int MethodStopId = 2;
    const int DecodeStartId = 3;
    const int DecodeStopId = 4;
    const int AnalyzeStartId = 5;
    const int AnalyzeStopId = 6;
    const int LayoutStartId = 7;
    const int LayoutStopId = 8;
    const int WriteStartId = 9;
    const int WriteStopId = 10;

    /// <summary>
    /// Gets the event source.
    /// </summary>
    public static CompilerEventSource Instance { get; } = new();

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    CompilerEventSource()
    {

    }

    /// <summary>
    /// Gets whether there is a listener for the start and the stop of each method.
    /// </summary>
    [NonEvent]
    public bool TracesMethods() => IsEnabled(EventLevel.Informational, EventKeywords.None);

    /// <summary>
    /// A method begins to be compiled. Only call this if <see cref="TracesMethods"/> says so.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="methodName"></param>
    /// <param name="methodDescriptor"></param>
    /// <param name="codeLength">The number of bytes of the Java code.</param>
    [Event(MethodStartId, Level = EventLevel.Informational)]
    public void MethodStart(string className, string methodName, string methodDescriptor, int codeLength) => WriteEvent(MethodStartId, className, methodName, methodDescriptor, codeLength);

    /// <summary>
    /// The method has been compiled, or its code is wrong. Only call this if <see cref="TracesMethods"/> says so.
    /// </summary>
    [Event(MethodStopId, Level = EventLevel.Informational)]
    public void MethodStop() => WriteEvent(MethodStopId);

    /// <summary>
    /// The Java code begins to be decoded.
    /// </summary>
    [Event(DecodeStartId, Level = EventLevel.Verbose)]
    public void DecodeStart() => WriteStep(DecodeStartId);

    /// <summary>
    /// The Java code has been decoded.
    /// </summary>
    [Event(DecodeStopId, Level = EventLevel.Verbose)]
    public void DecodeStop() => WriteStep(DecodeStopId);

    /// <summary>
    /// The method begins to be verified and analyzed.
    /// </summary>
    [Event(AnalyzeStartId, Level = EventLevel.Verbose)]
    public void AnalyzeStart() => WriteStep(AnalyzeStartId);

    /// <summary>
    /// The method is correct, and what the CIL needs to know about its values is known.
    /// </summary>
    [Event(AnalyzeStopId, Level = EventLevel.Verbose)]
    public void AnalyzeStop() => WriteStep(AnalyzeStopId);

    /// <summary>
    /// The order of the instructions and the try blocks begin to be determined.
    /// </summary>
    [Event(LayoutStartId, Level = EventLevel.Verbose)]
    public void LayoutStart() => WriteStep(LayoutStartId);

    /// <summary>
    /// The order of the instructions and the try blocks are known.
    /// </summary>
    [Event(LayoutStopId, Level = EventLevel.Verbose)]
    public void LayoutStop() => WriteStep(LayoutStopId);

    /// <summary>
    /// The CIL begins to be written.
    /// </summary>
    [Event(WriteStartId, Level = EventLevel.Verbose)]
    public void WriteStart() => WriteStep(WriteStartId);

    /// <summary>
    /// The CIL has been written.
    /// </summary>
    [Event(WriteStopId, Level = EventLevel.Verbose)]
    public void WriteStop() => WriteStep(WriteStopId);

    /// <summary>
    /// Writes an event of a step, if there is a listener.
    /// </summary>
    /// <param name="eventId"></param>
    [NonEvent]
    void WriteStep(int eventId)
    {
        if (IsEnabled(EventLevel.Verbose, EventKeywords.None))
            WriteEvent(eventId);
    }

}
