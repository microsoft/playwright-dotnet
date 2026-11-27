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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/clientStackTrace.ts.</summary>
// .NET: upstream parses the text of an Error stack and tells the frames of the library by
// their directory. Here the frames come from System.Diagnostics.StackTrace and the library
// is told by the namespace of the method. A frame has a file only when the assembly of the
// user has a PDB. See "Stack traces and the API zone" in docs/porting.md.
internal static class ClientStackTrace
{
    private static readonly ConcurrentDictionary<(Type Type, string Name), bool> _isPublicCache = new();
    private static readonly Regex _generatedName = new("<([^<>]+)>", RegexOptions.Compiled);

    internal static (List<channels.StackFrame> Frames, string ApiName, bool IsPublicApi) CaptureLibraryStackTrace()
    {
        var stack = new StackTrace(true);

        var parsedFrames = new List<(channels.StackFrame? Frame, MethodBase? Method, bool IsPlaywrightLibrary)>();
        for (int i = 0; i < stack.FrameCount; ++i)
        {
            var sf = stack.GetFrame(i);
            var method = sf?.GetMethod();
            string? ns = method?.ReflectedType?.Namespace;
            // .NET: the frames of the runtime between two frames of the library, the ones of the
            // async machinery, are not frames of the caller.
            if (sf == null || method == null || IsRuntimeNamespace(ns))
            {
                continue;
            }
            string? fileName = sf.GetFileName();
            var frame = string.IsNullOrEmpty(fileName) ? null : new channels.StackFrame { File = fileName!, Line = sf.GetFileLineNumber(), Column = sf.GetFileColumnNumber() };
            parsedFrames.Add((frame, method, IsPlaywrightInternalNamespace(ns)));
        }

        string apiName = string.Empty;
        bool isPublicApi = true;

        // Deepest transition between non-client code calling into client
        // code is the api entry.
        for (int i = 0; i < parsedFrames.Count - 1; i++)
        {
            var parsedFrame = parsedFrames[i];
            if (parsedFrame.IsPlaywrightLibrary && !parsedFrames[i + 1].IsPlaywrightLibrary)
            {
                (apiName, isPublicApi) = NormalizeAPIName(parsedFrame.Method!);
                break;
            }
        }

        // .NET: the frames of the library are left out, and so is a frame without a file.
        return (parsedFrames.Where(p => !p.IsPlaywrightLibrary && p.Frame != null).Select(p => p.Frame!).ToList(), apiName, isPublicApi);
    }

    // .NET: "Page.ClickAsync" where upstream has "page.click". The method of an async method
    // or of a lambda is in a class that the compiler made, with the name of the method in
    // angle brackets: "<ClickAsync>d__12", "<>c__DisplayClass5_0.<ClickAsync>b__0".
    private static (string ApiName, bool IsPublic) NormalizeAPIName(MethodBase method)
    {
        string name = method.Name;
        var match = _generatedName.Match(name);
        var type = method.DeclaringType;
        while (type != null && type.Name.StartsWith("<", StringComparison.Ordinal))
        {
            if (!match.Success)
            {
                match = _generatedName.Match(type.Name);
            }
            type = type.DeclaringType;
        }
        if (match.Success)
        {
            name = match.Groups[1].Value;
        }
        if (type == null)
        {
            return (name, true);
        }
        string typeName = type.Name;
        int arity = typeName.IndexOf('`');
        if (arity != -1)
        {
            typeName = typeName.Substring(0, arity);
        }
        bool isPublic = _isPublicCache.GetOrAdd((type, name), key => key.Type.GetMember(key.Name, MemberTypes.Method, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static).Length > 0);
        return (typeName + "." + name, isPublic);
    }

    private static bool IsRuntimeNamespace(string? namespaceName)
    {
        return namespaceName != null &&
            (namespaceName == "System" || namespaceName.StartsWith("System.", StringComparison.Ordinal));
    }

    // .NET: a new namespace for library code has to be added here.
    private static bool IsPlaywrightInternalNamespace(string? namespaceName)
    {
        return namespaceName != null &&
            (namespaceName == "Microsoft.Playwright" ||
            namespaceName.StartsWith("Microsoft.Playwright.Impl", StringComparison.Ordinal) ||
            namespaceName.StartsWith("Microsoft.Playwright.Transport", StringComparison.Ordinal) ||
            namespaceName.StartsWith("Microsoft.Playwright.Helpers", StringComparison.Ordinal) ||
            namespaceName.StartsWith("Microsoft.Playwright.Protocol", StringComparison.Ordinal));
    }
}
