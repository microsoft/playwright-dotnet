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
using System.Text.Json;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/isomorphic/locatorGenerators.ts.</summary>
// .NET: only locatorCustomDescription(), for Locator.Description. The generators are not
// ported: the driver makes the description of a locator, see Locator.ToString().
internal static class LocatorGenerators
{
    internal static string? LocatorCustomDescription(string selector)
    {
        try
        {
            var parsed = SelectorParser.ParseSelector(selector);
            return ParseCustomDescription(parsed);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? ParseCustomDescription(ParsedSelector parsed)
    {
        var lastPart = parsed.Parts.Count > 0 ? parsed.Parts[parsed.Parts.Count - 1] : null;
        if (lastPart?.Name == "internal:describe")
        {
            using var description = JsonDocument.Parse((string)lastPart.Body);
            if (description.RootElement.ValueKind == JsonValueKind.String)
            {
                return description.RootElement.GetString();
            }
        }
        return null;
    }
}
