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
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

// Port of packages/isomorphic/selectorParser.ts.
// .NET: only what the client calls: parseSelector() for Locator.Description, and
// kAnyFrameSelector. cssParser.ts is not ported, see ParseSelector(). InvalidSelectorError
// is a PlaywrightException: nothing here tells the two apart.

internal class NestedSelectorBody
{
    public required ParsedSelector Parsed { get; set; }

    public double? Distance { get; set; }
}

internal class ParsedSelectorPart
{
    public required string Name { get; set; }

    // string | NestedSelectorBody
    public required object Body { get; set; }

    public required string Source { get; set; }
}

internal class ParsedSelector
{
    public required List<ParsedSelectorPart> Parts { get; set; }

    public int? Capture { get; set; }
}

internal static class SelectorParser
{
    private static readonly HashSet<string> _nestedSelectorNames = new() { "internal:has", "internal:has-not", "internal:and", "internal:or", "internal:chain", "left-of", "right-of", "above", "below", "near" };
    private static readonly HashSet<string> _nestedSelectorNamesWithDistance = new() { "left-of", "right-of", "above", "below", "near" };

    private static readonly Regex _engineNameRegex = new("^[a-zA-Z_0-9\\-+:*]+\\z", RegexOptions.Compiled);
    private static readonly Regex _xpathRegex = new("^\\(*//", RegexOptions.Compiled);
    private static readonly Regex _textSelectorRegex = new("^\\s*text\\s*=(.*)\\z", RegexOptions.Compiled);

