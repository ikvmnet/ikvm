using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Threading;

using FluentAssertions;

using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Compiler2;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The events that a tool can listen to.
/// </summary>
[TestClass]
public class CompilerEventSourceTests : CompilerTestBase
{

    /// <summary>
    /// Keeps the names of the events that a thread writes, with what they say.
    /// </summary>
    sealed class Listener : EventListener
    {

        readonly Thread _thread = Thread.CurrentThread;

        /// <summary>
        /// Gets the events.
        /// </summary>
        public List<string> Events { get; } = [];

        /// <inheritdoc />
        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            // other tests can compile at the same time
            if (Thread.CurrentThread == _thread && eventData.EventSource == CompilerEventSource.Instance)
                Events.Add(string.Join(" ", new object?[] { eventData.EventName }.Concat(eventData.Payload ?? Enumerable.Empty<object?>())));
        }

    }

    /// <summary>
    /// Compiles a method and returns the events of its first compilation.
    /// </summary>
    /// <param name="level">What the listener wants to know.</param>
    /// <param name="writeCode"></param>
    /// <returns></returns>
    string[] GetEvents(EventLevel level, Action<CodeBuilder> writeCode)
    {
        using var listener = new Listener();
        listener.EnableEvents(CompilerEventSource.Instance, level);
        Compile("(I)I", writeCode);

        // every method of a test is compiled twice
        listener.Events.Skip(listener.Events.Count / 2).Should().Equal(listener.Events.Take(listener.Events.Count / 2));
        return listener.Events.Take(listener.Events.Count / 2).ToArray();
    }

    /// <summary>
    /// Each step has a beginning and an end.
    /// </summary>
    [TestMethod]
    public void StepsOfMethod()
    {
        GetEvents(EventLevel.Verbose, code => code.Iload0().Ireturn()).Should().Equal(
            "MethodStart Subject m (I)I 2",
            "DecodeStart", "DecodeStop",
            "AnalyzeStart", "AnalyzeStop",
            "LayoutStart", "LayoutStop",
            "WriteStart", "WriteStop",
            "MethodStop");
    }

    /// <summary>
    /// Without the steps there are only two events for a method.
    /// </summary>
    [TestMethod]
    public void MethodWithoutSteps()
    {
        GetEvents(EventLevel.Informational, code => code.Iload0().Ireturn()).Should().Equal("MethodStart Subject m (I)I 2", "MethodStop");
    }

    /// <summary>
    /// The step that finds an error doesn't come to its end, and there is no other one after it. The end of the method is reported.
    /// </summary>
    [TestMethod]
    public void WrongMethod()
    {
        GetEvents(EventLevel.Verbose, code => code.Iadd().Ireturn()).Should().Equal("MethodStart Subject m (I)I 2", "DecodeStart", "DecodeStop", "AnalyzeStart", "MethodStop");
    }

}
