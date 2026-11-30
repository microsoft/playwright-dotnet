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
using System.Dynamic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

/// <summary>
/// Converts a value that came from the page to the type that the caller asked for, the type
/// argument of <c>EvaluateAsync&lt;T&gt;</c>. It has no upstream counterpart: JavaScript
/// returns the value as it is. See "Values that cross to the page" in docs/porting.md.
/// <para>
/// The value is what <see cref="Serializers.ParseSerializedValue"/> makes: an
/// <see cref="ExpandoObject"/>, <c>object[]</c>, <c>double</c>, <c>string</c>, <c>bool</c>,
/// <see cref="DateTime"/>, <see cref="Uri"/>, <see cref="BigInteger"/>, <see cref="Regex"/>,
/// an exception, an array of numbers for a typed array, or null.
/// </para>
/// </summary>
internal static class ValueConverter
{
    private static readonly JsonSerializerOptions _jsonOptions = CreateJsonOptions();

    internal static T ToExpectedType<T>(object? value) => (T)ToExpectedType(value, typeof(T))!;

    internal static object? ToExpectedType(object? value, Type type) => ToExpectedType(value, type, new());

    // An object of the page that holds itself is converted once per type: "converted" has the
    // result, which is there before its properties are filled.
    private static object? ToExpectedType(object? value, Type type, Dictionary<(object Value, Type Type), object> converted)
    {
        if (type == typeof(JsonElement?))
        {
            return value == null ? null : ToJsonElement(value);
        }
        if (type == typeof(JsonElement))
        {
            return ToJsonElement(value);
        }
        var underlying = Nullable.GetUnderlyingType(type);
        if (value == null)
        {
            return type.IsValueType && underlying == null ? Activator.CreateInstance(type) : null;
        }
        type = underlying ?? type;
        if (type == typeof(object))
        {
            return value;
        }
        if (value is IDictionary<string, object?> expando)
        {
            return type.IsInstanceOfType(value) ? value : ToObject(expando, type, converted);
        }
        if (value is Array array)
        {
            return type.IsInstanceOfType(value) ? value : ToCollection(array, type, converted);
        }
        if (type.IsInstanceOfType(value))
        {
            return value;
        }
        try
        {
            return ToScalar(value, type);
        }
        catch (Exception e) when (e is InvalidCastException or FormatException or OverflowException or ArgumentException)
        {
            throw Mismatch(value, type, e);
        }
    }

    /// <summary>
    /// The text of a value in a message: a string as it is, anything else as JSON.
    /// </summary>
    internal static string ToDisplayString(object? value)
    {
        return value switch
        {
            null => "null",
            string s => s,
            double d => d.ToJsString(),
            bool b => b.ToJsString(),
            Exception e => e.Message,
            _ => ToJsonElement(value).GetRawText(),
        };
    }

    /// <summary>
    /// The value as a <see cref="JsonElement"/>, with the reference handling of System.Text.Json:
    /// an object has an <c>$id</c>, and a second reference to it is a <c>$ref</c>.
    /// </summary>
    internal static JsonElement ToJsonElement(object? value)
    {
        // System.Text.Json writes no "$id" for an array, so it never comes to the end of an
        // array that holds itself. It writes one for a list, as an object with "$values".
        if (HasArrayCycle(value))
        {
            value = ArraysToLists(value, new());
        }
        // The element is not backed by a document that somebody disposes.
        return JsonSerializer.Deserialize<JsonElement>(JsonSerializer.SerializeToUtf8Bytes(value, _jsonOptions), _jsonOptions);
    }

    // An object is written once, so only a cycle of arrays alone has no end.
    private static bool HasArrayCycle(object? value)
    {
        var arrays = new List<object?[]>();
        CollectArrays(value, new(), arrays);
        // false: the array is on the path, true: it is done.
        var states = new Dictionary<object, bool>();
        bool Visit(object?[] array)
        {
            if (states.TryGetValue(array, out bool done))
            {
                return !done;
            }
            states[array] = false;
            if (array.Any(item => item is object?[] inner && Visit(inner)))
            {
                return true;
            }
            states[array] = true;
            return false;
        }
        return arrays.Any(Visit);
    }

    private static void CollectArrays(object? value, HashSet<object> seen, List<object?[]> arrays)
    {
        if (value is object?[] array && seen.Add(array))
        {
            arrays.Add(array);
            foreach (object? item in array)
            {
                CollectArrays(item, seen, arrays);
            }
        }
        else if (value is ExpandoObject expando && seen.Add(expando))
        {
            foreach (var entry in expando)
            {
                CollectArrays(entry.Value, seen, arrays);
            }
        }
    }

