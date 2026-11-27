/*
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of what the client uses of packages/utils/debugLogger.ts.</summary>
// .NET: upstream uses the "debug" package. Here the names of the DEBUG environment variable
// are matched by hand, a line goes to stderr and to System.Diagnostics.Trace, and the
// variable is read when a connection is made. The raw messages of the protocol are
// 'pw:channel:send' and 'pw:channel:recv', which the transport logs.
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
