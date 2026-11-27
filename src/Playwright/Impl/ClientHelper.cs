/*
 * Copyright 2017 Google Inc. All rights reserved.
 * Modifications copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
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
