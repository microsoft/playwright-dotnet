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
