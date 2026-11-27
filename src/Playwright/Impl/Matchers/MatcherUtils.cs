/*
 * Copyright (c) Meta Platforms, Inc. and affiliates. All Rights Reserved.
 * Modifications copyright (c) Microsoft Corporation.
 *
 * This source code is licensed under the MIT license found here
 * https://github.com/jestjs/jest/blob/v30.2.0/LICENSE
 */

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

// Port of the functions of "utils" that the matchers call: packages/playwright/src/matchers/expectLibrary.ts
// has them from jest-matcher-utils, which prints a value with pretty-format.
// .NET: a message has no colors, so EXPECTED_COLOR(), RECEIVED_COLOR(), INVERTED_COLOR() and
// DIM_COLOR() are left out, here and in the matchers.
internal static class MatcherUtils
{
    private const string SpaceSymbol = "·"; // middle dot

    private static readonly Regex _quoteOrBackslash = new("\"|\\\\");
    private static readonly Regex _trailingSpaces = new("\\s+$", RegexOptions.Multiline);
    private static readonly Regex _multiline = new("\\n");

    // .NET: format(val, { maxDepth, maxWidth, min: true }) of pretty-format. The value is
    // printed as the JavaScript value that the page gets for it, so that an anonymous object,
    // a dictionary and a value from the page all print as an object: it goes through the
    // serializer first. See "Values that cross to the page" in docs/porting.md.
    private static string Format(object? val, int maxDepth, int maxWidth)
    {
        var argument = JSHandle.SerializeArgument(val);
        var handles = argument.Handles.Select(handle => (object?)handle._object).ToList();
        return Printer(Serializers.ParseSerializedValue(argument.Value, handles), maxDepth, maxWidth, 0, new List<object>());
    }

    private static string Printer(object? val, int maxDepth, int maxWidth, int depth, List<object> refs)
    {
        // printBasicValue()
        if (val is bool boolean)
        {
            return boolean.ToJsString();
        }
        // .NET: no undefined.
        if (val == null)
        {
            return "null";
        }
        if (val is double number)
        {
            return number == 0 && BitConverter.DoubleToInt64Bits(number) != 0 ? "-0" : number.ToJsString();
        }
        if (val is BigInteger bigInteger)
        {
            return bigInteger.ToString(CultureInfo.InvariantCulture) + "n";
        }
        if (val is string @string)
        {
            return "\"" + _quoteOrBackslash.Replace(@string, "\\$&") + "\"";
        }
        if (val is DateTime date)
        {
            return date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }
        if (val is Exception error)
        {
            // .NET: an error from the page has its name in the data of the exception.
            string name = error.Data["name"] as string ?? error.GetType().Name;
            return $"[{name}: {error.Message}]";
        }
        if (val is Regex regExp)
        {
            var (source, flags) = regExp.GetSourceAndFlags();
            return $"/{source}/{flags}";
        }

        // printComplexValue()
        if (refs.Any(@ref => ReferenceEquals(@ref, val)))
        {
            return "[Circular]";
        }
        refs = new List<object>(refs) { val };
        bool hitMaxDepth = ++depth > maxDepth;
        if (val is IList list)
        {
            return hitMaxDepth ? "[Array]" : $"[{PrintListItems(list, maxDepth, maxWidth, depth, refs)}]";
        }
        if (val is IDictionary<string, object?> @object)
        {
            return hitMaxDepth ? "[Object]" : $"{{{PrintObjectProperties(@object, maxDepth, maxWidth, depth, refs)}}}";
        }
        // .NET: a handle or a Uri.
        return val.ToString() ?? string.Empty;
    }

    private static string PrintListItems(IList list, int maxDepth, int maxWidth, int depth, List<object> refs)
    {
        var result = new StringBuilder();
        int length = list.Count;
        for (int i = 0; i < length; i++)
        {
            if (i == maxWidth)
            {
                result.Append('…');
                break;
            }
            result.Append(Printer(list[i], maxDepth, maxWidth, depth, refs));
            if (i < length - 1)
            {
                result.Append(", ");
            }
        }
        return result.ToString();
    }

