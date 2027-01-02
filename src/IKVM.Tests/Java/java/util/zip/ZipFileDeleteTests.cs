using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;

using CliWrap;
using CliWrap.Buffered;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.util.zip;

/// <summary>
/// Tests archives that are opened with OPEN_DELETE when the program ends. The others are in IKVM.Java.Tests.
/// </summary>
[TestClass]
public class ZipFileDeleteTests
{

    /// <summary>
    /// A program that opens the archive of its first argument, reads its entry, and ends without closing it.
    /// </summary>
    const string ProgramSource = """
        package ikvm.tests.zipdelete;

        import java.io.File;
        import java.util.zip.ZipFile;

        public class Main {

            static ZipFile zip;

            public static void main(String[] args) throws Exception {
                zip = new ZipFile(new File(args[0]), ZipFile.OPEN_READ | ZipFile.OPEN_DELETE);
                System.out.println(zip.getInputStream(zip.getEntry("entry")).read());
            }

        }
        """;

    /// <summary>
    /// Windows doesn't delete an open file, not even at the end of the program that has it open.
    /// </summary>
    [TestMethod]
    public async Task ShouldDeleteFileOfOpenArchiveWhenProgramEnds()
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit("ikvm.tests.zipdelete.Main", ProgramSource)]);
        compiler.Compile();

        // the permission is lost if the tests were copied from another machine
        var java = Path.Combine(global::java.lang.System.getProperty("java.home"), "bin", "java");
        new global::java.io.File(java).setExecutable(true, false);

        var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(dir);

        try
        {
            var jar = Path.Combine(dir, "program.jar");
            compiler.WriteJar(jar);

            var zip = Path.Combine(dir, "archive.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            using (var entry = archive.CreateEntry("entry").Open())
                entry.WriteByte(42);

            var result = await Cli.Wrap(java)
                .WithArguments(["-cp", jar, "ikvm.tests.zipdelete.Main", zip])
                .WithValidation(CommandResultValidation.None)
                .ExecuteBufferedAsync();

            result.ExitCode.Should().Be(0, "the program reported: {0}", result.StandardError);
            result.StandardOutput.Trim().Should().Be("42");
            File.Exists(zip).Should().BeFalse();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

}