    private static object? ArraysToLists(object? value, Dictionary<object, object> copies)
    {
        if (value is object?[] or ExpandoObject && copies.TryGetValue(value, out object? copy))
        {
            return copy;
        }
        if (value is object?[] array)
        {
            var list = new List<object?>(array.Length);
            copies[array] = list;
            list.AddRange(array.Select(item => ArraysToLists(item, copies)));
            return list;
        }
        if (value is ExpandoObject expando)
        {
            IDictionary<string, object?> result = new ExpandoObject();
            copies[expando] = result;
            foreach (var entry in expando)
            {
                result[entry.Key] = ArraysToLists(entry.Value, copies);
            }
            return result;
        }
        return value;
    }

    private static object? ToScalar(object value, Type type)
    {
        if (type.IsEnum)
        {
            if (value is string name)
            {
                foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    string memberName = field.GetCustomAttribute<System.Runtime.Serialization.EnumMemberAttribute>()?.Value ?? field.Name;
                    if (memberName == name || string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return field.GetValue(null);
                    }
                }
                throw new InvalidCastException();
            }
            return Enum.ToObject(type, Convert.ToInt64(ToNumber(value), CultureInfo.InvariantCulture));
        }
        if (type == typeof(string))
        {
            return value switch
            {
                double d => d.ToJsString(),
                bool b => b.ToJsString(),
                DateTime dateTime => dateTime.ToString("o", CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString(),
            };
        }
        if (type == typeof(BigInteger))
        {
            return value is string s ? BigInteger.Parse(s, CultureInfo.InvariantCulture) : new BigInteger(ToNumber(value));
        }
        if (type == typeof(Guid) && value is string guid)
        {
            return Guid.Parse(guid);
        }
        if (type == typeof(Uri) && value is string uri)
        {
            return new Uri(uri, UriKind.RelativeOrAbsolute);
        }
        if (type == typeof(DateTime) && value is string dateTimeString)
        {
            return DateTime.Parse(dateTimeString, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        }
        if (type == typeof(DateTimeOffset) && value is DateTime dateTimeValue)
        {
            return new DateTimeOffset(dateTimeValue);
        }
        if (type == typeof(char) && value is string { Length: 1 } character)
        {
            return character[0];
        }
        if (value is BigInteger bigInteger)
        {
            // A bigint keeps its digits in an integer and in a decimal.
            value = Type.GetTypeCode(type) switch
            {
                TypeCode.SByte or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 => (long)bigInteger,
                TypeCode.Byte or TypeCode.UInt16 or TypeCode.UInt32 or TypeCode.UInt64 => (ulong)bigInteger,
                TypeCode.Decimal => (decimal)bigInteger,
                _ => (double)bigInteger,
            };
        }
        if (typeof(IConvertible).IsAssignableFrom(type) && value is IConvertible)
        {
            // A number is a double until the type argument says otherwise.
            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }
        throw new InvalidCastException();
    }

    private static double ToNumber(object value)
        => value is BigInteger bigInteger ? (double)bigInteger : Convert.ToDouble(value, CultureInfo.InvariantCulture);

    private static object ToCollection(Array array, Type type, Dictionary<(object Value, Type Type), object> converted)
    {
        if (converted.TryGetValue((array, type), out object? existing))
        {
            return existing;
        }
        if (type.IsArray)
        {
            var elementType = type.GetElementType()!;
            var result = Array.CreateInstance(elementType, array.Length);
            converted[(array, type)] = result;
            for (int i = 0; i < array.Length; i++)
            {
                result.SetValue(ToExpectedType(array.GetValue(i), elementType, converted), i);
            }
            return result;
        }
        var itemType = type.GetInterfaces().Concat(new[] { type })
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];
        if (itemType == null)
        {
            if (type.IsAssignableFrom(typeof(object[])))
            {
                return array.Cast<object?>().ToArray();
            }
            throw Mismatch(array, type, null);
        }
        var listType = typeof(List<>).MakeGenericType(itemType);
        var list = (IList)Activator.CreateInstance(listType)!;
        if (type.IsAssignableFrom(listType))
        {
            converted[(array, type)] = list;
        }
        foreach (object? item in array)
        {
            list.Add(ToExpectedType(item, itemType, converted));
        }
        if (type.IsAssignableFrom(listType))
        {
            return list;
        }
        // Another collection: one with a constructor that takes the items, or with Add().
        try
        {
            var constructor = type.GetConstructor(new[] { typeof(IEnumerable<>).MakeGenericType(itemType) });
            if (constructor != null)
            {
                return constructor.Invoke(new object[] { list });
            }
            object collection = Activator.CreateInstance(type)!;
            var add = type.GetMethod("Add", new[] { itemType }) ?? throw new MissingMethodException(type.FullName, "Add");
            foreach (object? item in list)
            {
                add.Invoke(collection, new[] { item });
            }
            return collection;
        }
        catch (Exception e) when (e is MissingMethodException or MemberAccessException or TargetInvocationException)
        {
            throw Mismatch(array, type, e);
        }
    }

