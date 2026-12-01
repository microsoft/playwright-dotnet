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
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

// The functions of "utils" that the matchers call: packages/playwright/src/matchers/expectLibrary.ts
// has them from jest-matcher-utils, which prints a value with pretty-format.
// .NET: pretty-format is not ported. A scalar is printed as it prints one, and an array and an
// object on one line, without its limits and without its sorting of the keys.
// .NET: a message has no colors, so EXPECTED_COLOR(), RECEIVED_COLOR(), INVERTED_COLOR() and
// DIM_COLOR() are left out, here and in the matchers.
internal static class MatcherUtils
{
    private const int MaxDepth = 10;

    // .NET: the value is printed as the JavaScript value that the page gets for it, so that an
    // anonymous object, a dictionary and a value from the page all print as an object: it goes
    // through the serializer first. See "Values that cross to the page" in docs/porting.md.
    internal static string Stringify(object? @object)
    {
        var argument = JSHandle.SerializeArgument(@object);
        var handles = argument.Handles.Select(handle => (object?)handle._object).ToList();
        return Print(Serializers.ParseSerializedValue(argument.Value, handles), 0);
    }

    private static string Print(object? val, int depth)
    {
        switch (val)
        {
            // .NET: no undefined.
            case null:
                return "null";
            case bool boolean:
                return boolean.ToJsString();
            case double number:
                return number.ToJsString();
            case BigInteger bigInteger:
                return bigInteger.ToString(CultureInfo.InvariantCulture) + "n";
            case string @string:
                return "\"" + @string.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            case DateTime date:
                return date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            case Exception error:
                // .NET: an error from the page has its name in the data of the exception.
                return $"[{error.Data["name"] as string ?? error.GetType().Name}: {error.Message}]";
            case Regex regExp:
                var (source, flags) = regExp.GetSourceAndFlags();
                return $"/{source}/{flags}";
            // An item of a typed array.
            case IFormattable formattable:
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            // The depth also ends a value that has itself inside.
            case IList when depth >= MaxDepth:
                return "[Array]";
            case IList list:
                return "[" + string.Join(", ", list.Cast<object?>().Select(item => Print(item, depth + 1))) + "]";
            case IDictionary<string, object?> when depth >= MaxDepth:
                return "[Object]";
            case IDictionary<string, object?> @object:
                return "{" + string.Join(", ", @object.Select(property => $"{Print(property.Key, depth)}: {Print(property.Value, depth + 1)}")) + "}";
            // A handle or a Uri.
            default:
                return val.ToString() ?? string.Empty;
        }
    }

    internal static string PrintReceived(object? @object)
    {
        return Stringify(@object);
    }

    internal static string PrintExpected(object? value)
    {
        return Stringify(value);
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

    // .NET: no diff is printed, so there is no "expand" and no isLineDiffable(). The result is
    // always the two lines "Expected: ..." and "Received: ...", which are a tuple, because a
    // string with line breaks is printed with them.
    internal static (string ExpectedLine, string ReceivedLine) PrintDiffOrStringify(object? expected, object? received, string expectedLabel, string receivedLabel)
    {
        var printLabel = GetLabelPrinter(expectedLabel, receivedLabel);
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
