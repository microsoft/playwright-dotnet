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
using System.Collections.Generic;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/isomorphic/headers.ts.</summary>
// .NET: HeadersArray is a list of channels.NameValue, and HeadersObject is what the API takes
// for headers, IEnumerable<KeyValuePair<string, string>>. Without splitSetCookieHeader(),
// which the client does not reach.
internal static class Headers
{
    internal static List<channels.NameValue> HeadersObjectToArray(IEnumerable<KeyValuePair<string, string>>? headers, string? separator = null, string? setCookieSeparator = null)
    {
        if (string.IsNullOrEmpty(setCookieSeparator))
        {
            setCookieSeparator = separator;
        }
        var result = new List<channels.NameValue>();
        if (headers == null)
        {
            return result;
        }
        foreach (var header in headers)
        {
            string name = header.Key;
            string? values = header.Value;
            if (values == null)
            {
                continue;
            }
            if (!string.IsNullOrEmpty(separator))
            {
                string sep = name.ToLowerInvariant() == "set-cookie" ? setCookieSeparator! : separator!;
                foreach (string value in values.Split(new[] { sep }, StringSplitOptions.None))
                {
                    result.Add(new() { Name = name, Value = value.Trim() });
                }
            }
            else
            {
                result.Add(new() { Name = name, Value = values });
            }
        }
        return result;
    }

    internal static Dictionary<string, string> HeadersArrayToObject(IEnumerable<channels.NameValue> headers, bool lowerCase)
    {
        var result = new Dictionary<string, string>();
        foreach (var header in headers)
        {
            result[lowerCase ? header.Name.ToLowerInvariant() : header.Name] = header.Value;
        }
        return result;
    }
}