    private static object ToObject(IDictionary<string, object?> expando, Type type, Dictionary<(object Value, Type Type), object> converted)
    {
        if (converted.TryGetValue((expando, type), out object? existing))
        {
            return existing;
        }
        if (type.IsPrimitive || type.IsEnum || type == typeof(decimal) || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(Guid) || type == typeof(BigInteger))
        {
            throw Mismatch(expando, type, null);
        }
        object result;
        try
        {
            result = Activator.CreateInstance(type)!;
        }
        catch (Exception e) when (e is MissingMethodException or MemberAccessException or TargetInvocationException)
        {
            // A type without a parameterless constructor, an interface or an abstract class.
            throw Mismatch(expando, type, e);
        }
        converted[(expando, type)] = result;

        var dictionaryArguments = type.GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>))
            ?.GetGenericArguments();
        if (dictionaryArguments != null)
        {
            var add = typeof(ICollection<>).MakeGenericType(typeof(KeyValuePair<,>).MakeGenericType(dictionaryArguments)).GetMethod("Add")!;
            var pair = typeof(KeyValuePair<,>).MakeGenericType(dictionaryArguments).GetConstructor(dictionaryArguments)!;
            foreach (var entry in expando)
            {
                add.Invoke(result, new[] { pair.Invoke(new[] { ToExpectedType(entry.Key, dictionaryArguments[0], converted), ToExpectedType(entry.Value, dictionaryArguments[1], converted) }) });
            }
            return result;
        }

        // Properties and public fields, matched without regard to case.
        foreach (var entry in expando)
        {
            var property = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(p => p.CanWrite && p.GetIndexParameters().Length == 0 && string.Equals(p.Name, entry.Key, StringComparison.OrdinalIgnoreCase));
            if (property != null)
            {
                property.SetValue(result, ToExpectedType(entry.Value, property.PropertyType, converted));
                continue;
            }
            var field = type.GetFields(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(f => !f.IsInitOnly && string.Equals(f.Name, entry.Key, StringComparison.OrdinalIgnoreCase));
            field?.SetValue(result, ToExpectedType(entry.Value, field.FieldType, converted));
        }
        return result;
    }

    private static PlaywrightException Mismatch(object value, Type type, Exception? cause)
    {
        string message = $"Return type mismatch. Expecting {type}, got {(value is IDictionary<string, object?> ? "Object" : value.GetType().ToString())}";
        return cause == null ? new PlaywrightException(message) : new PlaywrightException(message, cause);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            ReferenceHandler = ReferenceHandler.Preserve,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            MaxDepth = 1000,
        };
        options.Converters.Add(new ByteArrayConverter());
        options.Converters.Add(new BigIntegerConverter());
        options.Converters.Add(new RegexConverter());
        options.Converters.Add(new ExceptionConverter());
        return options;
    }

    // A typed array of bytes is an array of numbers, as the other typed arrays, and not base64.
    private sealed class ByteArrayConverter : JsonConverter<byte[]>
    {
        public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (byte item in value)
            {
                writer.WriteNumberValue(item);
            }
            writer.WriteEndArray();
        }
    }

    private sealed class BigIntegerConverter : JsonConverter<BigInteger>
    {
        public override BigInteger Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, BigInteger value, JsonSerializerOptions options)
            => writer.WriteRawValue(value.ToString(CultureInfo.InvariantCulture));
    }

    private sealed class RegexConverter : JsonConverter<Regex>
    {
        public override Regex Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, Regex value, JsonSerializerOptions options)
        {
            var (source, flags) = value.GetSourceAndFlags();
            writer.WriteStartObject();
            writer.WriteString("source", source);
            writer.WriteString("flags", flags);
            writer.WriteEndObject();
        }
    }

    private sealed class ExceptionConverter : JsonConverter<Exception>
    {
        public override bool CanConvert(Type typeToConvert) => typeof(Exception).IsAssignableFrom(typeToConvert);

        public override Exception Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, Exception value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("name", value.Data["name"] as string ?? value.GetType().Name);
            writer.WriteString("message", value.Data["message"] as string ?? value.Message);
            writer.WriteString("stack", value.Data["stack"] as string ?? value.StackTrace);
            writer.WriteEndObject();
        }
    }
}
