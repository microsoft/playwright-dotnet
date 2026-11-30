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
using System.ComponentModel;
using System.Dynamic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/protocol/src/serializers.ts.</summary>
// .NET: upstream walks a JavaScript value and makes one. Both ends are .NET here, see
// "Values that cross to the page" in docs/porting.md: SerializeValue() takes any .NET value,
// and ParseSerializedValue() makes an ExpandoObject, object[], double, string, bool, DateTime,
// Uri, BigInteger, Regex, an exception or an array of numbers, which ValueConverter turns
// into the type that the caller asked for.
internal static class Serializers
{
    internal static object? ParseSerializedValue(channels.SerializedValue value, IList<object?>? handles)
    {
        return InnerParseSerializedValue(value, handles, new Dictionary<int, object>(), new List<object>());
    }

    private static object? InnerParseSerializedValue(channels.SerializedValue value, IList<object?>? handles, Dictionary<int, object> refs, List<object> accessChain)
    {
        if (value.Ref != null)
        {
            return refs.TryGetValue(value.Ref.Value, out object? @ref) ? @ref : null;
        }
        if (value.N != null)
        {
            return value.N.Value;
        }
        if (value.S != null)
        {
            return value.S;
        }
        if (value.B != null)
        {
            return value.B.Value;
        }
        if (value.V != null)
        {
            if (value.V == "undefined")
            {
                // .NET: no undefined.
                return null;
            }
            if (value.V == "null")
            {
                return null;
            }
            if (value.V == "NaN")
            {
                return double.NaN;
            }
            if (value.V == "Infinity")
            {
                return double.PositiveInfinity;
            }
            if (value.V == "-Infinity")
            {
                return double.NegativeInfinity;
            }
            if (value.V == "-0")
            {
                return -0d;
            }
        }
        if (value.D != null)
        {
            // .NET: a Date has years that a DateTime does not have.
            if (!DateTime.TryParse(value.D, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date))
            {
                throw new PlaywrightException($"Cannot convert the date {value.D} to a DateTime");
            }
            return date;
        }
        if (value.U != null)
        {
            return new Uri(value.U);
        }
        if (value.Bi != null)
        {
            return BigInteger.Parse(value.Bi, CultureInfo.InvariantCulture);
        }
        if (value.E != null)
        {
            // .NET: an exception has one text. It is the stack of the error, which starts with
            // its name and its message, or "name: message" for an error without a stack, as the
            // argument of the PageError event. The three parts are in the data of the exception.
            var error = new PlaywrightException(!string.IsNullOrEmpty(value.E.S) ? value.E.S : $"{value.E.N}: {value.E.M}");
            error.Data["name"] = value.E.N;
            error.Data["message"] = value.E.M;
            error.Data["stack"] = value.E.S;
            return error;
        }
        if (value.R != null)
        {
            return new Regex(value.R.P, ParseRegexFlags(value.R.F));
        }
        if (value.Ta != null)
        {
            return ParseTypedArray(value.Ta.K, value.Ta.B);
        }

        if (value.A != null)
        {
            // .NET: an array has its size from the start, so that an item can refer to it.
            object?[] result = new object?[value.A.Count];
            refs[value.Id ?? 0] = result;
            for (int i = 0; i < value.A.Count; i++)
            {
                result[i] = InnerParseSerializedValue(value.A[i], handles, refs, new List<object>(accessChain) { i });
            }
            return result;
        }
        if (value.O != null)
        {
            IDictionary<string, object?> result = new ExpandoObject();
            refs[value.Id ?? 0] = result;
            foreach (var entry in value.O)
            {
                result[entry.K] = InnerParseSerializedValue(entry.V, handles, refs, new List<object>(accessChain) { entry.K });
            }
            return result;
        }
        if (value.H != null)
        {
            if (handles == null)
            {
                throw new PlaywrightException("Unexpected handle");
            }
            return handles[value.H.Value];
        }
        if (value.Fn != null)
        {
            // .NET: a function is never a value here.
            return null;
        }
        throw new PlaywrightException($"Attempting to deserialize unexpected value{AccessChainToDisplayString(accessChain)}: {value}");
    }

    private sealed class VisitorInfo
    {
        // .NET: a Map that has objects as its keys compares them by reference upstream.
        public Dictionary<object, int> Visited { get; } = new(ReferenceEqualityComparer.Instance);

