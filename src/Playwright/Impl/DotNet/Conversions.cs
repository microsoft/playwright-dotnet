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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

/// <summary>
/// The conversions between the types of the .NET API and the types of the protocol that
/// upstream does not need: JavaScript has one type for a number and a string for an enum.
/// See "The shape of the API" in docs/porting.md.
/// </summary>
internal static class Conversions
{
    private static readonly ConcurrentDictionary<Type, (Dictionary<object, string> Names, Dictionary<string, object> Values)> _enums = new();
    private static readonly Regex _leadingInlineOptions = new(@"^\(\?([a-zA-Z]*)(?:-([a-zA-Z]*))?\)", RegexOptions.Compiled);

    /// <summary>
    /// A <c>float</c> of the API as the <c>double</c> of the protocol. It goes through its
    /// text, so that the driver gets <c>0.1</c> for <c>0.1f</c> and not <c>0.10000000149011612</c>.
    /// </summary>
    internal static double ToDouble(this float value)
        => double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    internal static double? ToDouble(this float? value) => value?.ToDouble();

    /// <summary>
    /// A number as JavaScript prints it in a string: <c>30000</c>, <c>0.5</c>. Use it for a
    /// number in a message, <c>`Timeout ${timeout}ms exceeded`</c> upstream.
    /// </summary>
    internal static string ToJsString(this double value)
    {
        if (double.IsNaN(value))
        {
            return "NaN";
        }
        if (double.IsInfinity(value))
        {
            return value > 0 ? "Infinity" : "-Infinity";
        }
        if (value == 0)
        {
            return "0";
        }
        if (Math.Abs(value) < 1e21 && Math.Floor(value) == value)
        {
            return value.ToString("F0", CultureInfo.InvariantCulture);
        }
        // "1E-07" is "1e-7" in JavaScript.
        string text = value.ToString("R", CultureInfo.InvariantCulture);
        int exponent = text.IndexOf('E');
        if (exponent == -1)
        {
            return text;
        }
        string sign = text[exponent + 1] == '-' ? "-" : "+";
        return text.Substring(0, exponent) + "e" + sign + text.Substring(exponent + 2).TrimStart('0');
    }

    internal static string ToJsString(this float value) => value.ToDouble().ToJsString();

    internal static string ToJsString(this int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A boolean as JavaScript prints it in a string: <c>true</c>, not <c>True</c>.
    /// </summary>
    internal static string ToJsString(this bool value) => value ? "true" : "false";

    /// <summary>
    /// An enum of the API as the string of the protocol, the value of its <c>[EnumMember]</c>.
    /// </summary>
    internal static string ToValueString<TEnum>(this TEnum value)
        where TEnum : struct, Enum
        => EnumNames(typeof(TEnum)).Names.TryGetValue(value, out string? name) ? name : value.ToString();

    internal static string? ToValueString<TEnum>(this TEnum? value)
        where TEnum : struct, Enum
        => value?.ToValueString();

    /// <summary>
    /// The string of the protocol as an enum of the API.
    /// </summary>
    internal static TEnum ToEnum<TEnum>(this string value)
        where TEnum : struct, Enum
    {
        if (EnumNames(typeof(TEnum)).Values.TryGetValue(value, out object? result))
        {
            return (TEnum)result;
        }
        throw new PlaywrightException($"Unexpected value \"{value}\" of {typeof(TEnum).Name}");
    }

    /// <summary>
    /// <c>regex.source</c> and <c>regex.flags</c> upstream. The pattern goes as it is written:
    /// the driver runs it as a JavaScript regular expression. Only <c>i</c>, <c>s</c> and
    /// <c>m</c> exist as options. A group of inline options at the start of the pattern,
    /// <c>(?i)</c> or <c>(?i-m)</c>, which JavaScript does not have, becomes flags too.
    /// </summary>
    internal static (string Source, string Flags) GetSourceAndFlags(this Regex regex)
    {
        var options = regex.Options;
        // Options that do not change what the pattern matches.
        var unsupported = options & ~(RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Multiline | RegexOptions.Compiled | RegexOptions.CultureInvariant);
        if (unsupported != RegexOptions.None)
        {
            throw new ArgumentException("Unsupported RegularExpression flags", nameof(regex));
        }

        string source = regex.ToString();
        var inline = _leadingInlineOptions.Match(source);
        if (inline.Success)
        {
            options = ApplyInlineOptions(options, inline.Groups[1].Value, true, regex);
            options = ApplyInlineOptions(options, inline.Groups[2].Value, false, regex);
            source = source.Substring(inline.Length);
        }

        source = EscapeRegExpSource(source);

        string flags = string.Empty;
        if (options.HasFlag(RegexOptions.IgnoreCase))
        {
            flags += "i";
        }
        if (options.HasFlag(RegexOptions.Singleline))
        {
            flags += "s";
        }
        if (options.HasFlag(RegexOptions.Multiline))
        {
            flags += "m";
        }
        return (source, flags);
    }

    // What "regex.source" does to the pattern in JavaScript: a "/" outside of a class and a
    // line terminator are escaped, so that "/source/flags" can be read back, and an empty
    // pattern is "(?:)".
    private static string EscapeRegExpSource(string source)
    {
        if (source.Length == 0)
        {
            return "(?:)";
        }
        if (source.IndexOfAny(new[] { '/', '\n', '\r', '\u2028', '\u2029' }) == -1)
        {
            return source;
        }
        var result = new System.Text.StringBuilder();
        bool inClass = false;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '\\' && i + 1 < source.Length)
            {
                result.Append(c).Append(source[++i]);
                continue;
            }
            if (c == '[')
            {
                inClass = true;
            }
            else if (c == ']')
            {
                inClass = false;
            }
            switch (c)
            {
                case '/' when !inClass:
                    result.Append("\\/");
                    break;
                case '\n':
                    result.Append("\\n");
                    break;
                case '\r':
                    result.Append("\\r");
                    break;
                case '\u2028':
                    result.Append("\\u2028");
                    break;
                case '\u2029':
                    result.Append("\\u2029");
                    break;
                default:
                    result.Append(c);
                    break;
            }
        }
        return result.ToString();
    }

    private static RegexOptions ApplyInlineOptions(RegexOptions options, string letters, bool enable, Regex regex)
    {
        foreach (char letter in letters)
        {
            var option = letter switch
            {
                'i' => RegexOptions.IgnoreCase,
                's' => RegexOptions.Singleline,
                'm' => RegexOptions.Multiline,
                _ => throw new ArgumentException("Unsupported RegularExpression flags", nameof(regex)),
            };
            options = enable ? options | option : options & ~option;
        }
        return options;
    }

    private static (Dictionary<object, string> Names, Dictionary<string, object> Values) EnumNames(Type type)
        => _enums.GetOrAdd(type, static type =>
        {
            var toString = new Dictionary<object, string>();
            var fromString = new Dictionary<string, object>();
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                object value = field.GetValue(null)!;
                string name = field.GetCustomAttribute<EnumMemberAttribute>()?.Value ?? field.Name;
                toString[value] = name;
                fromString[name] = value;
            }
            return (toString, fromString);
        });
}
