using System;
using System.IO;
using System.Linq;

using FluentAssertions;

using Microsoft.Build.Framework;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Moq;

namespace IKVM.MSBuild.Tasks.Tests;

/// <summary>
/// Tests the options that <see cref="IkvmCompiler"/> passes to the compiler.
/// </summary>
[TestClass]
public class IkvmCompilerTests
{

    /// <summary>
    /// The entries of 'NoWarn' are passed as one value, however the project separates them.
    /// </summary>
    [TestMethod]
    [DataRow("1701;1702,CS1591", "-nowarn 1701,1702,CS1591")]
    [DataRow("1701;1702; CS1591", "-nowarn 1701,1702,CS1591")]
    [DataRow("\r\n      1701;1702;\r\n      CS1591;\r\n    ", "-nowarn 1701,1702,CS1591")]
    [DataRow(" ; ", null)]
    [DataRow(null, null)]
    public void NoWarnIsPassedAsOneValue(string noWarn, string expected)
    {
        GetOption(new IkvmCompiler() { NoWarn = noWarn }, "-nowarn").Should().Be(expected);
    }

    /// <summary>
    /// The entries of 'WarningsAsErrors' are passed as one value, unless 'TreatWarningsAsErrors' makes all warnings errors.
    /// </summary>
    [TestMethod]
    [DataRow(false, ";NU1605", "-warnaserror NU1605")]
    [DataRow(false, ";NU1605; nullable;\n      CS8602;\n    ", "-warnaserror NU1605,nullable,CS8602")]
    [DataRow(false, ";", null)]
    [DataRow(false, null, null)]
    [DataRow(true, null, "-warnaserror")]
    [DataRow(true, ";NU1605", "-warnaserror")]
    public void WarningsAsErrorsIsPassedAsOneValue(bool treatWarningsAsErrors, string warningsAsErrors, string expected)
    {
        GetOption(new IkvmCompiler() { TreatWarningsAsErrors = treatWarningsAsErrors, WarningsAsErrors = warningsAsErrors }, "-warnaserror").Should().Be(expected);
    }

    /// <summary>
    /// Runs the task and returns the line of the response file that sets the given option, or <c>null</c> if none does.
    /// </summary>
    /// <remarks>
    /// There is no compiler where the task looks for it, but it notices that only after it has written the response file.
    /// </remarks>
    static string GetOption(IkvmCompiler task, string name)
    {
        var directory = Path.Combine(Path.GetTempPath(), "IkvmCompilerTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            task.BuildEngine = new Mock<IBuildEngine>().Object;
            task.ToolPath = directory;
            task.ResponseFile = Path.Combine(directory, "ikvmc.rsp");
            task.Input = [];
            task.Output = Path.Combine(directory, "output.dll");
            FluentActions.Invoking(() => task.Execute()).Should().Throw<FileNotFoundException>();
            return File.ReadAllLines(task.ResponseFile).SingleOrDefault(i => i.Split(' ')[0] == name);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

}