    internal static ParsedSelector ParseSelector(string selector)
    {
        var parsedStrings = ParseSelectorString(selector);
        var parts = new List<ParsedSelectorPart>();
        foreach (var part in parsedStrings.Parts)
        {
            if (part.Name == "css" || part.Name == "css:light")
            {
                if (part.Name == "css:light")
                {
                    part.Body = ":light(" + part.Body + ")";
                }
                // .NET: no parseCSS(). The body of a css part is its source, and the driver is the
                // one that finds an invalid css selector.
                parts.Add(new()
                {
                    Name = "css",
                    Body = part.Body,
                    Source = part.Body,
                });
                continue;
            }
            if (_nestedSelectorNames.Contains(part.Name))
            {
                string innerSelector;
                double? distance = null;
                try
                {
                    using var unescaped = JsonDocument.Parse("[" + part.Body + "]");
                    var root = unescaped.RootElement;
                    if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 1 || root.GetArrayLength() > 2 || root[0].ValueKind != JsonValueKind.String)
                    {
                        throw new PlaywrightException($"Malformed selector: {part.Name}=" + part.Body);
                    }
                    innerSelector = root[0].GetString()!;
                    if (root.GetArrayLength() == 2)
                    {
                        if (root[1].ValueKind != JsonValueKind.Number || !_nestedSelectorNamesWithDistance.Contains(part.Name))
                        {
                            throw new PlaywrightException($"Malformed selector: {part.Name}=" + part.Body);
                        }
                        distance = root[1].GetDouble();
                    }
                }
                catch (Exception)
                {
                    throw new PlaywrightException($"Malformed selector: {part.Name}=" + part.Body);
                }
                var nestedBody = new NestedSelectorBody { Parsed = ParseSelector(innerSelector), Distance = distance };
                var nested = new ParsedSelectorPart { Name = part.Name, Source = part.Body, Body = nestedBody };
                var lastFrame = nestedBody.Parsed.Parts.FindLast(p => p.Name == "internal:control" && Equals(p.Body, "enter-frame"));
                int lastFrameIndex = lastFrame != null ? nestedBody.Parsed.Parts.IndexOf(lastFrame) : -1;
                // The "any-frame" token applies to the whole selector, so nested selectors must not repeat it.
                var outerParts = parts.Count > 0 && parts[0].Name == "internal:control" && Equals(parts[0].Body, "any-frame") ? parts.Skip(1).ToList() : parts;
                // Allow nested selectors to start with the same frame selector.
                if (lastFrameIndex != -1 && SelectorPartsEqual(nestedBody.Parsed.Parts.Take(lastFrameIndex + 1).ToList(), outerParts.Take(lastFrameIndex + 1).ToList()))
                {
                    nestedBody.Parsed.Parts.RemoveRange(0, lastFrameIndex + 1);
                    if (nestedBody.Parsed.Capture != null)
                    {
                        if (nestedBody.Parsed.Capture <= lastFrameIndex)
                        {
                            throw new PlaywrightException("Can not capture the selector before diving into the frame. Only use * after the last frame has been selected");
                        }
                        // The capture refers to a part index, so it shifts along with the removed prefix.
                        nestedBody.Parsed.Capture -= lastFrameIndex + 1;
                    }
                }
                parts.Add(nested);
                continue;
            }
            parts.Add(new() { Name = part.Name, Body = part.Body, Source = part.Body });
        }
        if (_nestedSelectorNames.Contains(parts[0].Name))
        {
            throw new PlaywrightException($"\"{parts[0].Name}\" selector cannot be first");
        }
        return new()
        {
            Capture = parsedStrings.Capture,
            Parts = parts,
        };
    }

    // Matches in any frame of the subtree, instead of the frame itself. Only allowed as the first token.
    internal const string AnyFrameSelector = "internal:control=any-frame";

    private static bool SelectorPartsEqual(List<ParsedSelectorPart> list1, List<ParsedSelectorPart> list2)
    {
        return StringifySelector(new() { Parts = list1 }) == StringifySelector(new() { Parts = list2 });
    }

    internal static string StringifySelector(ParsedSelector selector, bool forceEngineName = false)
    {
        return string.Join(" >> ", selector.Parts.Select((p, i) =>
        {
            bool includeEngine = true;
            if (!forceEngineName && i != selector.Capture)
            {
                if (p.Name == "css")
                {
                    includeEngine = false;
                }
                else if (p.Name == "xpath" && (p.Source.StartsWith("//", StringComparison.Ordinal) || p.Source.StartsWith("..", StringComparison.Ordinal)))
                {
                    includeEngine = false;
                }
            }
            string prefix = includeEngine ? p.Name + "=" : string.Empty;
            return $"{(i == selector.Capture ? "*" : string.Empty)}{prefix}{p.Source}";
        }));
    }

    private static ParsedSelectorStrings ParseSelectorString(string selector)
    {
        int index = 0;
        char? quote = null;
        int start = 0;
        var result = new ParsedSelectorStrings();
        void Append()
        {
            string part = selector.Substring(start, index - start).Trim();
            int eqIndex = part.IndexOf('=');
            string name;
            string body;
            if (eqIndex != -1 && _engineNameRegex.IsMatch(part.Substring(0, eqIndex).Trim()))
            {
                name = part.Substring(0, eqIndex).Trim();
                body = part.Substring(eqIndex + 1);
            }
            else if (part.Length > 1 && part[0] == '"' && part[part.Length - 1] == '"')
            {
                name = "text";
                body = part;
            }
            else if (part.Length > 1 && part[0] == '\'' && part[part.Length - 1] == '\'')
            {
                name = "text";
                body = part;
            }
            else if (_xpathRegex.IsMatch(part) || part.StartsWith("..", StringComparison.Ordinal))
            {
                // If selector starts with '//' or '//' prefixed with multiple opening
                // parenthesis, consider xpath. @see https://github.com/microsoft/playwright/issues/817
                // If selector starts with '..', consider xpath as well.
                name = "xpath";
                body = part;
            }
            else
            {
                name = "css";
                body = part;
            }
            bool capture = false;
            if (name[0] == '*')
            {
                capture = true;
                name = name.Substring(1);
            }
            result.Parts.Add(new() { Name = name, Body = body });
            if (capture)
            {
                if (result.Capture != null)
                {
                    throw new PlaywrightException("Only one of the selectors can capture using * modifier");
                }
                result.Capture = result.Parts.Count - 1;
            }
        }

        if (!selector.Contains(">>"))
        {
            index = selector.Length;
            Append();
            return result;
        }

        bool ShouldIgnoreTextSelectorQuote()
        {
            string prefix = selector.Substring(start, index - start);
            var match = _textSelectorRegex.Match(prefix);
            // Must be a text selector with some text before the quote.
            return match.Success && match.Groups[1].Value.Length > 0;
        }

        while (index < selector.Length)
        {
            char c = selector[index];
            if (c == '\\' && index + 1 < selector.Length)
            {
                index += 2;
            }
            else if (c == quote)
            {
                quote = null;
                index++;
            }
            else if (quote == null && (c == '"' || c == '\'' || c == '`') && !ShouldIgnoreTextSelectorQuote())
            {
                quote = c;
                index++;
            }
            else if (quote == null && c == '>' && index + 1 < selector.Length && selector[index + 1] == '>')
            {
                Append();
                index += 2;
                start = index;
            }
            else
            {
                index++;
            }
        }
        Append();
        return result;
    }

    private class ParsedSelectorStringsPart
    {
        public required string Name { get; set; }

        public required string Body { get; set; }
    }

    private class ParsedSelectorStrings
    {
        public List<ParsedSelectorStringsPart> Parts { get; } = new();

        public int? Capture { get; set; }
    }
}
