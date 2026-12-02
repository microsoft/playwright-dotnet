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
using System.Text.Json;

namespace Microsoft.Playwright.Protocol;

// The types are in one file, as in validatorPrimitives.ts.

/// <summary>
/// Checks a value against the scheme of its protocol type and converts it. On the way to
/// the wire <paramref name="arg"/> is a protocol object (a generated class) and the result
/// is what JSON serializes: dictionaries, lists, strings, numbers and booleans. On the way
/// back <paramref name="arg"/> is a <see cref="JsonElement"/> and the result is the
/// protocol object.
/// </summary>
internal delegate object? Validator(object? arg, string path, ValidatorContext context);

/// <summary>
/// Converts a channel to its guid, and back. <paramref name="names"/> are the types that
/// the scheme allows, null for any, "*" upstream.
/// </summary>
internal delegate object? ChannelValidator(string[]? names, object? arg, string path, ValidatorContext context);

/// <summary>
/// The port of packages/protocol/src/validatorPrimitives.ts. Generated/Validator.cs fills
/// <see cref="Scheme"/>, as validator.ts does upstream.
/// <para>
/// JavaScript has one shape for a value on both sides of the wire, and C# has two, so
/// every primitive takes either: the C# value, or the <see cref="JsonElement"/> of a
/// message that was received. C# has no "undefined": null stands for it, and a JSON null
/// is a <see cref="JsonElement"/> of <see cref="JsonValueKind.Null"/>.
/// </para>
/// </summary>
internal static partial class ValidatorPrimitives
{
    public static readonly Dictionary<string, Validator> Scheme = new();

