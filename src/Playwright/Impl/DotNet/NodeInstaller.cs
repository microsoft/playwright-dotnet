/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>
/// The Node.js that runs the driver. The package does not have it: <c>playwright.ps1 install</c>
/// downloads it into the directory of the browsers, <c>node-v&lt;version&gt;-&lt;platform&gt;</c>.
/// </summary>
internal static class NodeInstaller
{
    private const int DownloadAttempts = 3;

    internal static string Version { get; } = ReadResource("NODE_VERSION").Trim();

    internal static string Title => $"Node.js {Version} (driver)";

    /// <summary>The platform as the Node.js downloads name it. Every Windows runs the x64 binary.</summary>
    internal static string Platform
    {
        get
        {
            var architecture = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return "win-x64";
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return "darwin-" + architecture;
            }
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                return "linux-" + architecture;
            }
            throw new PlaywrightException("Unknown platform");
        }
    }

    internal static string DownloadUrl
    {
        get
        {
            var host = Environment.GetEnvironmentVariable("PLAYWRIGHT_NODEJS_DOWNLOAD_HOST");
            if (string.IsNullOrEmpty(host))
            {
                host = Environment.GetEnvironmentVariable("PLAYWRIGHT_DOWNLOAD_HOST");
            }
            if (string.IsNullOrEmpty(host))
            {
                host = "https://cdn.playwright.dev";
            }
            // The path has the platform as the driver names it, and no name of the Node.js release
            // files: the CDN has a redirect per platform.
            var file = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "node.exe" : "node.tar.gz";
            return $"{host.TrimEnd('/')}/builds/node/{Platform.Replace("darwin-", "mac-")}/{Version}/{file}";
        }
    }

    private static string ExecutableName => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "node.exe" : "node";

    /// <summary>The directory of the browsers, as <c>registryDirectory</c> of the driver computes it.</summary>
    /// <param name="packagePath">The directory of the driver package, <c>.playwright/package</c>.</param>
    internal static string GetRegistryDirectory(string packagePath)
    {
        var result = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH");
        if (result == "0")
        {
            result = Path.Combine(packagePath, ".local-browsers");
        }
        else if (string.IsNullOrEmpty(result))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string? cache;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                cache = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                cache = string.IsNullOrEmpty(cache) ? Path.Combine(home, "AppData", "Local") : cache;
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                cache = Path.Combine(home, "Library", "Caches");
            }
            else
            {
                cache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
                cache = string.IsNullOrEmpty(cache) ? Path.Combine(home, ".cache") : cache;
            }
            result = Path.Combine(cache, "ms-playwright");
        }
        return Path.GetFullPath(result);
    }

    internal static string GetDirectory(string packagePath, string platform)
        => Path.Combine(GetRegistryDirectory(packagePath), $"node-v{Version}-{platform}");

    internal static string GetExecutablePath(string packagePath)
    {
        var platform = Platform;
        var result = Path.Combine(GetDirectory(packagePath, platform), ExecutableName);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX) && !File.Exists(result))
        {
            // macOS runs the binaries of both architectures: `install` can run in a process of
            // another architecture than the tests.
            var other = Path.Combine(GetDirectory(packagePath, platform == "darwin-arm64" ? "darwin-x64" : "darwin-arm64"), ExecutableName);
            if (File.Exists(other))
            {
                return other;
            }
        }
        return result;
    }

    internal static void Install(string packagePath, Action<string> log)
    {
        var directory = GetDirectory(packagePath, Platform);
        if (!File.Exists(Path.Combine(directory, ExecutableName)))
        {
            // NODE_SHA256 has the lines of SHASUMS256.txt of the Node.js release.
            var file = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? $"{Platform}/node.exe" : $"node-v{Version}-{Platform}.tar.gz";
            var sha256 = ReadResource("NODE_SHA256").Split('\n').First(line => line.TrimEnd().EndsWith("  " + file, StringComparison.Ordinal)).Substring(0, 64);
            Install(DownloadUrl, sha256, directory, log);
        }
    }

    internal static void Install(string url, string sha256, string directory, Action<string> log)
    {
        log($"Downloading {Title} from {url}");
        var executable = Path.Combine(directory, ExecutableName);
        // The download goes next to the directory, and a rename puts it in place: a directory
        // that exists is complete.
        var temporaryDirectory = $"{directory}.tmp-{Guid.NewGuid():N}";
        Directory.CreateDirectory(temporaryDirectory);
        try
        {
            var download = Path.Combine(temporaryDirectory, "download");
            for (var attempt = 1; ; attempt++)
            {
                try
                {
#pragma warning disable VSTHRD002 // The command line tool is synchronous.
                    DownloadAsync(url, sha256, download, log).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
                    break;
                }
                catch (Exception e) when (attempt < DownloadAttempts)
                {
                    log($"{e.Message}, retrying...");
                }
            }
            var temporaryExecutable = Path.Combine(temporaryDirectory, ExecutableName);
            if (url.EndsWith(".tar.gz", StringComparison.Ordinal))
            {
                ExtractNodeFromTarGz(download, temporaryExecutable);
                File.Delete(download);
                MakeExecutable(temporaryExecutable);
            }
            else
            {
                File.Move(download, temporaryExecutable);
            }
            try
            {
                Directory.Move(temporaryDirectory, directory);
            }
            catch (IOException) when (File.Exists(executable))
            {
                // Another process installed it at the same time.
            }
        }
        finally
        {
            if (Directory.Exists(temporaryDirectory))
            {
                Directory.Delete(temporaryDirectory, true);
            }
        }
        log($"{Title} downloaded to {directory}");
    }

    private static async Task DownloadAsync(string url, string sha256, string destination, Action<string> log)
    {
        // The time that the server has to answer, and to send the next part of the file.
        if (!int.TryParse(Environment.GetEnvironmentVariable("PLAYWRIGHT_DOWNLOAD_CONNECTION_TIMEOUT"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var timeout) || timeout <= 0)
        {
            timeout = 30_000;
        }
        using var cancellation = new CancellationTokenSource();
        using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            cancellation.CancelAfter(timeout);
            using var response = await client.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead, cancellation.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new PlaywrightException($"Download failed: server returned code {(int)response.StatusCode}. URL: {url}");
            }
            var totalBytes = response.Content.Headers.ContentLength ?? 0;
            using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var output = File.Create(destination);
            var buffer = new byte[81920];
            long downloadedBytes = 0;
            var lastRow = -1;
            while (true)
            {
                cancellation.CancelAfter(timeout);
                var read = await input.ReadAsync(buffer, 0, buffer.Length, cancellation.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }
                await output.WriteAsync(buffer, 0, read, cancellation.Token).ConfigureAwait(false);
                hash.AppendData(buffer, 0, read);
                downloadedBytes += read;
                // The progress of the driver when the output is not a terminal: a line per 10%.
                var row = totalBytes > 0 ? (int)(downloadedBytes * 10 / totalBytes) : lastRow;
                if (row > lastRow)
                {
                    lastRow = row;
                    var megabytes = (totalBytes / 1024.0 / 1024.0).ToString("F1", CultureInfo.InvariantCulture);
                    log($"|{new string('■', row * 8)}{new string(' ', (10 - row) * 8)}| {downloadedBytes * 100 / totalBytes,3}% of {megabytes} MiB");
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw new PlaywrightException($"Download failed: no data from the server in {timeout}ms. URL: {url}");
        }
        catch (HttpRequestException e)
        {
            throw new PlaywrightException($"Download failed: {e.InnerException?.Message ?? e.Message}. URL: {url}", e);
        }
        var actual = string.Concat(hash.GetHashAndReset().Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
        if (actual != sha256)
        {
            throw new PlaywrightException($"Download failed: the SHA-256 of the file is {actual}, expected {sha256}. URL: {url}");
        }
    }

    /// <summary>
    /// Extracts bin/node of the one top directory. The Node.js archive has ustar headers, and pax headers
    /// for the long names.
    /// </summary>
    private static void ExtractNodeFromTarGz(string archive, string destination)
    {
        using var file = File.OpenRead(archive);
        using var tar = new GZipStream(file, CompressionMode.Decompress);
        var header = new byte[512];
        var buffer = new byte[81920];
        while (ReadBlock(tar, header, header.Length) == header.Length && header[0] != 0)
        {
            var name = ReadString(header, 0, 100);
            var prefix = ReadString(header, 345, 155);
            if (prefix.Length > 0)
            {
                name = prefix + "/" + name;
            }
            var sizeField = ReadString(header, 124, 12).Trim();
            var size = sizeField.Length == 0 ? 0 : Convert.ToInt64(sizeField, 8);
            var isFile = header[156] == '0' || header[156] == 0;
            var isNode = isFile && name.EndsWith("/bin/node", StringComparison.Ordinal) && name.IndexOf('/') == name.Length - "/bin/node".Length;
            using var output = isNode ? File.Create(destination) : null;
            // The content takes whole blocks of 512 bytes.
            for (var left = (size + 511) / 512 * 512; left > 0;)
            {
                var read = ReadBlock(tar, buffer, (int)Math.Min(buffer.Length, left));
                if (read == 0)
                {
                    throw new PlaywrightException($"{archive} is not complete");
                }
                output?.Write(buffer, 0, (int)Math.Min(read, size));
                size -= Math.Min(read, size);
                left -= read;
            }
            if (output != null)
            {
                return;
            }
        }
        throw new PlaywrightException($"bin/node is not in {archive}");
    }

    private static int ReadBlock(System.IO.Stream stream, byte[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var read = stream.Read(buffer, total, count - total);
            if (read == 0)
            {
                break;
            }
            total += read;
        }
        return total;
    }

    private static string ReadString(byte[] header, int offset, int length)
    {
        var end = Array.IndexOf(header, (byte)0, offset, length);
        return Encoding.UTF8.GetString(header, offset, (end == -1 ? offset + length : end) - offset);
    }

    private static void MakeExecutable(string path)
    {
        using var chmod = Process.Start(new ProcessStartInfo("chmod", "+x " + Driver.QuoteArgument(path)) { UseShellExecute = false });
        chmod.WaitForExit();
        if (chmod.ExitCode != 0)
        {
            throw new PlaywrightException($"chmod +x {path} failed with exit code {chmod.ExitCode}");
        }
    }

    private static string ReadResource(string name)
    {
        using var reader = new StreamReader(typeof(NodeInstaller).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
