using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using CliWrap;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using javax.net.ssl;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.net
{

    [TestClass]
    public class URLTests
    {

        const string HandlerPkgsMainSource = """
            package ikvm.tests.handlerpkgs;

            public class Main {

                public static void main(String[] args) throws Exception {
                    System.out.println("main");
                    for (String arg : args)
                        System.out.println(new java.net.URL(arg).openConnection().getClass().getName());
                }

            }
            """;

        const string HandlerPkgsHandlerSource = """
            package ikvm.tests.handlerpkgs.http;

            public class Handler extends java.net.URLStreamHandler {

                protected java.net.URLConnection openConnection(java.net.URL u) {
                    return new Connection(u);
                }

                public static class Connection extends java.net.URLConnection {

                    Connection(java.net.URL u) {
                        super(u);
                    }

                    public void connect() {

                    }

                }

            }
            """;

        /// <summary>
        /// Launches a new JVM with the given 'java.protocol.handler.pkgs' value, running a main class that opens a connection to an http
        /// and a file URL and prints the connection types.
        /// </summary>
        /// <param name="pkgs"></param>
        /// <returns></returns>
        static async Task<(int ExitCode, string StdOut, string StdErr)> RunWithProtocolHandlerPkgs(string pkgs)
        {
            var c = new InMemoryCompiler(new[] {
                new InMemoryCodeUnit("ikvm.tests.handlerpkgs.Main", HandlerPkgsMainSource),
                new InMemoryCodeUnit("ikvm.tests.handlerpkgs.http.Handler", HandlerPkgsHandlerSource),
            });
            c.Compile();

            var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(dir);
            var jar = Path.Combine(dir, "handlerpkgs.jar");
            c.WriteJar(jar);

            var exe = Path.Combine(global::java.lang.System.getProperty("java.home"), "bin", "java");
#if NETCOREAPP
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
#if NET7_0_OR_GREATER
                var mod = File.GetUnixFileMode(exe);
                var prm = mod | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
                if (mod != prm)
                    File.SetUnixFileMode(exe, prm);
#else
                var psx = Mono.Unix.UnixFileSystemInfo.GetFileSystemEntry(exe);
                var prm = psx.FileAccessPermissions;
                prm |= Mono.Unix.FileAccessPermissions.UserExecute;
                prm |= Mono.Unix.FileAccessPermissions.GroupExecute;
                prm |= Mono.Unix.FileAccessPermissions.OtherExecute;
                if (prm != psx.FileAccessPermissions)
                    psx.FileAccessPermissions = prm;
#endif
            }
#endif

            try
            {
                var o = new StringBuilder();
                var e = new StringBuilder();
                var r = await Cli.Wrap(exe)
                    .WithArguments(new[] { $"-Djava.protocol.handler.pkgs={pkgs}", "-cp", jar, "ikvm.tests.handlerpkgs.Main", "http://www.site.com/", new global::java.io.File(jar).toURI().toString() })
                    .WithStandardOutputPipe(PipeTarget.ToStringBuilder(o))
                    .WithStandardErrorPipe(PipeTarget.ToStringBuilder(e))
                    .WithValidation(CommandResultValidation.None)
                    .ExecuteAsync();

                return (r.ExitCode, o.ToString(), e.ToString());
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [TestMethod]
        public async Task CanStartWithUnknownProtocolHandlerPkgs()
        {
            var r = await RunWithProtocolHandlerPkgs("Test");
            r.ExitCode.Should().Be(0, r.StdErr);
            r.StdOut.Should().Contain("main");
            r.StdOut.Should().Contain("sun.net.www.protocol.http.HttpURLConnection");
            r.StdOut.Should().Contain("sun.net.www.protocol.file.FileURLConnection");
        }

        [TestMethod]
        public async Task CanUseHandlerFromProtocolHandlerPkgs()
        {
            var r = await RunWithProtocolHandlerPkgs("Test|ikvm.tests.handlerpkgs");
            r.ExitCode.Should().Be(0, r.StdErr);
            r.StdOut.Should().Contain("main");
            r.StdOut.Should().Contain("ikvm.tests.handlerpkgs.http.Handler$Connection");
            r.StdOut.Should().Contain("sun.net.www.protocol.file.FileURLConnection");
        }

        [TestMethod]
        public void CanCreateHttpURL()
        {
            var u = new global::java.net.URL("http://www.site.com/");
            u.getProtocol().Should().Be("http");
            u.getHost().Should().Be("www.site.com");
            u.getPath().Should().Be("/");
        }

        [TestMethod]
        public void CanCreateHttpsURL()
        {
            var u = new global::java.net.URL("https://www.site.com/");
            u.getProtocol().Should().Be("https");
            u.getHost().Should().Be("www.site.com");
            u.getPath().Should().Be("/");
        }

        [TestMethod]
        public void CanCreateWindowsFileURL()
        {
            var u = new global::java.net.URL("file:///c:/dir");
            u.getProtocol().Should().Be("file");
            u.getHost().Should().Be("");
            u.getPath().Should().Be("/c:/dir");
        }

        [TestMethod]
        public void CanCreateUnixFileURL()
        {
            var u = new global::java.net.URL("file:///tmp/foo");
            u.getProtocol().Should().Be("file");
            u.getHost().Should().Be("");
            u.getPath().Should().Be("/tmp/foo");
        }

        /// <summary>
        /// Fetches a page from several badssl.com hosts, to show that TLS works with the certificates and key exchanges they use.
        /// </summary>
        /// <remarks>
        /// badssl.com is a public site that sometimes doesn't accept connections, stops answering or breaks connections off. A host that
        /// cannot be reached, or a connect or read that times out, makes the result inconclusive rather than a failure. After a broken
        /// connection the test tries again every ten seconds for about two minutes, because broken connections sometimes come in bursts.
        /// If every attempt ends that way, it fails, since a mistake in IKVM's handshake can make a server break off the connection too.
        /// Other failures, such as an alert from the server or a rejected certificate, fail the test at once.
        /// </remarks>
        /// <param name="prefix"></param>
        [DataTestMethod]
        [DataRow("tls-v1-2")]
        [DataRow("sha256")]
        //[DataRow("sha384")]
        //[DataRow("sha512")]
        [DataRow("rsa2048")]
        [DataRow("rsa4096")]
        //[DataRow("rsa8192")]
        [DataRow("ecc256")]
        [DataRow("ecc384")]
        //[DataRow("dh480")]
        //[DataRow("dh512")]
        [DataRow("dh1024")]
        public void CanGetFromURL(string prefix)
        {
            var url = $"https://{prefix}.badssl.com/";
            var stopwatch = Stopwatch.StartNew();

            while (true)
            {
                try
                {
                    ReadStartOfPage(url).Should().Contain($"{prefix}.badssl.com");
                    return;
                }
                catch (global::java.io.IOException e) when (IsUnavailable(e))
                {
                    Assert.Inconclusive($"{url} could not be reached or stopped answering: {string.Join(" <- ", Causes(e))}");
                }
                catch (global::java.io.IOException e) when (IsBrokenOff(e) && stopwatch.Elapsed < TimeSpan.FromMinutes(2))
                {
                    // once the two minutes are over, the exception is no longer caught here and fails the test
                    Console.WriteLine($"{url} broke off the connection, next attempt in 10 s: {string.Join(" <- ", Causes(e))}");
                    Thread.Sleep(TimeSpan.FromSeconds(10));
                }
            }
        }

        /// <summary>
        /// Fetches a page and returns what the first read gets of it.
        /// </summary>
        /// <param name="url"></param>
        /// <returns></returns>
        static string ReadStartOfPage(string url)
        {
            // Without timeouts, a host that stops answering can hang the test. The read timeout is longer than the 60 seconds servers
            // commonly allow for a handshake, so a handshake that IKVM stalls should end with the server closing the connection, which
            // fails the test in the end, rather than with a read timeout, which does not.
            var con = new global::java.net.URL(url).openConnection();
            con.setConnectTimeout(30000);
            con.setReadTimeout(90000);
            var stm = con.getInputStream();
            var buf = new byte[8192];
            var bytesRead = stm.read(buf, 0, buf.Length);
            return Encoding.UTF8.GetString(buf, 0, bytesRead);
        }

        /// <summary>
        /// Returns whether the exception, or one of its causes, is a ConnectException, NoRouteToHostException, UnknownHostException or
        /// SocketTimeoutException: the connection was refused, a connect or read timed out, there was no route to the host, or the name
        /// did not resolve. On Windows, the OS giving up on a connection whose data goes unacknowledged is also reported as a read
        /// timeout. The causes are searched because JSSE before 8u512 can wrap a read timeout in an SSLException.
        /// </summary>
        /// <param name="e"></param>
        /// <returns></returns>
        static bool IsUnavailable(Exception e)
        {
            foreach (var t in Causes(e))
                if (t is global::java.net.ConnectException or global::java.net.NoRouteToHostException or global::java.net.UnknownHostException or global::java.net.SocketTimeoutException)
                    return true;

            return false;
        }

        /// <summary>
        /// Returns whether the exception, or one of its causes, is a SocketException or EOFException: the server reset the connection, or
        /// closed it before it answered.
        /// </summary>
        /// <remarks>
        /// ConnectException and NoRouteToHostException are SocketExceptions too, so check <see cref="IsUnavailable"/> first.
        /// </remarks>
        /// <param name="e"></param>
        /// <returns></returns>
        static bool IsBrokenOff(Exception e)
        {
            foreach (var t in Causes(e))
                if (t is global::java.net.SocketException or global::java.io.EOFException)
                    return true;

            return false;
        }

        /// <summary>
        /// Returns the exception followed by its causes. Java lets a chain of causes loop, so it stops after sixteen.
        /// </summary>
        /// <param name="e"></param>
        /// <returns></returns>
        static IEnumerable<Exception> Causes(Exception e)
        {
            var depth = 0;
            for (var t = e; t != null && depth < 16; t = (t as global::java.lang.Throwable)?.getCause(), depth++)
                yield return t;
        }

        [TestMethod]
        public void CanGetFromSecureUrl()
        {
            var stm = new global::java.net.URL("https://repository.jboss.org/nexus/content/repositories/thirdparty-releases/javax/media/jai-core/1.1.3/jai-core-1.1.3.pom").openStream();
            var buf = new byte[8192];
            var bytesRead = stm.read(buf, 0, buf.Length);
            var str = Encoding.UTF8.GetString(buf, 0, bytesRead);
        }

    }

}