        public int LastId { get; set; }
    }

    // .NET: handleSerializer returns the value of a handle, or null where upstream returns
    // { fallThrough: value }: the value is always the same one.
    internal static channels.SerializedValue SerializeValue(object? value, Func<object?, channels.SerializedValue?> handleSerializer)
    {
        return InnerSerializeValue(value, handleSerializer, new VisitorInfo(), new List<object>());
    }

    // .NET: the tests of the type of the value are the ones of .NET, in an order that matters:
    // a string is an IEnumerable, and so is a dictionary.
    private static channels.SerializedValue InnerSerializeValue(object? value, Func<object?, channels.SerializedValue?> handleSerializer, VisitorInfo visitorInfo, List<object> accessChain)
    {
        var handle = handleSerializer(value);
        if (handle != null)
        {
            return handle;
        }

        if (value is null)
        {
            // .NET: no undefined.
            return new() { V = "null" };
        }
        if (value is JsonElement jsonElement)
        {
            return InnerSerializeValue(JsonElementToValue(jsonElement), handleSerializer, visitorInfo, accessChain);
        }
        if (value is float or double)
        {
            double d = value is float f ? f.ToDouble() : (double)value;
            if (double.IsNaN(d))
            {
                return new() { V = "NaN" };
            }
            if (double.IsPositiveInfinity(d))
            {
                return new() { V = "Infinity" };
            }
            if (double.IsNegativeInfinity(d))
            {
                return new() { V = "-Infinity" };
            }
            if (d == 0 && BitConverter.DoubleToInt64Bits(d) != 0)
            {
                return new() { V = "-0" };
            }
            return new() { N = d };
        }
        if (value is bool b)
        {
            return new() { B = b };
        }
        if (value is Enum)
        {
            return new() { N = Convert.ToDouble(Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType()), CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) };
        }
        if (value is sbyte or byte or short or ushort or int or uint or long or ulong or decimal)
        {
            return new() { N = Convert.ToDouble(value, CultureInfo.InvariantCulture) };
        }
        if (value is string s)
        {
            return new() { S = s };
        }
        if (value is char c)
        {
            return new() { S = c.ToString() };
        }
        if (value is Guid guid)
        {
            return new() { S = guid.ToString() };
        }
        if (value is BigInteger bigInteger)
        {
            return new() { Bi = bigInteger.ToString(CultureInfo.InvariantCulture) };
        }
        if (value is Exception exception)
        {
            // .NET: an error that came from the page has its parts in the data, see ParseSerializedValue().
            if (exception.Data["name"] is string name && exception.Data["message"] is string message)
            {
                return new() { E = new() { N = name, M = message, S = exception.Data["stack"] as string ?? string.Empty } };
            }
            return new() { E = new() { N = exception.GetType().Name, M = exception.Message, S = exception.StackTrace ?? string.Empty } };
        }
        if (value is DateTime dateTime)
        {
            return new() { D = dateTime.ToString("o", CultureInfo.InvariantCulture) };
        }
        if (value is DateTimeOffset dateTimeOffset)
        {
            return new() { D = dateTimeOffset.UtcDateTime.ToString("o", CultureInfo.InvariantCulture) };
        }
        if (value is Uri uri)
        {
            return new() { U = uri.ToString() };
        }
        if (value is Regex regex)
        {
            var (source, flags) = regex.GetSourceAndFlags();
            return new() { R = new() { P = source, F = flags } };
        }

        // .NET: no typed arrays, an array of numbers is an array.

        if (visitorInfo.Visited.TryGetValue(value, out int id))
        {
            return new() { Ref = id };
        }

