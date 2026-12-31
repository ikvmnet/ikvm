using System.IO;
using System.Threading.Tasks;

using CliWrap;
using CliWrap.Buffered;

namespace IKVM.Tests.Tools;

/// <summary>
/// Starts the tools of the JDK image, such as <c>xjc</c>.
/// </summary>
static class JdkTool
{

    /// <summary>
    /// Runs a tool to its end and returns its exit code and everything it printed.
    /// </summary>
    /// <param name="name">The name of the program in the <c>bin</c> folder of the image.</param>
    /// <param name="arguments"></param>
    /// <returns></returns>
    public static async Task<BufferedCommandResult> RunAsync(string name, params string[] arguments)
    {
        var path = Path.Combine(java.lang.System.getProperty("java.home"), "bin", name);

        // the permission is lost if the tests were copied from another machine
        new java.io.File(path).setExecutable(true, false);

        return await Cli.Wrap(path)
            .WithArguments(arguments)
            .WithValidation(CommandResultValidation.None)
            .ExecuteBufferedAsync();
    }

}
