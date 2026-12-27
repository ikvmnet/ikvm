using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

using FluentAssertions;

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
    /// the max stack is not compared there. An ILASM listing that <see cref="IlasmSink"/> writes is the same on every
    /// framework; its snapshot is '{name}.ilasm.il'.
    /// </remarks>
    static class SnapshotAssert
    {

        const string UpdateVariable = "IKVM_TESTS_UPDATE_SNAPSHOTS";

        static readonly string FileSuffix = RuntimeInformation.FrameworkDescription.StartsWith(".NET Framework", StringComparison.Ordinal) ? ".netfx.il" : ".il";

        static bool IsUpdating => string.Equals(Environment.GetEnvironmentVariable(UpdateVariable), "true", StringComparison.OrdinalIgnoreCase);

        public static void Match(string name, string actual, [CallerFilePath] string callerFilePath = "")
        {
            MatchFile(name + FileSuffix, actual, callerFilePath);
        }

        /// <summary>
        /// Compares an ILASM listing with its snapshot.
        /// </summary>
        public static void MatchListing(string name, string listing, [CallerFilePath] string callerFilePath = "")
        {
            MatchFile(name + ".ilasm.il", listing, callerFilePath);
        }

        /// <summary>
        /// Checks that an ILASM listing has the opcodes of the snapshot that <see cref="Match"/> records for .NET, in the same
        /// order and whichever short forms each has. The operands are in the listing's own snapshot.
        /// </summary>
        public static void MatchRuntimeOpCodes(string name, string listing)
        {
            // the embedded snapshot is the old one while new ones are being written
            if (IsUpdating)
                return;

            static IEnumerable<string> OpCodes(string text, string instruction) => Regex.Matches(text, instruction, RegexOptions.Multiline).Cast<Match>().Select(i => Regex.Replace(i.Groups[1].Value, @"(?<=^(ldc\.i4|ldarg|ldloc|stloc))\.(m1|\d)$|\.s$", "", RegexOptions.IgnoreCase));
            OpCodes(listing, @"^ +(?!catch |finally$|fault$)([a-z]\S*)").Should().Equal(OpCodes(Read(name + ".il"), @"^IL_[0-9a-f]{4}: (\S+)"));
        }

        static void MatchFile(string fileName, string actual, string callerFilePath)
        {
            actual = Normalize(actual);
            if (IsUpdating)
            {
                // the max stack of .NET 6 is not the one to record
                if (Environment.Version.Major == 6)
                    return;

                var path = Path.Combine(Path.GetDirectoryName(callerFilePath), "CompilerSnapshots", fileName);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, actual);
                return;
            }

            var expected = Read(fileName);
            if (Environment.Version.Major == 6)
                (expected, actual) = (RemoveMaxStack(expected), RemoveMaxStack(actual));

            if (expected != actual)
                Assert.Fail($"Snapshot '{fileName}' does not match. If the change is intended, run the test with {UpdateVariable}=true to update it.\n\nExpected:\n{expected}\nActual:\n{actual}");
        }

        static string Read(string fileName)
        {
            using var stream = typeof(SnapshotAssert).Assembly.GetManifestResourceStream("CompilerSnapshots/" + fileName);
            if (stream == null)
                Assert.Fail($"Snapshot '{fileName}' does not exist. Run the test with {UpdateVariable}=true to create it.");

            using var reader = new StreamReader(stream);
            return Normalize(reader.ReadToEnd());
        }

        static string Normalize(string text)
        {
            return text.Replace("\r\n", "\n");
        }

        static string RemoveMaxStack(string text)
        {
            return Regex.Replace(text, @"^\.maxstack \d+\n", "", RegexOptions.Multiline);
        }

    }

}
