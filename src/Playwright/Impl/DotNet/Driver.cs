/*
 * MIT License
 *
 * Copyright (c) 2020 Darío Kondratiuk
 * Modifications copyright (c) Microsoft Corporation.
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
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Microsoft.Playwright.Impl;

internal static class Driver
{
    internal static Dictionary<string, string> EnvironmentVariables { get; } = new()
    {
        ["PW_LANG_NAME"] = "csharp",
        ["PW_LANG_NAME_VERSION"] = $"{Environment.Version.Major}.{Environment.Version.Minor}",
        ["PW_CLI_DISPLAY_VERSION"] = typeof(Driver).Assembly.GetName().Version.ToString(3),
    };

    internal static (string ExecutablePath, Func<string?, string> GetArgs) GetExecutablePath()
    {
        DirectoryInfo? assemblyDirectory = null;
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
        {
            assemblyDirectory = new(AppContext.BaseDirectory);
        }
        if (assemblyDirectory?.Exists != true || !File.Exists(Path.Combine(assemblyDirectory.FullName, "Microsoft.Playwright.dll")))
        {
            var assembly = typeof(Playwright).Assembly;
            if (TryGetCodeBase(assembly, out var codeBase) && codeBase?.IsFile == true)
            {
                assemblyDirectory = new FileInfo(codeBase.LocalPath).Directory;
            }
            else if (!string.IsNullOrEmpty(assembly.Location))
            {
                assemblyDirectory = new FileInfo(assembly.Location).Directory;
            }
            else
            {
                assemblyDirectory = new FileInfo(AppContext.BaseDirectory).Directory;
            }
        }

        string executableFile;
        Func<string?, string> getArgs;

        // When loading the Assembly via the memory we don't have any references where the driver might be located.
        // To workaround this we pass this env from the .ps1 wrapper over to the Assembly.
        var driverSearchPath = Environment.GetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH");
        if (!string.IsNullOrEmpty(driverSearchPath))
        {
            (executableFile, getArgs) = GetPath(driverSearchPath);
            if (!File.Exists(executableFile))
            {
                throw new PlaywrightException("Couldn't find driver in \"PLAYWRIGHT_DRIVER_SEARCH_PATH\"");
            }
            return (executableFile, getArgs);
        }

        (executableFile, getArgs) = GetPath(assemblyDirectory.FullName);
        if (File.Exists(executableFile))
        {
            return (executableFile, getArgs);
        }

        // if the above fails, we can assume we're in the nuget registry
        (executableFile, getArgs) = GetPath(assemblyDirectory.Parent.Parent.FullName);
        if (File.Exists(executableFile))
        {
            return (executableFile, getArgs);
        }

        throw new PlaywrightException($"Driver not found: {executableFile}");
    }

    internal static string QuoteArgument(string argument)
    {
        var result = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            // Backslashes before a quote must be doubled, then the quote escaped.
            result.Append('\\', character == '"' ? (backslashes * 2) + 1 : backslashes);
            result.Append(character);
            backslashes = 0;
        }

        // Escape trailing backslashes so they cannot consume the closing quote.
        result.Append('\\', backslashes * 2);
        result.Append('"');
        return result.ToString();
    }

    private static bool TryGetCodeBase(Assembly assembly, out Uri? codeBase)
    {
        try
        {
            // assembly.CodeBase might throw with:
            // System.NotSupportedException: CodeBase is not supported on assemblies loaded from a single-file bundle.
            Uri.TryCreate(assembly.CodeBase, UriKind.Absolute, out codeBase);
            return true;
        }
        catch (NotSupportedException)
        {
            codeBase = null;
            return false;
        }
    }

    private static (string ExecutablePath, Func<string?, string> GetArgs) GetPath(string driversPath)
    {
        string platformId;
        string nodeExecutable;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            platformId = "win32_x64";
            nodeExecutable = "node.exe";
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            nodeExecutable = "node";
            platformId = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "darwin-arm64" : "darwin-x64";
            var otherPlatformId = platformId == "darwin-arm64" ? "darwin-x64" : "darwin-arm64";
            if (!File.Exists(Path.Combine(driversPath, ".playwright", "node", platformId, nodeExecutable)) &&
                File.Exists(Path.Combine(driversPath, ".playwright", "node", otherPlatformId, nodeExecutable)))
            {
                platformId = otherPlatformId;
            }
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            nodeExecutable = "node";
            platformId = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "linux-arm64" : "linux-x64";
        }
        else
        {
            throw new PlaywrightException("Unknown platform");
        }

        var cliEntrypoint = Path.Combine(driversPath, ".playwright", "package", "cli.js");
        string getArgs(string? args)
        {
            return !string.IsNullOrEmpty(args) ? $"{QuoteArgument(cliEntrypoint)} {args}" : QuoteArgument(cliEntrypoint);
        }
        var nodePath = Environment.GetEnvironmentVariable("PLAYWRIGHT_NODEJS_PATH");
        return (
            !string.IsNullOrEmpty(nodePath) ? nodePath : Path.GetFullPath(Path.Combine(driversPath, ".playwright", "node", platformId, nodeExecutable)),
            getArgs);
    }
}
