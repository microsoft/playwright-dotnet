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

using System;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of what the client uses of packages/utils/debugLogger.ts.</summary>
// .NET: upstream uses the "debug" package. Here the names of the DEBUG environment variable
// are matched by hand, a line goes to stderr and to System.Diagnostics.Trace, and the
// variable is read when a connection is made. The raw messages of the protocol are
// 'pw:channel:send' and 'pw:channel:recv', which Playwright.CreateAsync() logs.
internal static class DebugLogger
{
    private static volatile string? _namespaces;

    internal static void Reload()
    {
        _namespaces = Environment.GetEnvironmentVariable("DEBUG");
    }

    internal static void Log(string name, string message)
    {
        if (!IsEnabled(name))
        {
            return;
        }
        string line = $"pw:{name}: {message}";
        Trace.WriteLine(line);
        Console.Error.WriteLine(line);
    }

    internal static bool IsEnabled(string name)
    {
        string? namespaces = _namespaces;
        if (string.IsNullOrEmpty(namespaces))
        {
            return false;
        }
        name = "pw:" + name;
        bool enabled = false;
        foreach (string part in namespaces!.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            bool skip = part.StartsWith("-", StringComparison.Ordinal);
            string pattern = "^" + Regex.Escape(skip ? part.Substring(1) : part).Replace("\\*", ".*?") + "$";
            if (!Regex.IsMatch(name, pattern))
            {
                continue;
            }
            if (skip)
            {
                return false;
            }
            enabled = true;
        }
        return enabled;
    }
}
