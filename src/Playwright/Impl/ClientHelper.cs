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
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/clientHelper.ts.</summary>
internal static class ClientHelper
{
    internal static List<channels.NameValue> EnvObjectToArray(IEnumerable<KeyValuePair<string, string>>? env)
    {
        var result = new List<channels.NameValue>();
        if (env != null)
        {
            foreach (var entry in env)
            {
                if (entry.Value != null)
                {
                    result.Add(new() { Name = entry.Key, Value = entry.Value });
                }
            }
        }
        return result;
    }

    // .NET: a function is never an argument, so there is no "arg". The union
    // "string | { path?, content? }" is the script and its path, as in
    // AddInitScriptAsync(script, scriptPath). File.ReadAllText() is synchronous: the task is
    // complete when the method returns, so the caller stays on its thread.
    internal static Task<string> EvaluationScriptAsync(string? script, string? scriptPath, bool addSourceUrl = true)
    {
        if (script != null)
        {
            return Task.FromResult(script);
        }
        if (scriptPath != null)
        {
            string source = File.ReadAllText(scriptPath);
            if (addSourceUrl)
            {
                source = AddSourceUrlToScript(source, scriptPath);
            }
            return Task.FromResult(source);
        }
        throw new ArgumentException("Either path or content property must be present");
    }

    // .NET: no initScriptSourceWithExposedFunctions(), there is no "exposeFunctions" option.

    internal static string AddSourceUrlToScript(string source, string path)
    {
        return $"{source}\n//# sourceURL={path.Replace("\n", string.Empty)}";
    }
}