        if (value is IDictionary<string, object?> || (value is IDictionary anyDictionary && IsStringKeyed(anyDictionary)))
        {
            var o = new List<channels.SerializedValueO>();
            int objectId = ++visitorInfo.LastId;
            visitorInfo.Visited[value] = objectId;
            foreach (var (name, item) in DictionaryEntries(value))
            {
                o.Add(new() { K = name, V = InnerSerializeValue(item, handleSerializer, visitorInfo, new List<object>(accessChain) { name }) });
            }
            return new() { O = o, Id = objectId };
        }
        if (value is IEnumerable enumerable)
        {
            var a = new List<channels.SerializedValue>();
            int arrayId = ++visitorInfo.LastId;
            visitorInfo.Visited[value] = arrayId;
            int i = 0;
            foreach (object? item in enumerable)
            {
                a.Add(InnerSerializeValue(item, handleSerializer, visitorInfo, new List<object>(accessChain) { i++ }));
            }
            return new() { A = a, Id = arrayId };
        }
        // .NET: an object of the API that is not a handle is not a value either.
        if (value is Delegate or ChannelOwner)
        {
            // Likely only functions can reach here.
            throw new PlaywrightException($"Attempting to serialize unexpected value{AccessChainToDisplayString(accessChain)}: {value}");
        }
        {
            // .NET: any other object is the object of its public properties, which is how an
            // anonymous object works.
            var o = new List<channels.SerializedValueO>();
            int objectId = ++visitorInfo.LastId;
            visitorInfo.Visited[value] = objectId;
            foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(value))
            {
                o.Add(new() { K = property.Name, V = InnerSerializeValue(property.GetValue(value), handleSerializer, visitorInfo, new List<object>(accessChain) { property.Name }) });
            }
            return new() { O = o, Id = objectId };
        }
    }

    private static string AccessChainToDisplayString(List<object> accessChain)
    {
        string chainString = string.Concat(accessChain.Select((accessor, i) =>
        {
            if (accessor is string name)
            {
                return i > 0 ? $".{name}" : name;
            }
            return $"[{accessor}]";
        }));

        return chainString.Length > 0 ? $" at position \"{chainString}\"" : string.Empty;
    }

    private static bool IsStringKeyed(IDictionary dictionary)
    {
        var arguments = dictionary.GetType().GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>))
            ?.GetGenericArguments();
        // A dictionary of another type is an object when it has keys and all of them are strings.
        return arguments?[0] == typeof(string) || (dictionary.Count > 0 && dictionary.Keys.Cast<object>().All(key => key is string));
    }

    private static IEnumerable<(string Name, object? Value)> DictionaryEntries(object dictionary)
    {
        if (dictionary is IDictionary<string, object?> typed)
        {
            return typed.Select(entry => (entry.Key, entry.Value)).ToList();
        }
        var result = new List<(string Name, object? Value)>();
        foreach (DictionaryEntry entry in (IDictionary)dictionary)
        {
            result.Add(((string)entry.Key, entry.Value));
        }
        return result;
    }

    // .NET: a JsonElement that a caller passes, for example the result of another evaluate.
    private static object? JsonElementToValue(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Number:
                return element.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.Array:
                return element.EnumerateArray().Select(JsonElementToValue).ToArray();
            case JsonValueKind.Object:
                var result = new Dictionary<string, object?>();
                foreach (var property in element.EnumerateObject())
                {
                    result[property.Name] = JsonElementToValue(property.Value);
                }
                return result;
            default:
                return null;
        }
    }

    private static RegexOptions ParseRegexFlags(string flags)
    {
        var options = RegexOptions.None;
        if (flags.Contains("i"))
        {
            options |= RegexOptions.IgnoreCase;
        }
        if (flags.Contains("m"))
        {
            options |= RegexOptions.Multiline;
        }
        if (flags.Contains("s"))
        {
            options |= RegexOptions.Singleline;
        }
        return options;
    }

    // .NET: a typed array is an array of the numbers of its kind.
    private static object ParseTypedArray(string kind, byte[] buffer)
    {
        Array Make<T>(int size)
            where T : struct
        {
            var result = new T[buffer.Length / size];
            Buffer.BlockCopy(buffer, 0, result, 0, result.Length * size);
            return result;
        }
        return kind switch
        {
            "i8" => Make<sbyte>(1),
            "ui8" or "ui8c" => Make<byte>(1),
            "i16" => Make<short>(2),
            "ui16" => Make<ushort>(2),
            "i32" => Make<int>(4),
            "ui32" => Make<uint>(4),
            "f32" => Make<float>(4),
            "f64" => Make<double>(8),
            "bi64" => Make<long>(8),
            "bui64" => Make<ulong>(8),
            _ => throw new PlaywrightException($"Unknown typed array kind \"{kind}\""),
        };
    }

    private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
    {
        internal static readonly ReferenceEqualityComparer Instance = new();

        bool IEqualityComparer<object>.Equals(object? x, object? y) => ReferenceEquals(x, y);

        int IEqualityComparer<object>.GetHashCode(object obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }
}