    private static string PrintObjectProperties(IDictionary<string, object?> val, int maxDepth, int maxWidth, int depth, List<object> refs)
    {
        var result = new StringBuilder();
        var keys = val.Keys.ToList();
        keys.Sort(StringComparer.Ordinal);
        for (int i = 0; i < keys.Count; i++)
        {
            string key = keys[i];
            string name = Printer(key, maxDepth, maxWidth, depth, refs);
            string value = Printer(val[key], maxDepth, maxWidth, depth, refs);
            result.Append(name).Append(": ").Append(value);
            if (i < keys.Count - 1)
            {
                result.Append(", ");
            }
        }
        return result.ToString();
    }

    internal static string Stringify(object? @object, int maxDepth = 10, int maxWidth = 10)
    {
        const int MaxLength = 10_000;
        string result = Format(@object, maxDepth, maxWidth);
        if (result.Length >= MaxLength && maxDepth > 1)
        {
            return Stringify(@object, maxDepth / 2, maxWidth);
        }
        if (result.Length >= MaxLength && maxWidth > 1)
        {
            return Stringify(@object, maxDepth, maxWidth / 2);
        }
        return result;
    }

    // Instead of inverse highlight which now implies a change,
    // replace common spaces with middle dot at the end of any line.
    private static string ReplaceTrailingSpaces(string text)
    {
        return _trailingSpaces.Replace(text, spaces => string.Concat(Enumerable.Repeat(SpaceSymbol, spaces.Length)));
    }

    internal static string PrintReceived(object? @object)
    {
        return ReplaceTrailingSpaces(Stringify(@object));
    }

    internal static string PrintExpected(object? value)
    {
        return ReplaceTrailingSpaces(Stringify(value));
    }

    internal static string PrintWithType(string name, object? value, Func<object?, string> print)
    {
        string type = GetType(value);
        string hasType = type != "null" && type != "undefined" ? $"{name} has type:  {type}\n" : string.Empty;
        string hasValue = $"{name} has value: {print(value)}";
        return hasType + hasValue;
    }

    // .NET: getType() of jest-get-type, for the values that a matcher can get as "expected".
    private static string GetType(object? value)
    {
        return value switch
        {
            null => "null",
            bool => "boolean",
            string => "string",
            Regex => "regexp",
            DateTime => "date",
            IList => "array",
            sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => "number",
            _ => "object",
        };
    }

    private static bool IsLineDiffable(object? expected, object? received)
    {
        string expectedType = GetType(expected);
        string receivedType = GetType(received);

        if (expectedType != receivedType)
        {
            return false;
        }

        if (expectedType is "null" or "boolean" or "number" or "string")
        {
            // Print generic line diff for strings only:
            // * if neither string is empty
            // * if either string has more than one line
            return expected is string expectedString && received is string receivedString &&
                expectedString.Length != 0 && receivedString.Length != 0 &&
                (_multiline.IsMatch(expectedString) || _multiline.IsMatch(receivedString));
        }

        if (expectedType is "date" or "regexp")
        {
            return false;
        }

        if (expected is Exception && received is Exception)
        {
            return false;
        }

        return true;
    }

    // .NET: no diff is printed, so there is no "expand". The result is always the two lines
    // "Expected: ..." and "Received: ...", which are a tuple, because a string with line breaks
    // is printed with them. Where upstream prints a diff, of two strings with several lines,
    // of two arrays or of two objects, the values are printed in full, without the limits and
    // the middle dots of stringify(): a diff would show every difference.
    internal static (string ExpectedLine, string ReceivedLine) PrintDiffOrStringify(object? expected, object? received, string expectedLabel, string receivedLabel)
    {
        var printLabel = GetLabelPrinter(expectedLabel, receivedLabel);

        if (IsLineDiffable(expected, received))
        {
            return (
                printLabel(expectedLabel) + Format(expected, int.MaxValue, int.MaxValue),
                printLabel(receivedLabel) + Format(received, int.MaxValue, int.MaxValue));
        }

        string expectedLine = printLabel(expectedLabel) + PrintExpected(expected);
        string receivedLine =
            printLabel(receivedLabel) +
            (Stringify(expected) == Stringify(received)
                ? "serializes to the same string"
                : PrintReceived(received));

        return (expectedLine, receivedLine);
    }

    internal static Func<string, string> GetLabelPrinter(params string[] strings)
    {
        int maxLength = strings.Aggregate(0, (max, @string) => Math.Max(@string.Length, max));
        return @string => $"{@string}: {new string(' ', maxLength - @string.Length)}";
    }
}
