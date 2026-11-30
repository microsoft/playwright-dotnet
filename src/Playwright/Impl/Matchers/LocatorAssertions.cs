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

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of the matchers of a locator in packages/playwright/src/matchers/matchers.ts.</summary>
// .NET: a matcher is a member of ILocatorAssertions. Its name in a message and in a title is
// the name of the member, "ToBeVisibleAsync", and an argument in a message is C# code,
// "new() { Visible = false }". "string | RegExp | (string | RegExp)[]" is an overload for each
// kind, and the matcher has "expected" as an object: a string, a Regex or a list of either.
internal class LocatorAssertions : AssertionsBase, ILocatorAssertions
{
    private readonly Locator _locator;

    public LocatorAssertions(ILocator locator, bool isNot, string? message = null) : base(isNot, message)
    {
        _locator = (Locator)locator;
    }

    public ILocatorAssertions Not => new LocatorAssertions(_locator, !_info.IsNot, _info.Message);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeAttachedAsync(LocatorAssertionsToBeAttachedOptions? options = default) => CallMatcherAsStepAsync("ToBeAttachedAsync", _info, @this =>
    {
        bool attached = options == null || options.Attached == null || options.Attached.Value;
        string expected = attached ? "attached" : "detached";
        string arg = attached ? string.Empty : "new() { Attached = false }";
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeAttachedAsync", _locator, "Locator", expected, arg, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync(attached ? "to.be.attached" : "to.be.detached", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeCheckedAsync(LocatorAssertionsToBeCheckedOptions? options = default) => CallMatcherAsStepAsync("ToBeCheckedAsync", _info, @this =>
    {
        bool? @checked = options?.Checked;
        bool? indeterminate = options?.Indeterminate;
        // .NET: no undefined. A property that is not set is left out, where upstream sends it
        // as undefined: null is another value for the page.
        var expectedValue = new Dictionary<string, object?>();
        if (@checked != null)
        {
            expectedValue["checked"] = @checked.Value;
        }
        if (indeterminate != null)
        {
            expectedValue["indeterminate"] = indeterminate.Value;
        }
        string expected;
        string arg;
        if (options?.Indeterminate == true)
        {
            expected = "indeterminate";
            arg = "new() { Indeterminate = true }";
        }
        else
        {
            expected = options?.Checked == false ? "unchecked" : "checked";
            arg = options?.Checked == false ? "new() { Checked = false }" : string.Empty;
        }
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeCheckedAsync", _locator, "Locator", expected, arg, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.be.checked", new() { IsNot = isNot, Timeout = timeout, ExpectedValue = expectedValue, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeDisabledAsync(LocatorAssertionsToBeDisabledOptions? options = default) => CallMatcherAsStepAsync("ToBeDisabledAsync", _info, @this =>
    {
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeDisabledAsync", _locator, "Locator", "disabled", string.Empty, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.be.disabled", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeEditableAsync(LocatorAssertionsToBeEditableOptions? options = default) => CallMatcherAsStepAsync("ToBeEditableAsync", _info, @this =>
    {
        bool editable = options == null || options.Editable == null || options.Editable.Value;
        string expected = editable ? "editable" : "readOnly";
        string arg = editable ? string.Empty : "new() { Editable = false }";
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeEditableAsync", _locator, "Locator", expected, arg, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync(editable ? "to.be.editable" : "to.be.readonly", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeEmptyAsync(LocatorAssertionsToBeEmptyOptions? options = default) => CallMatcherAsStepAsync("ToBeEmptyAsync", _info, @this =>
    {
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeEmptyAsync", _locator, "Locator", "empty", string.Empty, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.be.empty", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeEnabledAsync(LocatorAssertionsToBeEnabledOptions? options = default) => CallMatcherAsStepAsync("ToBeEnabledAsync", _info, @this =>
    {
        bool enabled = options == null || options.Enabled == null || options.Enabled.Value;
        string expected = enabled ? "enabled" : "disabled";
        string arg = enabled ? string.Empty : "new() { Enabled = false }";
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeEnabledAsync", _locator, "Locator", expected, arg, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync(enabled ? "to.be.enabled" : "to.be.disabled", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeFocusedAsync(LocatorAssertionsToBeFocusedOptions? options = default) => CallMatcherAsStepAsync("ToBeFocusedAsync", _info, @this =>
    {
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeFocusedAsync", _locator, "Locator", "focused", string.Empty, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.be.focused", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeHiddenAsync(LocatorAssertionsToBeHiddenOptions? options = default) => CallMatcherAsStepAsync("ToBeHiddenAsync", _info, @this =>
    {
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeHiddenAsync", _locator, "Locator", "hidden", string.Empty, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.be.hidden", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeVisibleAsync(LocatorAssertionsToBeVisibleOptions? options = default) => CallMatcherAsStepAsync("ToBeVisibleAsync", _info, @this =>
    {
        bool visible = options == null || options.Visible == null || options.Visible.Value;
        string expected = visible ? "visible" : "hidden";
        string arg = visible ? string.Empty : "new() { Visible = false }";
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeVisibleAsync", _locator, "Locator", expected, arg, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync(visible ? "to.be.visible" : "to.be.hidden", new() { IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeInViewportAsync(LocatorAssertionsToBeInViewportOptions? options = default) => CallMatcherAsStepAsync("ToBeInViewportAsync", _info, @this =>
    {
        return ToBeTruthy.ToBeTruthyAsync(@this, "ToBeInViewportAsync", _locator, "Locator", "in viewport", string.Empty, async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.be.in.viewport", new() { IsNot = isNot, ExpectedNumber = options?.Ratio.ToDouble(), Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToContainTextAsync(string expected, LocatorAssertionsToContainTextOptions? options = default)
        => ToContainTextInternalAsync(expected, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToContainTextAsync(Regex expected, LocatorAssertionsToContainTextOptions? options = default)
        => ToContainTextInternalAsync(expected, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToContainTextAsync(IEnumerable<string> expected, LocatorAssertionsToContainTextOptions? options = default)
        => ToContainTextInternalAsync(expected?.ToList(), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToContainTextAsync(IEnumerable<Regex> expected, LocatorAssertionsToContainTextOptions? options = default)
        => ToContainTextInternalAsync(expected?.ToList(), options);

    private Task ToContainTextInternalAsync(object? expected, LocatorAssertionsToContainTextOptions? options) => CallMatcherAsStepAsync("ToContainTextAsync", _info, @this =>
    {
        if (expected is IList expectedList)
        {
            return ToEqual.ToEqualAsync(@this, "ToContainTextAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(expectedList, new() { MatchSubstring = true, NormalizeWhiteSpace = true, IgnoreCase = options?.IgnoreCase });
                return await _locator.ExpectAsync("to.contain.text.array", new() { ExpectedText = expectedText, IsNot = isNot, UseInnerText = options?.UseInnerText, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble(), Contains = true });
        }
        else
        {
            return ToMatchText.ToMatchTextAsync(@this, "ToContainTextAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { MatchSubstring = true, NormalizeWhiteSpace = true, IgnoreCase = options?.IgnoreCase });
                return await _locator.ExpectAsync("to.have.text", new() { ExpectedText = expectedText, IsNot = isNot, UseInnerText = options?.UseInnerText, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble(), MatchSubstring = true });
        }
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAccessibleDescriptionAsync(string description, LocatorAssertionsToHaveAccessibleDescriptionOptions? options = default)
        => ToHaveAccessibleDescriptionInternalAsync(description, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAccessibleDescriptionAsync(Regex description, LocatorAssertionsToHaveAccessibleDescriptionOptions? options = default)
        => ToHaveAccessibleDescriptionInternalAsync(description, options);

    private Task ToHaveAccessibleDescriptionInternalAsync(object? expected, LocatorAssertionsToHaveAccessibleDescriptionOptions? options) => CallMatcherAsStepAsync("ToHaveAccessibleDescriptionAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveAccessibleDescriptionAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { IgnoreCase = options?.IgnoreCase, NormalizeWhiteSpace = true });
            return await _locator.ExpectAsync("to.have.accessible.description", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAccessibleNameAsync(string name, LocatorAssertionsToHaveAccessibleNameOptions? options = default)
        => ToHaveAccessibleNameInternalAsync(name, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAccessibleNameAsync(Regex name, LocatorAssertionsToHaveAccessibleNameOptions? options = default)
        => ToHaveAccessibleNameInternalAsync(name, options);

    private Task ToHaveAccessibleNameInternalAsync(object? expected, LocatorAssertionsToHaveAccessibleNameOptions? options) => CallMatcherAsStepAsync("ToHaveAccessibleNameAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveAccessibleNameAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { IgnoreCase = options?.IgnoreCase, NormalizeWhiteSpace = true });
            return await _locator.ExpectAsync("to.have.accessible.name", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAccessibleErrorMessageAsync(string errorMessage, LocatorAssertionsToHaveAccessibleErrorMessageOptions? options = default)
        => ToHaveAccessibleErrorMessageInternalAsync(errorMessage, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAccessibleErrorMessageAsync(Regex errorMessage, LocatorAssertionsToHaveAccessibleErrorMessageOptions? options = default)
        => ToHaveAccessibleErrorMessageInternalAsync(errorMessage, options);

    private Task ToHaveAccessibleErrorMessageInternalAsync(object? expected, LocatorAssertionsToHaveAccessibleErrorMessageOptions? options) => CallMatcherAsStepAsync("ToHaveAccessibleErrorMessageAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveAccessibleErrorMessageAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { IgnoreCase = options?.IgnoreCase, NormalizeWhiteSpace = true });
            return await _locator.ExpectAsync("to.have.accessible.error.message", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAttributeAsync(string name, string value, LocatorAssertionsToHaveAttributeOptions? options = default)
        => ToHaveAttributeInternalAsync(name, value, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveAttributeAsync(string name, Regex value, LocatorAssertionsToHaveAttributeOptions? options = default)
        => ToHaveAttributeInternalAsync(name, value, options);

    // .NET: no toHaveAttribute(name) and no toHaveAttribute(name, options) in the API, so there
    // is always an expected value, and no "to.have.attribute" expression.
    private Task ToHaveAttributeInternalAsync(string name, object? expected, LocatorAssertionsToHaveAttributeOptions? options) => CallMatcherAsStepAsync("ToHaveAttributeAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveAttributeAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { IgnoreCase = options?.IgnoreCase });
            return await _locator.ExpectAsync("to.have.attribute.value", new() { ExpressionArg = name, ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveClassAsync(string expected, LocatorAssertionsToHaveClassOptions? options = default)
        => ToHaveClassInternalAsync(expected, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveClassAsync(Regex expected, LocatorAssertionsToHaveClassOptions? options = default)
        => ToHaveClassInternalAsync(expected, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveClassAsync(IEnumerable<string> expected, LocatorAssertionsToHaveClassOptions? options = default)
        => ToHaveClassInternalAsync(expected?.ToList(), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveClassAsync(IEnumerable<Regex> expected, LocatorAssertionsToHaveClassOptions? options = default)
        => ToHaveClassInternalAsync(expected?.ToList(), options);

    private Task ToHaveClassInternalAsync(object? expected, LocatorAssertionsToHaveClassOptions? options) => CallMatcherAsStepAsync("ToHaveClassAsync", _info, @this =>
    {
        if (expected is IList expectedList)
        {
            return ToEqual.ToEqualAsync(@this, "ToHaveClassAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(expectedList);
                return await _locator.ExpectAsync("to.have.class.array", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble() });
        }
        else
        {
            return ToMatchText.ToMatchTextAsync(@this, "ToHaveClassAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected });
                return await _locator.ExpectAsync("to.have.class", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble() });
        }
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToContainClassAsync(string expected, LocatorAssertionsToContainClassOptions? options = default)
        => ToContainClassInternalAsync(expected, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToContainClassAsync(IEnumerable<string> expected, LocatorAssertionsToContainClassOptions? options = default)
        => ToContainClassInternalAsync(expected?.ToList(), options);

    // .NET: "expected" is a string or a list of strings, so there is no check for a RegExp.
    private Task ToContainClassInternalAsync(object? expected, LocatorAssertionsToContainClassOptions? options) => CallMatcherAsStepAsync("ToContainClassAsync", _info, @this =>
    {
        if (expected is IList expectedList)
        {
            return ToEqual.ToEqualAsync(@this, "ToContainClassAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(expectedList);
                return await _locator.ExpectAsync("to.contain.class.array", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble() });
        }
        else
        {
            return ToMatchText.ToMatchTextAsync(@this, "ToContainClassAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected });
                return await _locator.ExpectAsync("to.contain.class", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble() });
        }
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveCountAsync(int count, LocatorAssertionsToHaveCountOptions? options = default) => CallMatcherAsStepAsync("ToHaveCountAsync", _info, @this =>
    {
        int expected = count;
        return ToEqual.ToEqualAsync(@this, "ToHaveCountAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.have.count", new() { ExpectedNumber = expected, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveCSSAsync(string name, string value, LocatorAssertionsToHaveCSSOptions? options = default)
        => ToHaveCSSInternalAsync(name, value, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveCSSAsync(string name, Regex value, LocatorAssertionsToHaveCSSOptions? options = default)
        => ToHaveCSSInternalAsync(name, value, options);

    private Task ToHaveCSSInternalAsync(string name, object? expected, LocatorAssertionsToHaveCSSOptions? options) => CallMatcherAsStepAsync("ToHaveCSSAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveCSSAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected });
            return await _locator.ExpectAsync("to.have.css", new() { ExpressionArg = name, ExpectedText = expectedText, IsNot = isNot, Pseudo = options?.Pseudo.ToValueString(), Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveIdAsync(string id, LocatorAssertionsToHaveIdOptions? options = default)
        => ToHaveIdInternalAsync(id, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveIdAsync(Regex id, LocatorAssertionsToHaveIdOptions? options = default)
        => ToHaveIdInternalAsync(id, options);

    private Task ToHaveIdInternalAsync(object? expected, LocatorAssertionsToHaveIdOptions? options) => CallMatcherAsStepAsync("ToHaveIdAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveIdAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected });
            return await _locator.ExpectAsync("to.have.id", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveJSPropertyAsync(string name, object value, LocatorAssertionsToHaveJSPropertyOptions? options = default) => CallMatcherAsStepAsync("ToHaveJSPropertyAsync", _info, @this =>
    {
        object? expected = value;
        return ToEqual.ToEqualAsync(@this, "ToHaveJSPropertyAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            return await _locator.ExpectAsync("to.have.property", new() { ExpressionArg = name, ExpectedValue = expected, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveRoleAsync(AriaRole role, LocatorAssertionsToHaveRoleOptions? options = default) => CallMatcherAsStepAsync("ToHaveRoleAsync", _info, @this =>
    {
        // .NET: the role is an enum, so there is no check that it is a string.
        string expected = role.ToValueString();
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveRoleAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected });
            return await _locator.ExpectAsync("to.have.role", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveTextAsync(string expected, LocatorAssertionsToHaveTextOptions? options = default)
        => ToHaveTextInternalAsync(expected, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveTextAsync(Regex expected, LocatorAssertionsToHaveTextOptions? options = default)
        => ToHaveTextInternalAsync(expected, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveTextAsync(IEnumerable<string> expected, LocatorAssertionsToHaveTextOptions? options = default)
        => ToHaveTextInternalAsync(expected?.ToList(), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveTextAsync(IEnumerable<Regex> expected, LocatorAssertionsToHaveTextOptions? options = default)
        => ToHaveTextInternalAsync(expected?.ToList(), options);

    private Task ToHaveTextInternalAsync(object? expected, LocatorAssertionsToHaveTextOptions? options) => CallMatcherAsStepAsync("ToHaveTextAsync", _info, @this =>
    {
        if (expected is IList expectedList)
        {
            return ToEqual.ToEqualAsync(@this, "ToHaveTextAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(expectedList, new() { NormalizeWhiteSpace = true, IgnoreCase = options?.IgnoreCase });
                return await _locator.ExpectAsync("to.have.text.array", new() { ExpectedText = expectedText, IsNot = isNot, UseInnerText = options?.UseInnerText, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble() });
        }
        else
        {
            return ToMatchText.ToMatchTextAsync(@this, "ToHaveTextAsync", _locator, "Locator", async (isNot, timeout) =>
            {
                var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { NormalizeWhiteSpace = true, IgnoreCase = options?.IgnoreCase });
                return await _locator.ExpectAsync("to.have.text", new() { ExpectedText = expectedText, IsNot = isNot, UseInnerText = options?.UseInnerText, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
            }, expected, new() { Timeout = options?.Timeout.ToDouble() });
        }
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveValueAsync(string value, LocatorAssertionsToHaveValueOptions? options = default)
        => ToHaveValueInternalAsync(value, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveValueAsync(Regex value, LocatorAssertionsToHaveValueOptions? options = default)
        => ToHaveValueInternalAsync(value, options);

    private Task ToHaveValueInternalAsync(object? expected, LocatorAssertionsToHaveValueOptions? options) => CallMatcherAsStepAsync("ToHaveValueAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveValueAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected });
            return await _locator.ExpectAsync("to.have.value", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveValuesAsync(IEnumerable<string> values, LocatorAssertionsToHaveValuesOptions? options = default)
        => ToHaveValuesInternalAsync(values?.ToList(), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveValuesAsync(IEnumerable<Regex> values, LocatorAssertionsToHaveValuesOptions? options = default)
        => ToHaveValuesInternalAsync(values?.ToList(), options);

    private Task ToHaveValuesInternalAsync(IList? expected, LocatorAssertionsToHaveValuesOptions? options) => CallMatcherAsStepAsync("ToHaveValuesAsync", _info, @this =>
    {
        return ToEqual.ToEqualAsync(@this, "ToHaveValuesAsync", _locator, "Locator", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(expected!);
            return await _locator.ExpectAsync("to.have.values", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    // packages/playwright/src/matchers/toMatchAriaSnapshot.ts
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToMatchAriaSnapshotAsync(string expected, LocatorAssertionsToMatchAriaSnapshotOptions? options = default) => CallMatcherAsStepAsync("ToMatchAriaSnapshotAsync", _info, @this =>
    {
        return ToMatchAriaSnapshot.ToMatchAriaSnapshotAsync(@this, _locator, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });
}
