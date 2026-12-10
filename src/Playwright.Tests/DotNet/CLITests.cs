/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all
 * copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 * SOFTWARE.
 */

using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Playwright.Impl;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of the playwright.ps1 script and of the driver process that it starts.</summary>
public class CLITests : UpstreamPlaywrightTest
{
    private readonly string playwrightPs1Path = Path.Join(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "Playwright", "bin", "Debug", "netstandard2.0", "playwright.ps1");

    [DotNetTest]
    public void ShouldBeAbleToRunCLICommands()
    {
        string screenshotFile = Info.OutputPath("screenshot.png");
        var (stdout, stderr, exitCode) = ExecutePlaywrightPs1(new[] { "screenshot", "-b", BrowserName, "data:text/html,Foobar", screenshotFile });
        Assert.That(exitCode, Is.EqualTo(0));
        Assert.That(File.Exists(screenshotFile), Is.True);
        Assert.That(stdout, Does.Contain("Foobar"));
        Assert.That(stdout, Does.Contain(screenshotFile));
    }

    [DotNetTest]
    public void ShouldReturnExitCode1ForCommandNotFound()
    {
        var (stdout, stderr, exitCode) = ExecutePlaywrightPs1(new[] { "this-command-is-not-found" });

        Assert.That(exitCode, Is.EqualTo(1));
        Assert.That(stderr, Does.Contain("this-command-is-not-found"));
        Assert.That(stderr, Does.Contain("unknown command"));
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3430
    [DotNetTest]
    [TestCase("", "\"\"")]
    [TestCase("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [TestCase(@"C:\My Dir\", "\"C:\\My Dir\\\\\"")]
    [TestCase("plain", "\"plain\"")]
    [NonParallelizable]
    public void ShouldPreserveCLIArguments(string argument, string expected)
    {
        var entrypoint = CreateDriver("driver");
        WithEnvironment(new() { ["PLAYWRIGHT_NODEJS_PATH"] = Environment.ProcessPath, ["PLAYWRIGHT_DRIVER_SEARCH_PATH"] = Info.OutputPath("driver") }, () =>
        {
            var method = typeof(Program).GetMethod("CreateDriverProcess", BindingFlags.NonPublic | BindingFlags.Static);
            using var process = (Process)method.Invoke(null, new object[] { new[] { argument }, true });
            Assert.That(process.StartInfo.FileName, Is.EqualTo(Environment.ProcessPath));
            Assert.That(process.StartInfo.Arguments, Is.EqualTo($"\"{entrypoint}\" {expected}"));
        });
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3430
    [DotNetTest]
    [NonParallelizable]
    public void ShouldQuoteEntrypointWithoutArguments()
    {
        var entrypoint = CreateDriver("John Smith");
        WithEnvironment(new() { ["PLAYWRIGHT_NODEJS_PATH"] = Environment.ProcessPath, ["PLAYWRIGHT_DRIVER_SEARCH_PATH"] = Info.OutputPath("John Smith") }, () =>
        {
            Assert.That(Driver.GetExecutablePath().GetArgs(null), Is.EqualTo($"\"{entrypoint}\""));
        });
    }

    [DotNetTest]
    [NonParallelizable]
    public void ShouldTellToInstallNodeThatIsMissing()
    {
        WithEnvironment(new() { ["PLAYWRIGHT_NODEJS_PATH"] = null, ["PLAYWRIGHT_BROWSERS_PATH"] = Info.OutputPath("browsers") }, () =>
        {
            var exception = Assert.Throws<PlaywrightException>(() => Driver.GetExecutablePath());
            Assert.That(exception.Message, Does.Contain(Info.OutputPath("browsers", $"node-v{NodeInstaller.Version}-{NodeInstaller.Platform}")));
            Assert.That(exception.Message, Does.Contain("playwright.ps1 install"));
        });
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3428
    [DotNetTest]
    [NonParallelizable]
    public void ShouldUseTheNodeOfTheOtherArchitectureOnMacOS()
    {
        Info.Skip(!RuntimeInformation.IsOSPlatform(OSPlatform.OSX), "macOS runs the binaries of both architectures");
        var otherPlatform = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "darwin-x64" : "darwin-arm64";
        var node = Info.OutputPath("browsers", $"node-v{NodeInstaller.Version}-{otherPlatform}", "node");
        Directory.CreateDirectory(Path.GetDirectoryName(node));
        File.WriteAllText(node, string.Empty);
        WithEnvironment(new() { ["PLAYWRIGHT_NODEJS_PATH"] = null, ["PLAYWRIGHT_BROWSERS_PATH"] = Info.OutputPath("browsers") }, () =>
        {
            Assert.That(Driver.GetExecutablePath().ExecutablePath, Is.EqualTo(node));
        });
    }

    [DotNetTest]
    public void ShouldInstallNode()
    {
        var content = Encoding.UTF8.GetBytes("#!/bin/sh\necho node\n");
        var log = new List<string>();
        var directory = Info.OutputPath("browsers", "node-v1.2.3-test");
        var executable = Path.Combine(directory, "node");
        if (OperatingSystem.IsWindows())
        {
            // Node.js for Windows is a file, and an archive for the other platforms.
            executable += ".exe";
            Server.SetRoute("/builds/node/test/1.2.3/node.exe", (req, res) => res.End(content));
            NodeInstaller.Install(Server.Prefix + "/builds/node/test/1.2.3/node.exe", Sha256(content), directory, log.Add);
        }
        else
        {
            var archive = NodeArchive("node-v1.2.3-test", content);
            Server.SetRoute("/builds/node/test/1.2.3/node.tar.gz", (req, res) => res.End(archive));
            NodeInstaller.Install(Server.Prefix + "/builds/node/test/1.2.3/node.tar.gz", Sha256(archive), directory, log.Add);
            Assert.That(File.GetUnixFileMode(executable) & UnixFileMode.UserExecute, Is.EqualTo(UnixFileMode.UserExecute));
        }
        Assert.That(File.ReadAllBytes(executable), Is.EqualTo(content));
        Assert.That(Directory.GetFileSystemEntries(directory), Is.EqualTo(new[] { executable }));
        Assert.That(Directory.GetFileSystemEntries(Info.OutputPath("browsers")), Is.EqualTo(new[] { directory }));
        Assert.That(log[^1], Is.EqualTo($"{NodeInstaller.Title} downloaded to {directory}"));
    }

    [DotNetTest]
    public void ShouldNotInstallNodeWithAnotherChecksum()
    {
        var requests = 0;
        Server.SetRoute("/builds/node/test/1.2.3/node.exe", (req, res) =>
        {
            requests++;
            res.End("not node");
        });
        var directory = Info.OutputPath("browsers", "node-v1.2.3-test");
        var exception = Assert.Throws<PlaywrightException>(() => NodeInstaller.Install(Server.Prefix + "/builds/node/test/1.2.3/node.exe", Sha256(Encoding.UTF8.GetBytes("node")), directory, _ => { }));
        Assert.That(exception.Message, Does.Contain("SHA-256"));
        Assert.That(requests, Is.EqualTo(3));
        Assert.That(Directory.GetFileSystemEntries(Info.OutputPath("browsers")), Is.Empty);
    }

    [DotNetTest]
    [NonParallelizable]
    public void ShouldInstallOnlyNodeForInstallDriver()
    {
        // With PLAYWRIGHT_NODEJS_PATH there is nothing to download.
        WithEnvironment(new() { ["PLAYWRIGHT_NODEJS_PATH"] = Environment.ProcessPath }, () =>
        {
            var log = new List<string>();
            Assert.That(Program.InstallNode(["install", "driver"], log.Add), Is.Null);
            Assert.That(log, Is.EqualTo(new[] { $"Skipping the download of {NodeInstaller.Title}: PLAYWRIGHT_NODEJS_PATH is set." }));
            Assert.That(Program.InstallNode(["install", "--with-deps", "driver", "chromium"], _ => { }), Is.EqualTo(new[] { "install", "--with-deps", "chromium" }));
            Assert.That(Program.InstallNode(["install"], _ => { }), Is.EqualTo(new[] { "install" }));
            Assert.That(Program.InstallNode(["install-deps", "driver"], _ => { }), Is.Null);
            Assert.That(Program.InstallNode(["install-deps", "driver", "chromium"], _ => { }), Is.EqualTo(new[] { "install-deps", "chromium" }));
            Assert.That(Program.InstallNode(["codegen", "driver"], _ => { }), Is.EqualTo(new[] { "codegen", "driver" }));
        });
    }

    private string CreateDriver(string name)
    {
        var entrypoint = Info.OutputPath(name, ".playwright", "package", "cli.js");
        Directory.CreateDirectory(Path.GetDirectoryName(entrypoint));
        File.WriteAllText(entrypoint, string.Empty);
        return entrypoint;
    }

    private static void WithEnvironment(Dictionary<string, string> variables, Action action)
    {
        var previous = variables.Keys.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var (name, value) in variables)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
            action();
        }
        finally
        {
            foreach (var (name, value) in previous)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    private static string Sha256(byte[] content) => Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    /// <summary>An archive as Node.js has it: the binary is in bin/, after a file with a name too long for a ustar header.</summary>
    private static byte[] NodeArchive(string name, byte[] node)
    {
        using var archive = new MemoryStream();
        using (var gzip = new GZipStream(archive, CompressionMode.Compress))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, $"{name}/"));
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"{name}/lib/{new string('a', 300)}/bin/node") { DataStream = new MemoryStream(new byte[1000]) });
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"{name}/bin/node") { DataStream = new MemoryStream(node) });
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"{name}/README.md") { DataStream = new MemoryStream(new byte[10]) });
        }
        return archive.ToArray();
    }

    // Out of process execution of playwright.ps1
    private (string stdout, string stderr, int exitCode) ExecutePlaywrightPs1(string[] arguments)
    {
        var startInfo = new ProcessStartInfo("pwsh")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add(playwrightPs1Path);
        foreach (string arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }
        using var pwProcess = new Process()
        {
            StartInfo = startInfo,
        };

        pwProcess.Start();
        pwProcess.WaitForExit();
        return (pwProcess.StandardOutput.ReadToEnd(), pwProcess.StandardError.ReadToEnd(), pwProcess.ExitCode);
    }
}
