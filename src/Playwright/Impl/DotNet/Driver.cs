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
        var packagePath = GetPackagePath();
        var nodePath = Environment.GetEnvironmentVariable("PLAYWRIGHT_NODEJS_PATH");
        if (string.IsNullOrEmpty(nodePath))
        {
            nodePath = NodeInstaller.GetExecutablePath(packagePath);
            if (!File.Exists(nodePath))
            {
                throw new PlaywrightException(
                    $"Node.js that runs the Playwright driver is not installed: {nodePath} does not exist.\n" +
                    "Run the following command to download it, together with the browsers:\n\n" +
                    "    pwsh bin/Debug/netX/playwright.ps1 install\n\n" +
                    "To use another Node.js, set the PLAYWRIGHT_NODEJS_PATH environment variable.");
            }
        }
        else if (!File.Exists(nodePath))
        {
            throw new PlaywrightException($"Node.js not found: PLAYWRIGHT_NODEJS_PATH is \"{nodePath}\"");
        }

        var cliEntrypoint = Path.Combine(packagePath, "cli.js");
        string GetArgs(string? args)
        {
            return !string.IsNullOrEmpty(args) ? $"{QuoteArgument(cliEntrypoint)} {args}" : QuoteArgument(cliEntrypoint);
        }
        return (nodePath, GetArgs);
    }

    /// <summary>The directory of the driver package, <c>.playwright/package</c>.</summary>
    internal static string GetPackagePath()
    {
        // When loading the Assembly via the memory we don't have any references where the driver might be located.
        // To workaround this we pass this env from the .ps1 wrapper over to the Assembly.
        var driverSearchPath = Environment.GetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH");
        if (!string.IsNullOrEmpty(driverSearchPath))
        {
            if (!TryGetPackagePath(driverSearchPath, out var searchResult))
            {
                throw new PlaywrightException("Couldn't find driver in \"PLAYWRIGHT_DRIVER_SEARCH_PATH\"");
            }
            return searchResult;
        }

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

        if (TryGetPackagePath(assemblyDirectory.FullName, out var result))
        {
            return result;
        }

        // if the above fails, we can assume we're in the nuget registry
        if (TryGetPackagePath(assemblyDirectory.Parent.Parent.FullName, out var registryResult))
        {
            return registryResult;
        }

        throw new PlaywrightException($"Driver not found: {result}");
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

    private static bool TryGetPackagePath(string driversPath, out string packagePath)
    {
        packagePath = Path.GetFullPath(Path.Combine(driversPath, ".playwright", "package"));
        return File.Exists(Path.Combine(packagePath, "cli.js"));
    }
}
