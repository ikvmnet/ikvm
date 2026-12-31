using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Compares text against a snapshot embedded in the test assembly from the 'CompilerSnapshots' directory. Set the
    /// environment variable IKVM_TESTS_UPDATE_SNAPSHOTS=true to write the actual text to the snapshot files in the
    /// source tree instead.
    /// </summary>
    /// <remarks>
    /// .NET Framework's ILGenerator encodes the same IL differently (for example, it does not use the short forms of
    /// ldc.i4, and it computes a different max stack), so tests running on .NET Framework use their own snapshots,
    /// named '{name}.netfx.il'. The ILGenerator of .NET 6 computes a larger max stack than those of later versions, so
    /// the max stack is not compared there.
    /// </remarks>
    static class SnapshotAssert
    {

        const string UpdateVariable = "IKVM_TESTS_UPDATE_SNAPSHOTS";

        static readonly string FileSuffix = RuntimeInformation.FrameworkDescription.StartsWith(".NET Framework", StringComparison.Ordinal) ? ".netfx.il" : ".il";

        public static void Match(string name, string actual, [CallerFilePath] string callerFilePath = "")
        {
            if (string.Equals(Environment.GetEnvironmentVariable(UpdateVariable), "true", StringComparison.OrdinalIgnoreCase))
            {
                // the max stack of .NET 6 is not the one to record
                if (Environment.Version.Major == 6)
                    return;

                var path = Path.Combine(Path.GetDirectoryName(callerFilePath), "CompilerSnapshots", name + FileSuffix);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, Normalize(actual));
                return;
            }

            MatchRecorded(name, actual);
        }

        /// <summary>
        /// Compares text against a snapshot that another test records, so never writes it.
        /// </summary>
        public static void MatchRecorded(string name, string actual)
        {
            actual = Normalize(actual);
            var fileName = name + FileSuffix;

            using var stream = typeof(SnapshotAssert).Assembly.GetManifestResourceStream("CompilerSnapshots/" + fileName);
            if (stream == null)
                Assert.Fail($"Snapshot '{fileName}' does not exist. Run the test with {UpdateVariable}=true to create it.");

            using var reader = new StreamReader(stream);
            var expected = Normalize(reader.ReadToEnd());
            if (Environment.Version.Major == 6)
                (expected, actual) = (RemoveMaxStack(expected), RemoveMaxStack(actual));

            if (expected != actual)
                Assert.Fail($"Snapshot '{fileName}' does not match. If the change is intended, run the test with {UpdateVariable}=true to update it.\n\nExpected:\n{expected}\nActual:\n{actual}");
        }

        static string Normalize(string text)
        {
            return text.Replace("\r\n", "\n");
        }

        /// <summary>
        /// Removes the lines with the max stack from a listing.
        /// </summary>
        static string RemoveMaxStack(string text)
        {
            return Regex.Replace(text, @"^\.maxstack \d+\n", "", RegexOptions.Multiline);
        }

    }

}
