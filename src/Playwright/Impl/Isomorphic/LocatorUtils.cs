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
using System.Linq;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

// Port of packages/isomorphic/locatorUtils.ts.
// .NET: "string | RegExp" is two overloads, or two properties of ByRoleOptions, and
// "options?: { exact?: boolean }" is the parameter "exact".

internal class ByRoleOptions
{
    // .NET: no 'mixed', the options of the API have a bool.
    public bool? Checked { get; set; }

    public string? DescriptionString { get; set; }

    public Regex? DescriptionRegex { get; set; }

    public bool? Disabled { get; set; }

    public bool? Exact { get; set; }

    public bool? Expanded { get; set; }

    public bool? IncludeHidden { get; set; }

    public int? Level { get; set; }

    public string? NameString { get; set; }

    public Regex? NameRegex { get; set; }

    public bool? Pressed { get; set; }

    public bool? Selected { get; set; }
}

internal static class LocatorUtils
{
    private static string GetByAttributeTextSelector(string attrName, string text, bool? exact = null)
    {
        return $"internal:attr=[{attrName}={StringUtils.EscapeForAttributeSelector(text, exact ?? false)}]";
    }

    private static string GetByAttributeTextSelector(string attrName, Regex text, bool? exact = null)
    {
        return $"internal:attr=[{attrName}={StringUtils.EscapeForAttributeSelector(text, exact ?? false)}]";
    }

    internal static string EncodeTestIdAttributeName(string testIdAttributeName)
    {
        return testIdAttributeName.IndexOf(',') != -1 ? StringUtils.JsonStringify(testIdAttributeName) : testIdAttributeName;
    }

    internal static string GetByTestIdSelector(string testIdAttributeName, string testId)
    {
        return $"internal:testid=[{EncodeTestIdAttributeName(testIdAttributeName)}={StringUtils.EscapeForAttributeSelector(testId, true)}]";
    }

    internal static string GetByTestIdSelector(string testIdAttributeName, Regex testId)
    {
        return $"internal:testid=[{EncodeTestIdAttributeName(testIdAttributeName)}={StringUtils.EscapeForAttributeSelector(testId, true)}]";
    }

    internal static string GetByLabelSelector(string text, bool? exact = null)
    {
        return "internal:label=" + StringUtils.EscapeForTextSelector(text, exact == true);
    }

    internal static string GetByLabelSelector(Regex text, bool? exact = null)
    {
        return "internal:label=" + StringUtils.EscapeForTextSelector(text, exact == true);
    }

    internal static string GetByAltTextSelector(string text, bool? exact = null)
    {
        return GetByAttributeTextSelector("alt", text, exact);
    }

    internal static string GetByAltTextSelector(Regex text, bool? exact = null)
    {
        return GetByAttributeTextSelector("alt", text, exact);
    }

    internal static string GetByTitleSelector(string text, bool? exact = null)
    {
        return GetByAttributeTextSelector("title", text, exact);
    }

    internal static string GetByTitleSelector(Regex text, bool? exact = null)
    {
        return GetByAttributeTextSelector("title", text, exact);
    }

    internal static string GetByPlaceholderSelector(string text, bool? exact = null)
    {
        return GetByAttributeTextSelector("placeholder", text, exact);
    }

    internal static string GetByPlaceholderSelector(Regex text, bool? exact = null)
    {
        return GetByAttributeTextSelector("placeholder", text, exact);
    }

    internal static string GetByTextSelector(string text, bool? exact = null)
    {
        return "internal:text=" + StringUtils.EscapeForTextSelector(text, exact == true);
    }

    internal static string GetByTextSelector(Regex text, bool? exact = null)
    {
        return "internal:text=" + StringUtils.EscapeForTextSelector(text, exact == true);
    }

    internal static string GetByRoleSelector(AriaRole role, ByRoleOptions? options = null)
    {
        options ??= new();
        var props = new List<string[]>();
        if (options.Checked != null)
        {
            props.Add(new[] { "checked", options.Checked.Value.ToJsString() });
        }
        if (options.Disabled != null)
        {
            props.Add(new[] { "disabled", options.Disabled.Value.ToJsString() });
        }
        if (options.Selected != null)
        {
            props.Add(new[] { "selected", options.Selected.Value.ToJsString() });
        }
        if (options.Expanded != null)
        {
            props.Add(new[] { "expanded", options.Expanded.Value.ToJsString() });
        }
        if (options.IncludeHidden != null)
        {
            props.Add(new[] { "include-hidden", options.IncludeHidden.Value.ToJsString() });
        }
        if (options.Level != null)
        {
            props.Add(new[] { "level", options.Level.Value.ToJsString() });
        }
        if (options.NameString != null)
        {
            props.Add(new[] { "name", StringUtils.EscapeForAttributeSelector(options.NameString, options.Exact == true) });
        }
        else if (options.NameRegex != null)
        {
            props.Add(new[] { "name", StringUtils.EscapeForAttributeSelector(options.NameRegex, options.Exact == true) });
        }
        if (options.DescriptionString != null)
        {
            props.Add(new[] { "description", StringUtils.EscapeForAttributeSelector(options.DescriptionString, options.Exact == true) });
        }
        else if (options.DescriptionRegex != null)
        {
            props.Add(new[] { "description", StringUtils.EscapeForAttributeSelector(options.DescriptionRegex, options.Exact == true) });
        }
        if (options.Pressed != null)
        {
            props.Add(new[] { "pressed", options.Pressed.Value.ToJsString() });
        }
        return $"internal:role={role.ToValueString()}{string.Concat(props.Select(p => $"[{p[0]}={p[1]}]"))}";
    }
}
