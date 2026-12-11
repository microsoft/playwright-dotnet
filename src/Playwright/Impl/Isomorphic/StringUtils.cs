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

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/isomorphic/stringUtils.ts.</summary>
// .NET: only the functions that the client and the matchers call.
internal static class StringUtils
{
    // NOTE: this function should not be used to escape any selectors.
    internal static string EscapeWithQuotes(string text, char @char = '\'')
    {
        string stringified = JsonStringify(text);
        string escapedText = stringified.Substring(1, stringified.Length - 2).Replace("\\\"", "\"");
        if (@char == '\'')
        {
            return @char + escapedText.Replace("'", "\\'") + @char;
        }
        if (@char == '"')
        {
            return @char + escapedText.Replace("\"", "\\\"") + @char;
        }
        if (@char == '`')
        {
            return @char + escapedText.Replace("`", "\\`") + @char;
        }
        throw new PlaywrightException("Invalid escape char");
    }

    private static string EscapeRegexForSelector(Regex re)
    {
        // .NET: "String(re)". A Regex has no "u" and no "v" flag, so the branch for the unicode
        // mode, which does not escape, has no port.
        var (source, flags) = re.GetSourceAndFlags();
        string text = $"/{source}/{flags}";
        // TODO: rework RE usages in internal selectors away from literal representation to json, e.g. {source,flags}.
        // Even number of backslashes followed by the quote -> insert a backslash.
        return Regex.Replace(text, "(^|[^\\\\])(\\\\\\\\)*([\"'`])", "$1$2\\$3").Replace(">>", "\\>\\>");
    }

    internal static string EscapeForTextSelector(string text, bool exact)
    {
        return $"{JsonStringify(text)}{(exact ? "s" : "i")}";
    }

    internal static string EscapeForTextSelector(Regex text, bool exact)
    {
        return EscapeRegexForSelector(text);
    }

    internal static string EscapeForAttributeSelector(string value, bool exact)
    {
        // TODO: this should actually be
        //   cssEscape(value).replace(/\\ /g, ' ')
        // However, our attribute selectors do not conform to CSS parsing spec,
        // so we escape them differently.
        return $"\"{value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"{(exact ? "s" : "i")}";
    }

    internal static string EscapeForAttributeSelector(Regex value, bool exact)
    {
        return EscapeRegexForSelector(value);
    }

    internal static string TrimString(string input, int cap, string suffix = "")
    {
        if (input.Length <= cap)
        {
            return input;
        }
        var chars = ToCodePoints(input);
        if (chars.Count > cap)
        {
            return string.Concat(chars.Take(cap - suffix.Length)) + suffix;
        }
        return string.Concat(chars);
    }

    // .NET: "[...input]", the code points of the string.
    internal static List<string> ToCodePoints(string input)
    {
        var chars = new List<string>();
        for (int i = 0; i < input.Length; ++i)
        {
            if (char.IsHighSurrogate(input[i]) && i + 1 < input.Length && char.IsLowSurrogate(input[i + 1]))
            {
                chars.Add(input.Substring(i, 2));
                ++i;
            }
            else
            {
                chars.Add(input[i].ToString());
            }
        }
        return chars;
    }

    internal static string TrimStringWithEllipsis(string input, int cap)
    {
        return TrimString(input, cap, "…");
    }

    // .NET: "JSON.stringify(text)" of a string. System.Text.Json escapes more characters than
    // JavaScript does, and a selector has to be the text that upstream makes.
    internal static string JsonStringify(string text)
    {
        var result = new StringBuilder("\"");
        for (int i = 0; i < text.Length; ++i)
        {
            char c = text[i];
            switch (c)
            {
                case '"':
                    result.Append("\\\"");
                    break;
                case '\\':
                    result.Append("\\\\");
                    break;
                case '\b':
                    result.Append("\\b");
                    break;
                case '\f':
                    result.Append("\\f");
                    break;
                case '\n':
                    result.Append("\\n");
                    break;
                case '\r':
                    result.Append("\\r");
                    break;
                case '\t':
                    result.Append("\\t");
                    break;
                default:
                    bool isPaired = (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) ||
                        (char.IsLowSurrogate(c) && i > 0 && char.IsHighSurrogate(text[i - 1]));
                    if (c < 0x20 || (char.IsSurrogate(c) && !isPaired))
                    {
                        result.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        result.Append(c);
                    }
                    break;
            }
        }
        result.Append('"');
        return result.ToString();
    }
}
