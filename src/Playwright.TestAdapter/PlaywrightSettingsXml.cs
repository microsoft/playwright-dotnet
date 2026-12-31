/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.Json;
using System.Xml;

namespace Microsoft.Playwright.TestAdapter;

public class PlaywrightSettingsXml
{
    public PlaywrightSettingsXml()
    {
    }

    public PlaywrightSettingsXml(XmlReader reader)
    {
        // Go to the Playwright root element, past any whitespace or declaration before it.
        // The loop below then reads its children.
        reader.MoveToContent();
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }
            switch (reader.Name)
            {
                case "BrowserName":
                    BrowserName = ReadText(reader) ?? BrowserName;
                    break;
                case "LaunchOptions":
                    LaunchOptions = (BrowserTypeLaunchOptions)ParseXmlIntoClass(typeof(BrowserTypeLaunchOptions), reader);
                    break;
                case "ContextOptions":
                    ContextOptions = (BrowserNewContextOptions)ParseXmlIntoClass(typeof(BrowserNewContextOptions), reader);
                    break;
                case "ExpectTimeout":
                    if (ReadText(reader) is { } expectTimeout)
                    {
                        ExpectTimeout = float.Parse(expectTimeout, CultureInfo.InvariantCulture);
                    }
                    break;
                case "ActionTimeout":
                    if (ReadText(reader) is { } actionTimeout)
                    {
                        ActionTimeout = float.Parse(actionTimeout, CultureInfo.InvariantCulture);
                    }
                    break;
                case "NavigationTimeout":
                    if (ReadText(reader) is { } navigationTimeout)
                    {
                        NavigationTimeout = float.Parse(navigationTimeout, CultureInfo.InvariantCulture);
                    }
                    break;
                case "MaxBrowsersPerWorker":
                    if (ReadText(reader) is { } maxBrowsersPerWorker)
                    {
                        MaxBrowsersPerWorker = int.Parse(maxBrowsersPerWorker, CultureInfo.InvariantCulture);
                    }
                    break;
                case "TestIdAttribute":
                    TestIdAttribute = ReadText(reader) ?? TestIdAttribute;
                    break;
                default:
                    Console.WriteLine($"Playwright RunSettings Parsing Error: Playwright>{reader.Name} is not implemented");
                    SkipElement(reader);
                    break;
            }
        }
    }

    // Moves to the end tag of the element that the reader is on, past everything inside it, so
    // that the children of an element that is not supported are not read as settings.
    private static void SkipElement(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }
        var depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }
        }
    }

    // The text of the element that the reader is on, or null when it has none (<X/>, <X></X>).
    // An empty element has no end tag, so reading past it would skip the next setting.
    private static string? ReadText(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return null;
        }
        reader.Read();
        return reader.NodeType == XmlNodeType.Text ? reader.Value : null;
    }

    private static object ParseXmlIntoClass(Type classType, XmlReader reader)
    {
        var endTag = reader.Name;
        var options = Activator.CreateInstance(classType);
        if (reader.IsEmptyElement)
        {
            return options;
        }
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Name == endTag)
            {
                break;
            }
            if (reader.NodeType == XmlNodeType.Element)
            {
                var key = reader.Name;
                var property = classType.GetProperty(key);
                if (property == null)
                {
                    Console.WriteLine($"Playwright RunSettings Parsing Error: Playwright>{endTag}>{key} is not supported");
                    SkipElement(reader);
                    continue;
                }
                var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                var isArrayLike = type.IsArray || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>));
                if (type.IsPrimitive || type.IsEnum || type == typeof(string) || isArrayLike)
                {
                    if (ReadText(reader) is { } value)
                    {
                        ApplyParameter(key, value, options);
                    }
                }
                else
                {
                    property.SetValue(options, ParseXmlIntoClass(type, reader));
                }
            }
        }
        return options;
    }

    private static void ApplyParameter(string key, string value, object options)
    {
        var property = options.GetType().GetProperty(key);
        if (property == null)
        {
            return;
        }
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        switch (type)
        {
            case Type t when t == typeof(string):
                property.SetValue(options, value);
                break;
            case Type t when t == typeof(bool):
                property.SetValue(options, bool.Parse(value));
                break;
            case Type t when t == typeof(float):
                property.SetValue(options, float.Parse(value, CultureInfo.InvariantCulture));
                break;
            case Type t when t?.IsEnum == true:
                {
                    // The value as the docs spell it ("no-preference"), or the C# name in any case ("NoPreference").
                    var enumValue = Enum.GetNames(t).Where(name =>
                    {
                        var field = t.GetField(name);
                        return field.GetCustomAttribute<EnumMemberAttribute>()?.Value == value;
                    }).FirstOrDefault() ?? Enum.GetNames(t).FirstOrDefault(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase));
                    if (enumValue == null)
                    {
                        throw new ArgumentException($"Invalid value '{value}' for enum {t.Name}");
                    }
                    property.SetValue(options, Enum.Parse(t, enumValue));
                }
                break;
            // special case for IEnumerable<KeyValuePair<X, Y>> which we need to convert into a Dictionary<X, Y>
            case Type t when t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>) && t.GetGenericArguments()[0].IsGenericType && t.GetGenericArguments()[0].GetGenericTypeDefinition() == typeof(KeyValuePair<,>):
                {
                    var dictKvGenericTypes = t.GetGenericArguments()[0].GetGenericArguments();
                    var dictType = typeof(Dictionary<,>).MakeGenericType(dictKvGenericTypes[0], dictKvGenericTypes[1]);
                    property.SetValue(options, ParseAsJson(value, dictType));
                }
                break;
            default:
                {
                    property.SetValue(options, ParseAsJson(value, type));
                    break;
                }
        }
    }

    private static object ParseAsJson(string value, Type type)
    {
        // JSON as it is keeps the apostrophes in its strings. The shorthand with single quotes,
        // ['--a'], is not JSON: its quotes are swapped, as before.
        try
        {
            return JsonSerializer.Deserialize(value, type)!;
        }
        catch (JsonException)
        {
            return JsonSerializer.Deserialize(value.Replace('\'', '"'), type)!;
        }
    }

    public BrowserTypeLaunchOptions? LaunchOptions { get; set; }
    public BrowserNewContextOptions? ContextOptions { get; set; }
    public string? BrowserName { get; set; }

    [Obsolete("Not read from the run settings. Use LaunchOptions.Headless instead.")]
    public bool? Headless { get; set; }

    public float? ExpectTimeout { get; set; }
    public float? ActionTimeout { get; set; }
    public float? NavigationTimeout { get; set; }
    public string? TestIdAttribute { get; set; }
    public int? MaxBrowsersPerWorker { get; set; }
}

