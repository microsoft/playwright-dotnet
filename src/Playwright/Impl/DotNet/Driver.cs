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
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Microsoft.Playwright.Impl;

internal static class Driver
{
    private const string PackagePrefix = "Microsoft.Playwright.";
    private const string DriverPackagePrefix = PackagePrefix + "Driver.";

    private static string NodeExecutable => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "node.exe" : "node";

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
                throw NotFound(driverSearchPath, executableFile, "Couldn't find driver in \"PLAYWRIGHT_DRIVER_SEARCH_PATH\"");
            }
            return (executableFile, getArgs);
        }

        var driversPath = assemblyDirectory.FullName;
        var packageDirectory = assemblyDirectory.Parent?.Parent;
        if (!HasDriver(driversPath) && packageDirectory != null && HasDriver(packageDirectory.FullName))
        {
            // There was no build, and the assembly is in lib/netstandard2.0 of the NuGet package.
            driversPath = packageDirectory.FullName;
        }
        else
        {
            packageDirectory = null;
        }

        (executableFile, getArgs) = GetPath(driversPath);
        if (packageDirectory != null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PLAYWRIGHT_NODEJS_PATH")))
        {
            executableFile = FindNodeInPackages(packageDirectory) ?? executableFile;
        }
        if (!File.Exists(executableFile))
        {
            throw NotFound(driversPath, executableFile, $"Driver not found: {executableFile}");
        }
        return (executableFile, getArgs);
    }

    private static bool HasDriver(string driversPath) => File.Exists(Path.Combine(driversPath, ".playwright", "package", "cli.js"));

    private static PlaywrightException NotFound(string driversPath, string executableFile, string message)
    {
        if (!HasDriver(driversPath))
        {
            return new(message);
        }
        return new($"Node.js not found: {executableFile}\n" +
            $"Install the NuGet package {DriverPackagePrefix}{GetNodePlatforms()[0].PackageSuffix}, or set PLAYWRIGHT_NODEJS_PATH to the path of a Node.js executable.");
    }

    // Finds the driver package with the same version next to the Microsoft.Playwright package:
    // - <root>/microsoft.playwright/<version> in the NuGet cache;
    // - <root>/Microsoft.Playwright.<version> in a folder of nuget.exe.
    private static string? FindNodeInPackages(DirectoryInfo packageDirectory)
    {
        var isNuGetCache = string.Equals(packageDirectory.Parent?.Name, "microsoft.playwright", StringComparison.OrdinalIgnoreCase);
        var root = isNuGetCache ? packageDirectory.Parent?.Parent : packageDirectory.Parent;
        if (root == null || (!isNuGetCache && !packageDirectory.Name.StartsWith(PackagePrefix, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        var version = isNuGetCache ? packageDirectory.Name : packageDirectory.Name.Substring(PackagePrefix.Length);
        foreach (var (folder, packageSuffix) in GetNodePlatforms())
        {
            var package = DriverPackagePrefix + packageSuffix;
            var node = Path.Combine(".playwright", "node", folder, NodeExecutable);
            var packageFolder = isNuGetCache ? Path.Combine(package.ToLowerInvariant(), version) : $"{package}.{version}";
            var candidate = Path.Combine(root.FullName, packageFolder, node);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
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
        string GetNode(string folder) => Path.GetFullPath(Path.Combine(driversPath, ".playwright", "node", folder, NodeExecutable));
        var platforms = GetNodePlatforms();
        var bundledNode = platforms.Select(platform => GetNode(platform.Folder)).FirstOrDefault(File.Exists) ?? GetNode(platforms[0].Folder);

        var cliEntrypoint = Path.Combine(driversPath, ".playwright", "package", "cli.js");
        string getArgs(string? args)
        {
            return !string.IsNullOrEmpty(args) ? $"{QuoteArgument(cliEntrypoint)} {args}" : QuoteArgument(cliEntrypoint);
        }
        var nodePath = Environment.GetEnvironmentVariable("PLAYWRIGHT_NODEJS_PATH");
        return (
            !string.IsNullOrEmpty(nodePath) ? nodePath : bundledNode,
            getArgs);
    }

    // The folders in .playwright/node/ and the packages with the Node.js binaries that this machine can run, the best one first.
    private static (string Folder, string PackageSuffix)[] GetNodePlatforms()
    {
        var isArm64 = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return [("win32_x64", "win-x64")];
        }
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return isArm64
                ? [("darwin-arm64", "osx-arm64"), ("darwin-x64", "osx-x64")]
                : [("darwin-x64", "osx-x64"), ("darwin-arm64", "osx-arm64")];
        }
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return isArm64 ? [("linux-arm64", "linux-arm64")] : [("linux-x64", "linux-x64")];
        }
        throw new PlaywrightException("Unknown platform");
    }
}