    public static readonly Validator TFloat = (arg, path, context) =>
    {
        if (arg is JsonElement { ValueKind: JsonValueKind.Number } element)
        {
            return element.GetDouble();
        }
        if (IsNumber(arg))
        {
            double number = Convert.ToDouble(arg, CultureInfo.InvariantCulture);
            // .NET: JSON has no NaN and no Infinity. JSON.stringify() writes null, which the
            // server does not take for a float, and the JSON writer of .NET throws.
            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                throw new ValidationException($"{path}: expected float, got {(double.IsNaN(number) ? "NaN" : number > 0 ? "Infinity" : "-Infinity")}");
            }
            return number;
        }
        throw new ValidationException($"{path}: expected float, got {TypeOf(arg)}");
    };

    public static readonly Validator TInt = (arg, path, context) =>
    {
        if (arg is JsonElement { ValueKind: JsonValueKind.Number } element)
        {
            if (element.TryGetInt32(out int result))
            {
                return result;
            }
            double number = element.GetDouble();
            ThrowIfNotInteger(number, path);
            // An integer of the protocol is an int in C#, which holds less than a JavaScript number does.
            if (number < int.MinValue || number > int.MaxValue)
            {
                throw new ValidationException($"{path}: expected 32-bit integer, got {FormatNumber(number)}");
            }
            return (int)number;
        }
        if (arg is float or double or decimal)
        {
            ThrowIfNotInteger(Convert.ToDouble(arg, CultureInfo.InvariantCulture), path);
            return arg;
        }
        if (IsNumber(arg))
        {
            return arg;
        }
        throw new ValidationException($"{path}: expected integer, got {TypeOf(arg)}");
    };

    public static readonly Validator TBoolean = (arg, path, context) =>
    {
        if (arg is JsonElement { ValueKind: JsonValueKind.True or JsonValueKind.False } element)
        {
            return element.GetBoolean();
        }
        if (arg is bool)
        {
            return arg;
        }
        throw new ValidationException($"{path}: expected boolean, got {TypeOf(arg)}");
    };

    public static readonly Validator TString = (arg, path, context) =>
    {
        if (arg is JsonElement { ValueKind: JsonValueKind.String } element)
        {
            return element.GetString();
        }
        if (arg is string)
        {
            return arg;
        }
        throw new ValidationException($"{path}: expected string, got {TypeOf(arg)}");
    };

    public static readonly Validator TBinary = (arg, path, context) =>
    {
        if (context.Binary == "fromBase64")
        {
            if (arg is JsonElement { ValueKind: JsonValueKind.String } element)
            {
                return element.GetBytesFromBase64();
            }
            if (arg is string base64)
            {
                return Convert.FromBase64String(base64);
            }
            throw new ValidationException($"{path}: expected base64-encoded buffer, got {TypeOf(arg)}");
        }
        if (context.Binary == "toBase64")
        {
            if (arg is not byte[] buffer)
            {
                throw new ValidationException($"{path}: expected Buffer, got {TypeOf(arg)}");
            }
            return Convert.ToBase64String(buffer);
        }
        if (context.Binary == "buffer")
        {
            if (arg is not byte[])
            {
                throw new ValidationException($"{path}: expected Buffer, got {TypeOf(arg)}");
            }
            return arg;
        }
        throw new ValidationException($"Unsupported binary behavior \"{context.Binary}\"");
    };

    public static readonly Validator TUndefined = (arg, path, context) =>
    {
        if (IsUndefined(arg))
        {
            return null;
        }
        throw new ValidationException($"{path}: expected undefined, got {TypeOf(arg)}");
    };

    public static readonly Validator TAny = (arg, path, context) => arg;

    static ValidatorPrimitives() => InitializeScheme();

    public static Validator FindValidator(string type, string method, string kind)
    {
        var validator = MaybeFindValidator(type, method, kind);
        if (validator == null)
        {
            throw new ValidationException($"Unknown scheme for {kind}: {type}.{method}");
        }
        return validator;
    }

    // kind: 'Initializer' | 'Event' | 'Params' | 'Result' | 'ErrorDetails'
    public static Validator? MaybeFindValidator(string type, string method, string kind)
    {
        string schemeName = type + (kind == "Initializer" ? string.Empty : char.ToUpperInvariant(method[0]) + method.Substring(1)) + kind;
        return Scheme.TryGetValue(schemeName, out var validator) ? validator : null;
    }

    public static Validator CreateMetadataValidator() => TOptional(Scheme["Metadata"]);

    public static Validator CreateWaitInfoValidator() => Scheme["WaitInfo"];

    public static Validator TOptional(Validator v)
    {
        return (arg, path, context) =>
        {
            if (IsUndefined(arg))
            {
                return null;
            }
            return v(arg, path, context);
        };
    }

    /// <summary>
    /// An array is a <see cref="List{T}"/> in a protocol object, and any list on the way to the wire.
    /// </summary>
    public static Validator TArray<T>(Validator v)
    {
        return (arg, path, context) =>
        {
            int index = 0;
            if (arg is JsonElement { ValueKind: JsonValueKind.Array } element)
            {
                var result = new List<T>(element.GetArrayLength());
                foreach (var x in element.EnumerateArray())
                {
                    result.Add((T)v(x, ItemPath(path, index++), context)!);
                }
                return result;
            }
            if (arg is not IList list)
            {
                throw new ValidationException($"{path}: expected array, got {TypeOf(arg)}");
            }
            var wire = new List<object?>(list.Count);
            foreach (object? x in list)
            {
                wire.Add(v(x, ItemPath(path, index++), context));
            }
            return wire;
        };
    }

    /// <summary>
    /// An object without a class: a dictionary on both sides of the wire.
    /// </summary>
    public static Validator TObject((string Key, Validator Validator)[] required, (string Key, Validator Validator)[]? optional = null) => TObject<IProtocolObject>(null, required, optional);

    /// <summary>
    /// An object with a class. On the way to the wire any protocol object passes, whatever its
    /// class, and so does a dictionary: as upstream, only the properties are checked.
    /// </summary>
    public static Validator TObject<T>(Func<FromWire, T>? create, (string Key, Validator Validator)[] required, (string Key, Validator Validator)[]? optional = null)
        where T : IProtocolObject
    {
        optional ??= [];
        return (arg, path, context) =>
        {
            if (arg is JsonElement { ValueKind: JsonValueKind.Null })
            {
                throw new ValidationException($"{path}: expected object, got null");
            }
            if (arg is JsonElement { ValueKind: JsonValueKind.Object } element)
            {
                IProtocolObject? result = create == null ? null : create(default);
                var dictionary = result == null ? new Dictionary<string, object?>() : null;
                foreach (var (key, v) in required)
                {
                    object? value = v(element.TryGetProperty(key, out var property) ? property : null, PropertyPath(path, key), context);
                    if (value == null)
                    {
                        continue;
                    }
                    if (result != null)
                    {
                        result[key] = value;
                    }
                    else
                    {
                        dictionary![key] = value;
                    }
                }
                foreach (var (key, v) in optional)
                {
                    if (!element.TryGetProperty(key, out var fieldValue))
                    {
                        continue;
                    }
                    object? value = v(fieldValue, PropertyPath(path, key), context);
                    if (value == null)
                    {
                        continue;
                    }
                    if (result != null)
                    {
                        result[key] = value;
                    }
                    else
                    {
                        dictionary![key] = value;
                    }
                }
                return (object?)result ?? dictionary;
            }

            var protocolObject = arg as IProtocolObject;
            var argDictionary = arg as IReadOnlyDictionary<string, object?>;
            if (protocolObject == null && argDictionary == null)
            {
                throw new ValidationException($"{path}: expected object, got {TypeOf(arg)}");
            }
            var wire = new Dictionary<string, object?>();
            foreach (var (key, v) in required)
            {
                object? property = protocolObject != null ? protocolObject[key] : (argDictionary!.TryGetValue(key, out object? found) ? found : null);
                object? value = v(property, PropertyPath(path, key), context);
                if (value != null)
                {
                    wire[key] = value;
                }
            }
            foreach (var (key, v) in optional)
            {
                object? fieldValue = protocolObject != null ? protocolObject[key] : (argDictionary!.TryGetValue(key, out object? found) ? found : null);
                if (IsUndefined(fieldValue))
                {
                    continue;
                }
                object? value = v(fieldValue, PropertyPath(path, key), context);
                if (value != null)
                {
                    wire[key] = value;
                }
            }
            if (argDictionary != null && context.IsUnderTest())
            {
                foreach (var entry in argDictionary)
                {
                    if (entry.Key.StartsWith("__testHook", StringComparison.Ordinal))
                    {
                        wire[entry.Key] = entry.Value;
                    }
                }
            }
            return wire;
        };
    }

    public static Validator TEnum(string[] e)
    {
        return (arg, path, context) =>
        {
            string? value = arg switch
            {
                string s => s,
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                _ => null,
            };
            if (value == null || Array.IndexOf(e, value) == -1)
            {
                throw new ValidationException($"{path}: expected one of ({string.Join("|", e)})");
            }
            return value;
        };
    }

    public static Validator TChannel(string[] names)
    {
        return (arg, path, context) => context.TChannelImpl(names, arg, path, context);
    }

    public static Validator TChannel(string names)
    {
        if (names != "*")
        {
            throw new ArgumentException("Pass \"*\" or the names of the channels", nameof(names));
        }
        return (arg, path, context) => context.TChannelImpl(null, arg, path, context);
    }

    public static Validator TType(string name)
    {
        return (arg, path, context) =>
        {
            if (!Scheme.TryGetValue(name, out var v))
            {
                throw new ValidationException(path + ": unknown type \"" + name + "\"");
            }
            return v(arg, path, context);
        };
    }

    private static bool IsUndefined(object? arg) => arg is null or JsonElement { ValueKind: JsonValueKind.Undefined };

    private static bool IsNumber(object? arg) => arg is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;

    private static void ThrowIfNotInteger(double number, string path)
    {
        if (double.IsNaN(number) || double.IsInfinity(number) || Math.Floor(number) != number)
        {
            throw new ValidationException($"{path}: expected integer, got float {FormatNumber(number)}");
        }
    }

    private static string FormatNumber(double number) => number.ToString("R", CultureInfo.InvariantCulture);

    private static string PropertyPath(string path, string key) => path.Length > 0 ? path + "." + key : key;

    private static string ItemPath(string path, int index) => path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";

    // What "typeof arg" is upstream, for the messages.
    private static string TypeOf(object? arg)
    {
        if (arg is JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.Undefined => "undefined",
                JsonValueKind.String => "string",
                JsonValueKind.Number => "number",
                JsonValueKind.True or JsonValueKind.False => "boolean",
                _ => "object",
            };
        }
        return arg switch
        {
            null => "undefined",
            string => "string",
            bool => "boolean",
            _ => IsNumber(arg) ? "number" : "object",
        };
    }
}

internal class ValidationException : PlaywrightException
{
    public ValidationException()
    {
    }

    public ValidationException(string message) : base(message)
    {
    }

    public ValidationException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

internal class ValidatorContext
{
    public required ChannelValidator TChannelImpl { get; set; }

    // 'toBase64' | 'fromBase64' | 'buffer'
    public required string Binary { get; set; }

    public required Func<bool> IsUnderTest { get; set; }
}
