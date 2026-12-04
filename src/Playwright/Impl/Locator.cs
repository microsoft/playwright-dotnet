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
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/locator.ts.

// .NET: "hasText?: string | RegExp" is HasTextString and HasTextRegex, as in the options of the API.
internal class LocatorOptions
{
    public string? HasTextString { get; set; }

    public Regex? HasTextRegex { get; set; }

    public string? HasNotTextString { get; set; }

    public Regex? HasNotTextRegex { get; set; }

    public Locator? Has { get; set; }

    public Locator? HasNot { get; set; }

    public bool? Visible { get; set; }
}

// .NET: no restrictToVisible() and no restrictNestedToVisible(), see Locator.SelectorForQuery().

[DebuggerDisplay("Locator@{_selector,nq}")]
internal class Locator : ILocator
{
    internal readonly Frame _frame;
    internal readonly string _selector;
    // .NET: no _apiName, a matcher looks at the type of the receiver.
    // .NET: what ToString() got from the driver, see there.
    private string? _locatorDescription;

    internal Locator(Frame frame, string selector, LocatorOptions? options = null)
    {
        _frame = frame;
        _selector = selector;

        if (options?.HasTextRegex != null)
        {
            _selector += $" >> internal:has-text={StringUtils.EscapeForTextSelector(options.HasTextRegex, false)}";
        }
        else if (!string.IsNullOrEmpty(options?.HasTextString))
        {
            _selector += $" >> internal:has-text={StringUtils.EscapeForTextSelector(options!.HasTextString!, false)}";
        }

        if (options?.HasNotTextRegex != null)
        {
            _selector += $" >> internal:has-not-text={StringUtils.EscapeForTextSelector(options.HasNotTextRegex, false)}";
        }
        else if (!string.IsNullOrEmpty(options?.HasNotTextString))
        {
            _selector += $" >> internal:has-not-text={StringUtils.EscapeForTextSelector(options!.HasNotTextString!, false)}";
        }

        // .NET: a wrong argument is an ArgumentException, and its message names the option of
        // the .NET API: "Has", "HasNot".
        if (options?.Has != null)
        {
            var locator = options.Has;
            if (locator._frame != frame)
            {
                throw new ArgumentException("Inner \"Has\" locator must belong to the same frame.");
            }
            _selector += " >> internal:has=" + StringUtils.JsonStringify(locator._selector);
        }

        if (options?.HasNot != null)
        {
            var locator = options.HasNot;
            if (locator._frame != frame)
            {
                throw new ArgumentException("Inner \"HasNot\" locator must belong to the same frame.");
            }
            _selector += " >> internal:has-not=" + StringUtils.JsonStringify(locator._selector);
        }

        if (options?.Visible != null)
        {
            _selector += $" >> visible={(options.Visible.Value ? "true" : "false")}";
        }

        // .NET: no inspect.custom, see ToString().
    }

    internal string SelectorForQuery()
    {
        // .NET: the options of a context have no "locateOnlyVisible" in the .NET API, so the
        // selector is never restricted to the visible elements.
        return _selector;
    }

    internal Task<T> WrapApiCallAsync<T>(Func<Task<T>> func, ApiCallOptions? options = null)
    {
        return _frame.WrapApiCallAsync(func, options);
    }

    internal Task WrapApiCallAsync(Func<Task> func, ApiCallOptions? options = null)
    {
        return _frame.WrapApiCallAsync(func, options);
    }

    // .NET: "options: { timeout?: number, signal?: AbortSignal }" is the Timeout of the options.
    private async Task<T> WithElementAsync<T>(Func<ElementHandle, double, Task<T>> task, float? timeoutOption)
    {
        double timeout = _frame.Timeout(timeoutOption).Timeout;
        double deadline = timeout != 0 ? Time.MonotonicTime() + timeout : 0;

        var result = await _frame._channel.WaitForSelectorAsync(new() { Selector = SelectorForQuery(), Strict = true, State = "attached" }, new() { Signal = null, Timeout = timeout }).ConfigureAwait(false);
        var handle = ElementHandle.FromNullable(result.Element);
        if (handle == null)
        {
            throw new PlaywrightException($"Could not resolve {SelectorForQuery()} to DOM Element");
        }
        try
        {
            return await task(handle, deadline != 0 ? deadline - Time.MonotonicTime() : 0).ConfigureAwait(false);
        }
        finally
        {
            await handle.DisposeAsync().ConfigureAwait(false);
        }
    }

    // .NET: a task without a result.
    private Task WithElementAsync(Func<ElementHandle, double, Task> task, float? timeoutOption)
        => WithElementAsync(
            async (h, timeout) =>
            {
                await task(h, timeout).ConfigureAwait(false);
                return true;
            },
            timeoutOption);

    internal bool EqualsInternal(Locator locator)
    {
        return _frame == locator._frame && _selector == locator._selector;
    }

    public IPage Page => _frame.Page;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<LocatorBoundingBoxResult?> BoundingBoxAsync(LocatorBoundingBoxOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            return await WithElementAsync<LocatorBoundingBoxResult?>(
                async (h, _) =>
                {
                    var box = await h.BoundingBoxAsync().ConfigureAwait(false);
                    // .NET: the Rect of upstream is a class per method in the .NET API.
                    return box == null ? null : new LocatorBoundingBoxResult { X = box.X, Y = box.Y, Width = box.Width, Height = box.Height };
                },
                options?.Timeout).ConfigureAwait(false);
        },
        new() { Title = "Bounding box" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task CheckAsync(LocatorCheckOptions? options = default)
    {
        await _frame.CheckAsync(SelectorForQuery(), new()
        {
            Strict = true,
            Force = options?.Force,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Position = options?.Position,
            Scroll = options?.Scroll,
            Timeout = options?.Timeout,
            Trial = options?.Trial,
        }).ConfigureAwait(false);
    }

    // .NET: LocatorClickOptions has Steps and FrameClickOptions does not, so this is the call
    // that frame.click() makes, and not a call of it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClickAsync(LocatorClickOptions? options = default)
    {
        await _frame._channel.ClickAsync(
            new()
            {
                Selector = SelectorForQuery(),
                Strict = true,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
                Modifiers = options?.Modifiers?.Select(m => m.ToValueString()).ToList(),
                Position = options?.Position == null ? null : new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() },
                Delay = options?.Delay.ToDouble(),
                Button = options?.Button.ToValueString(),
                ClickCount = options?.ClickCount,
                Trial = options?.Trial,
                Steps = options?.Steps,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    // .NET: as ClickAsync(), FrameDblClickOptions has no Steps.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DblClickAsync(LocatorDblClickOptions? options = default)
    {
        await _frame._channel.DblclickAsync(
            new()
            {
                Selector = SelectorForQuery(),
                Strict = true,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Modifiers = options?.Modifiers?.Select(m => m.ToValueString()).ToList(),
                Position = options?.Position == null ? null : new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() },
                Delay = options?.Delay.ToDouble(),
                Button = options?.Button.ToValueString(),
                Trial = options?.Trial,
                Steps = options?.Steps,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DispatchEventAsync(string type, object? eventInit = default, LocatorDispatchEventOptions? options = default)
    {
        // .NET: "eventInit: Object = {}".
        eventInit ??= new Dictionary<string, object?>();
        await _frame.DispatchEventAsync(SelectorForQuery(), type, eventInit, new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DragToAsync(ILocator target, LocatorDragToOptions? options = default)
    {
        await _frame.DragAndDropAsync(SelectorForQuery(), ((Locator)target).SelectorForQuery(), new()
        {
            Strict = true,
            Force = options?.Force,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Scroll = options?.Scroll,
            SourcePosition = options?.SourcePosition,
            Steps = options?.Steps,
            TargetPosition = options?.TargetPosition,
            Timeout = options?.Timeout,
            Trial = options?.Trial,
        }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DropAsync(DropPayload payload, LocatorDropOptions? options = default)
    {
        await _frame.DropAsync(SelectorForQuery(), payload, new() { Strict = true, Position = options?.Position, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<T> EvaluateAsync<T>(string expression, object? arg = default, LocatorEvaluateOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            return await WithElementAsync<T>((h, _) => h.EvaluateAsync<T>(expression, arg), options?.Timeout).ConfigureAwait(false);
        },
        new() { Title = "Evaluate" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvaluateAsync(string expression, object? arg = null, LocatorEvaluateOptions? options = null)
        => EvaluateAsync<JsonElement?>(expression, arg, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvaluateAllAsync<T>(string expression, object? arg = default)
    {
        return await _frame.EvalOnSelectorAllAsync<T>(SelectorForQuery(), expression, arg).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvaluateAllAsync(string expression, object? arg = default)
        => EvaluateAllAsync<JsonElement?>(expression, arg);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = default, LocatorEvaluateHandleOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            return await WithElementAsync<IJSHandle>((h, _) => h.EvaluateHandleAsync(expression, arg), options?.Timeout).ConfigureAwait(false);
        },
        new() { Title = "Evaluate" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FillAsync(string value, LocatorFillOptions? options = default)
    {
        await _frame.FillAsync(SelectorForQuery(), value, new()
        {
            Strict = true,
            Force = options?.Force,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Timeout = options?.Timeout,
        }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ClearAsync(LocatorClearOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            await FillAsync(string.Empty, new()
            {
                Force = options?.Force,
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
                Timeout = options?.Timeout,
            }).ConfigureAwait(false);
        },
        new() { Title = "Clear" });

    // .NET: no _highlight(), only the VS Code extension calls it.

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IAsyncDisposable> HighlightAsync(LocatorHighlightOptions? options = default)
    {
        // .NET: Style is a string, so there is no cssObjectToString().
        string? style = options?.Style;
        await _frame.HighlightAsync(SelectorForQuery(), style).ConfigureAwait(false);
        return new DisposableStub(() => HideHighlightAsync());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HideHighlightAsync()
    {
        await _frame.HideHighlightAsync(SelectorForQuery()).ConfigureAwait(false);
    }

    // .NET: a member can not have the name of its class. So locator() is LocatorInternal(),
    // which the code of the library calls, and the two members of ILocator are explicit.
    internal Locator LocatorInternal(string selectorOrLocator, LocatorOptions? options = null)
    {
        return new Locator(_frame, _selector + " >> " + selectorOrLocator, options);
    }

    internal Locator LocatorInternal(Locator selectorOrLocator, LocatorOptions? options = null)
    {
        if (selectorOrLocator._frame != _frame)
        {
            throw new ArgumentException("Locators must belong to the same frame.");
        }
        return new Locator(_frame, _selector + " >> internal:chain=" + StringUtils.JsonStringify(selectorOrLocator._selector), options);
    }

    ILocator ILocator.Locator(string selectorOrLocator, LocatorLocatorOptions? options)
    {
        return LocatorInternal(selectorOrLocator, new LocatorOptions
        {
            HasTextString = options?.HasText ?? options?.HasTextString,
            HasTextRegex = options?.HasTextRegex,
            HasNotTextString = options?.HasNotText ?? options?.HasNotTextString,
            HasNotTextRegex = options?.HasNotTextRegex,
            Has = (Locator?)options?.Has,
            HasNot = (Locator?)options?.HasNot,
        });
    }

    ILocator ILocator.Locator(ILocator selectorOrLocator, LocatorLocatorOptions? options)
    {
        return LocatorInternal((Locator)selectorOrLocator, new LocatorOptions
        {
            HasTextString = options?.HasText ?? options?.HasTextString,
            HasTextRegex = options?.HasTextRegex,
            HasNotTextString = options?.HasNotText ?? options?.HasNotTextString,
            HasNotTextRegex = options?.HasNotTextRegex,
            Has = (Locator?)options?.Has,
            HasNot = (Locator?)options?.HasNot,
        });
    }

    public ILocator Within(ILocator locator)
    {
        return ((Locator)locator).LocatorInternal(this);
    }

    public ILocator GetByTestId(string testId)
    {
        return LocatorInternal(LocatorUtils.GetByTestIdSelector(TestIdAttributeName(), testId));
    }

    public ILocator GetByTestId(Regex testId)
    {
        return LocatorInternal(LocatorUtils.GetByTestIdSelector(TestIdAttributeName(), testId));
    }

    public ILocator GetByAltText(string text, LocatorGetByAltTextOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByAltTextSelector(text, options?.Exact));
    }

    public ILocator GetByAltText(Regex text, LocatorGetByAltTextOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByAltTextSelector(text, options?.Exact));
    }

    public ILocator GetByLabel(string text, LocatorGetByLabelOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByLabelSelector(text, options?.Exact));
    }

    public ILocator GetByLabel(Regex text, LocatorGetByLabelOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByLabelSelector(text, options?.Exact));
    }

    public ILocator GetByPlaceholder(string text, LocatorGetByPlaceholderOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByPlaceholderSelector(text, options?.Exact));
    }

    public ILocator GetByPlaceholder(Regex text, LocatorGetByPlaceholderOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByPlaceholderSelector(text, options?.Exact));
    }

    public ILocator GetByText(string text, LocatorGetByTextOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByTextSelector(text, options?.Exact));
    }

    public ILocator GetByText(Regex text, LocatorGetByTextOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByTextSelector(text, options?.Exact));
    }

    public ILocator GetByTitle(string text, LocatorGetByTitleOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByTitleSelector(text, options?.Exact));
    }

    public ILocator GetByTitle(Regex text, LocatorGetByTitleOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByTitleSelector(text, options?.Exact));
    }

    public ILocator GetByRole(AriaRole role, LocatorGetByRoleOptions? options = default)
    {
        return LocatorInternal(LocatorUtils.GetByRoleSelector(role, new()
        {
            Checked = options?.Checked,
            DescriptionString = options?.Description ?? options?.DescriptionString,
            DescriptionRegex = options?.DescriptionRegex,
            Disabled = options?.Disabled,
            Exact = options?.Exact,
            Expanded = options?.Expanded,
            IncludeHidden = options?.IncludeHidden,
            Level = options?.Level,
            NameString = options?.Name ?? options?.NameString,
            NameRegex = options?.NameRegex,
            Pressed = options?.Pressed,
            Selected = options?.Selected,
        }));
    }

    public IFrameLocator FrameLocator(string selector)
    {
        return new FrameLocator(_frame, _selector + " >> " + selector);
    }

    public ILocator Filter(LocatorFilterOptions? options = default)
    {
        return new Locator(_frame, _selector, new()
        {
            HasTextString = options?.HasText ?? options?.HasTextString,
            HasTextRegex = options?.HasTextRegex,
            HasNotTextString = options?.HasNotText ?? options?.HasNotTextString,
            HasNotTextRegex = options?.HasNotTextRegex,
            Has = (Locator?)options?.Has,
            HasNot = (Locator?)options?.HasNot,
            Visible = options?.Visible,
        });
    }

    public ILocator Visible => new Locator(_frame, _selector, new() { Visible = true });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle> ElementHandleAsync(LocatorElementHandleOptions? options = default)
    {
        return (await _frame.WaitForSelectorAsync(SelectorForQuery(), new() { Strict = true, State = WaitForSelectorState.Attached, Timeout = options?.Timeout }).ConfigureAwait(false))!;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<IElementHandle>> ElementHandlesAsync()
    {
        return await _frame.QuerySelectorAllAsync(SelectorForQuery()).ConfigureAwait(false);
    }

    public IFrameLocator ContentFrame => new FrameLocator(_frame, _selector);

    public ILocator Describe(string description)
    {
        return new Locator(_frame, _selector + " >> internal:describe=" + StringUtils.JsonStringify(description));
    }

    // .NET: locatorCustomDescription() upstream parses the selector and reads its last part.
    // Describe() is what adds that part, so the end of the selector is enough.
    private static readonly Regex _descriptionRegex = new(" >> internal:describe=(\"(?:[^\"\\\\]|\\\\.)*\")\\z");

    public string? Description
    {
        get
        {
            var match = _descriptionRegex.Match(_selector);
            if (!match.Success)
            {
                return null;
            }
            try
            {
                string? description = JsonSerializer.Deserialize<string>(match.Groups[1].Value);
                return string.IsNullOrEmpty(description) ? null : description;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    public ILocator First => new Locator(_frame, _selector + " >> nth=0");

    public ILocator Last => new Locator(_frame, _selector + " >> nth=-1");

    public ILocator Nth(int index)
    {
        return new Locator(_frame, _selector + $" >> nth={index.ToJsString()}");
    }

    public ILocator And(ILocator locator)
    {
        if (((Locator)locator)._frame != _frame)
        {
            throw new ArgumentException("Locators must belong to the same frame.");
        }
        return new Locator(_frame, _selector + " >> internal:and=" + StringUtils.JsonStringify(((Locator)locator)._selector));
    }

    public ILocator Or(ILocator locator)
    {
        if (((Locator)locator)._frame != _frame)
        {
            throw new ArgumentException("Locators must belong to the same frame.");
        }
        return new Locator(_frame, _selector + " >> internal:or=" + StringUtils.JsonStringify(((Locator)locator)._selector));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FocusAsync(LocatorFocusOptions? options = default)
    {
        await _frame.FocusAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task BlurAsync(LocatorBlurOptions? options = default)
    {
        await _frame._channel.BlurAsync(new() { Selector = SelectorForQuery(), Strict = true }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<int> CountAsync()
    {
        return await _frame.QueryCountAsync(SelectorForQuery()).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ILocator> NormalizeAsync()
    {
        // .NET: the driver sends the description with the selector, so that ToString() of the
        // new locator does not block on a call of its own.
        var result = await _frame._channel.ResolveSelectorAsync(new() { Selector = SelectorForQuery(), SdkLanguage = "csharp" }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return new Locator(_frame, result.ResolvedSelector) { _locatorDescription = result.LocatorCode };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> GetAttributeAsync(string name, LocatorGetAttributeOptions? options = default)
    {
        return await _frame.GetAttributeAsync(SelectorForQuery(), name, new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HoverAsync(LocatorHoverOptions? options = default)
    {
        await _frame.HoverAsync(SelectorForQuery(), new()
        {
            Strict = true,
            Force = options?.Force,
            Modifiers = options?.Modifiers,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Position = options?.Position,
            Scroll = options?.Scroll,
            Timeout = options?.Timeout,
            Trial = options?.Trial,
        }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerHTMLAsync(LocatorInnerHTMLOptions? options = default)
    {
        return await _frame.InnerHTMLAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerTextAsync(LocatorInnerTextOptions? options = default)
    {
        return await _frame.InnerTextAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InputValueAsync(LocatorInputValueOptions? options = default)
    {
        return await _frame.InputValueAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsCheckedAsync(LocatorIsCheckedOptions? options = default)
    {
        return await _frame.IsCheckedAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsDisabledAsync(LocatorIsDisabledOptions? options = default)
    {
        return await _frame.IsDisabledAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEditableAsync(LocatorIsEditableOptions? options = default)
    {
        return await _frame.IsEditableAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEnabledAsync(LocatorIsEnabledOptions? options = default)
    {
        return await _frame.IsEnabledAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsHiddenAsync(LocatorIsHiddenOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        return await _frame.IsHiddenAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsVisibleAsync(LocatorIsVisibleOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        return await _frame.IsVisibleAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PressAsync(string key, LocatorPressOptions? options = default)
    {
        await _frame.PressAsync(SelectorForQuery(), key, new()
        {
            Strict = true,
            Delay = options?.Delay,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Timeout = options?.Timeout,
        }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<byte[]> ScreenshotAsync(LocatorScreenshotOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            var mask = options?.Mask;
            return await WithElementAsync<byte[]>(
                (h, timeout) => h.ScreenshotAsync(new()
                {
                    Animations = options?.Animations,
                    Caret = options?.Caret,
                    Mask = mask,
                    MaskColor = options?.MaskColor,
                    OmitBackground = options?.OmitBackground,
                    Path = options?.Path,
                    Quality = options?.Quality,
                    Scale = options?.Scale,
                    Style = options?.Style,
                    Timeout = (float)timeout,
                    Type = options?.Type,
                }),
                options?.Timeout).ConfigureAwait(false);
        },
        new() { Title = "Screenshot" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> AriaSnapshotAsync(LocatorAriaSnapshotOptions? options = default)
    {
        var result = await _frame._channel.AriaSnapshotAsync(new() { Mode = options?.Mode.ToValueString(), Selector = SelectorForQuery(), Depth = options?.Depth, Boxes = options?.Boxes }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
        return result.Snapshot;
    }

    // .NET: the free-form JSON result is a JSON string in the API.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> AriaSnapshotJSONAsync(LocatorAriaSnapshotJSONOptions? options = default)
    {
        var result = await _frame._channel.AriaSnapshotJSONAsync(new() { Mode = options?.Mode.ToValueString(), Selector = SelectorForQuery(), Depth = options?.Depth, Boxes = options?.Boxes }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
        return ((JsonElement)result.Snapshot!).GetRawText();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ScrollIntoViewIfNeededAsync(LocatorScrollIntoViewIfNeededOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            await WithElementAsync((h, timeout) => h.ScrollIntoViewIfNeededAsync(new() { Timeout = (float)timeout }), options?.Timeout).ConfigureAwait(false);
        },
        new() { Title = "Scroll into view" });

    // .NET: the union of upstream is six overloads, as on the frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string values, LocatorSelectOptionOptions? options = default)
    {
        return await _frame.SelectOptionAsync(SelectorForQuery(), values, SelectOptionOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IElementHandle values, LocatorSelectOptionOptions? options = default)
    {
        return await _frame.SelectOptionAsync(SelectorForQuery(), values, SelectOptionOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IEnumerable<string> values, LocatorSelectOptionOptions? options = default)
    {
        return await _frame.SelectOptionAsync(SelectorForQuery(), values, SelectOptionOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(SelectOptionValue values, LocatorSelectOptionOptions? options = default)
    {
        return await _frame.SelectOptionAsync(SelectorForQuery(), values, SelectOptionOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IEnumerable<IElementHandle> values, LocatorSelectOptionOptions? options = default)
    {
        return await _frame.SelectOptionAsync(SelectorForQuery(), values, SelectOptionOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IEnumerable<SelectOptionValue> values, LocatorSelectOptionOptions? options = default)
    {
        return await _frame.SelectOptionAsync(SelectorForQuery(), values, SelectOptionOptions(options)).ConfigureAwait(false);
    }

    // .NET: "{ strict: true, ...options }" of selectOption(), once for the six overloads.
    private static FrameSelectOptionOptions SelectOptionOptions(LocatorSelectOptionOptions? options)
    {
        return new()
        {
            Strict = true,
            Force = options?.Force,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Timeout = options?.Timeout,
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SelectTextAsync(LocatorSelectTextOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            await WithElementAsync((h, timeout) => h.SelectTextAsync(new() { Force = options?.Force, Timeout = (float)timeout }), options?.Timeout).ConfigureAwait(false);
        },
        new() { Title = "Select text" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetCheckedAsync(bool checkedState, LocatorSetCheckedOptions? options = default)
    {
        if (checkedState)
        {
            await CheckAsync(new()
            {
                Force = options?.Force,
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
                Position = options?.Position,
                Scroll = options?.Scroll,
                Timeout = options?.Timeout,
                Trial = options?.Trial,
            }).ConfigureAwait(false);
        }
        else
        {
            await UncheckAsync(new()
            {
                Force = options?.Force,
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
                Position = options?.Position,
                Scroll = options?.Scroll,
                Timeout = options?.Timeout,
                Trial = options?.Trial,
            }).ConfigureAwait(false);
        }
    }

    // .NET: the union of upstream is four overloads, as on the frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(string files, LocatorSetInputFilesOptions? options = default)
    {
        await _frame.SetInputFilesAsync(SelectorForQuery(), files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(IEnumerable<string> files, LocatorSetInputFilesOptions? options = default)
    {
        await _frame.SetInputFilesAsync(SelectorForQuery(), files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(FilePayload files, LocatorSetInputFilesOptions? options = default)
    {
        await _frame.SetInputFilesAsync(SelectorForQuery(), files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(IEnumerable<FilePayload> files, LocatorSetInputFilesOptions? options = default)
    {
        await _frame.SetInputFilesAsync(SelectorForQuery(), files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    // .NET: "{ strict: true, ...options }" of setInputFiles(), once for the four overloads.
    private static FrameSetInputFilesOptions SetInputFilesOptions(LocatorSetInputFilesOptions? options)
    {
        return new()
        {
            Strict = true,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Timeout = options?.Timeout,
        };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TapAsync(LocatorTapOptions? options = default)
    {
        await _frame.TapAsync(SelectorForQuery(), new()
        {
            Strict = true,
            Force = options?.Force,
            Modifiers = options?.Modifiers,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Position = options?.Position,
            Scroll = options?.Scroll,
            Timeout = options?.Timeout,
            Trial = options?.Trial,
        }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> TextContentAsync(LocatorTextContentOptions? options = default)
    {
        return await _frame.TextContentAsync(SelectorForQuery(), new() { Strict = true, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TypeAsync(string text, LocatorTypeOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _frame.TypeAsync(SelectorForQuery(), text, new() { Strict = true, Delay = options?.Delay, NoWaitAfter = options?.NoWaitAfter, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PressSequentiallyAsync(string text, LocatorPressSequentiallyOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await TypeAsync(text, new() { Delay = options?.Delay, NoWaitAfter = options?.NoWaitAfter, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task UncheckAsync(LocatorUncheckOptions? options = default)
    {
        await _frame.UncheckAsync(SelectorForQuery(), new()
        {
            Strict = true,
            Force = options?.Force,
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Position = options?.Position,
            Scroll = options?.Scroll,
            Timeout = options?.Timeout,
            Trial = options?.Trial,
        }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<ILocator>> AllAsync()
    {
        var locator = new Locator(_frame, SelectorForQuery());
        int count = await locator.CountAsync().ConfigureAwait(false);
        var result = new List<ILocator>();
        for (int i = 0; i < count; ++i)
        {
            result.Add(locator.Nth(i));
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> AllInnerTextsAsync()
    {
        return await _frame.EvalOnSelectorAllAsync<string[]>(SelectorForQuery(), "ee => ee.map(e => e.innerText)").ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> AllTextContentsAsync()
    {
        return await _frame.EvalOnSelectorAllAsync<string[]>(SelectorForQuery(), "ee => ee.map(e => e.textContent || '')").ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForAsync(LocatorWaitForOptions? options = default)
    {
        await _frame._channel.WaitForSelectorAsync(new() { Selector = SelectorForQuery(), Strict = true, OmitReturnValue = true, State = options?.State.ToValueString() }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForFunctionAsync(string expression, object? arg = default, LocatorWaitForFunctionOptions? options = default)
    {
        await _frame._channel.WaitForFunctionAsync(
            new()
            {
                Selector = SelectorForQuery(),
                Strict = true,
                Expression = expression,
                Arg = JSHandle.SerializeArgument(arg),
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    internal async Task<ExpectResult> ExpectAsync(string expression, FrameExpectOptions options)
    {
        var result = await _frame.ExpectAsync(expression, new()
        {
            ExpressionArg = options.ExpressionArg,
            Pseudo = options.Pseudo,
            ExpectedText = options.ExpectedText,
            ExpectedNumber = options.ExpectedNumber,
            ExpectedValue = options.ExpectedValue,
            UseInnerText = options.UseInnerText,
            IsNot = options.IsNot,
            Timeout = options.Timeout,
            Title = options.Title,
            Selector = SelectorForQuery(),
        }).ConfigureAwait(false);
        // .NET: the message of a matcher that fails has the locator in it. The description is
        // asked for here, so that ToString() does not block on the call.
        if (result.Matches == options.IsNot)
        {
            await ToStringAsync().ConfigureAwait(false);
        }
        return result;
    }

    // .NET: upstream makes the description on the client, asLocatorDescription('javascript', selector)
    // of isomorphic/locatorGenerators.ts. The generators are not ported: the driver has them, so
    // this asks LocalUtils, for "csharp". ToString() is synchronous, so it blocks on the call,
    // the one place of the library that does. On the dispatcher thread, where blocking would
    // stall the connection, and when the call fails, it is "Locator@selector". There is no _inspect().
    public override string ToString()
    {
        if (_locatorDescription != null)
        {
            return _locatorDescription;
        }
        if (_frame._connection.Dispatcher.IsCurrent)
        {
            return $"Locator@{_selector}";
        }
#pragma warning disable VSTHRD002
        return ToStringAsync().GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
    }

    internal async Task<string> ToStringAsync()
    {
        if (_locatorDescription != null)
        {
            return _locatorDescription;
        }
        var localUtils = _frame._connection.LocalUtils();
        if (localUtils == null)
        {
            return $"Locator@{_selector}";
        }
        try
        {
            _locatorDescription = (await localUtils._channel.AsLocatorDescriptionAsync(new() { Selector = _selector, SdkLanguage = "csharp" }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Description;
            return _locatorDescription;
        }
        catch (Exception)
        {
            return $"Locator@{_selector}";
        }
    }

    private static string _testIdAttributeName = "data-testid";

    internal static string TestIdAttributeName()
    {
        return _testIdAttributeName;
    }

    internal static void SetTestIdAttribute(string attributeName)
    {
        _testIdAttributeName = attributeName;
    }

    // .NET: no cssObjectToString(), see HighlightAsync().
}

internal class FrameLocator : IFrameLocator
{
    // .NET: kAnyFrameSelector of selectorParser.ts, the one thing of it that the client needs.
    // Matches in any frame of the subtree, instead of the frame itself. Only allowed as the first token.
    internal const string AnyFrameSelector = "internal:control=any-frame";

    private readonly Frame _frame;
    private readonly string _frameSelector;

    internal FrameLocator(Frame frame, string selector)
    {
        _frame = frame;
        _frameSelector = selector;
    }

    private string ChildSelector(string selector)
    {
        if (_frameSelector == AnyFrameSelector)
        {
            return _frameSelector + " >> " + selector;
        }
        return _frameSelector + " >> internal:control=enter-frame >> " + selector;
    }

    public ILocator Locator(string selectorOrLocator, FrameLocatorLocatorOptions? options = default)
    {
        return new Locator(_frame, ChildSelector(selectorOrLocator), new()
        {
            HasTextString = options?.HasText ?? options?.HasTextString,
            HasTextRegex = options?.HasTextRegex,
            HasNotTextString = options?.HasNotText ?? options?.HasNotTextString,
            HasNotTextRegex = options?.HasNotTextRegex,
            Has = (Locator?)options?.Has,
            HasNot = (Locator?)options?.HasNot,
        });
    }

    public ILocator Locator(ILocator selectorOrLocator, FrameLocatorLocatorOptions? options = default)
    {
        if (((Locator)selectorOrLocator)._frame != _frame)
        {
            throw new PlaywrightException("Locators must belong to the same frame.");
        }
        return new Locator(_frame, ChildSelector(((Locator)selectorOrLocator)._selector), new()
        {
            HasTextString = options?.HasText ?? options?.HasTextString,
            HasTextRegex = options?.HasTextRegex,
            HasNotTextString = options?.HasNotText ?? options?.HasNotTextString,
            HasNotTextRegex = options?.HasNotTextRegex,
            Has = (Locator?)options?.Has,
            HasNot = (Locator?)options?.HasNot,
        });
    }

    // .NET: inside this class "Locator" is the method above, so the class is "Impl.Locator"
    // where a static method of it is called.
    public ILocator GetByTestId(string testId)
    {
        return Locator(LocatorUtils.GetByTestIdSelector(Impl.Locator.TestIdAttributeName(), testId));
    }

    public ILocator GetByTestId(Regex testId)
    {
        return Locator(LocatorUtils.GetByTestIdSelector(Impl.Locator.TestIdAttributeName(), testId));
    }

    public ILocator GetByAltText(string text, FrameLocatorGetByAltTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByAltTextSelector(text, options?.Exact));
    }

    public ILocator GetByAltText(Regex text, FrameLocatorGetByAltTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByAltTextSelector(text, options?.Exact));
    }

    public ILocator GetByLabel(string text, FrameLocatorGetByLabelOptions? options = default)
    {
        return Locator(LocatorUtils.GetByLabelSelector(text, options?.Exact));
    }

    public ILocator GetByLabel(Regex text, FrameLocatorGetByLabelOptions? options = default)
    {
        return Locator(LocatorUtils.GetByLabelSelector(text, options?.Exact));
    }

    public ILocator GetByPlaceholder(string text, FrameLocatorGetByPlaceholderOptions? options = default)
    {
        return Locator(LocatorUtils.GetByPlaceholderSelector(text, options?.Exact));
    }

    public ILocator GetByPlaceholder(Regex text, FrameLocatorGetByPlaceholderOptions? options = default)
    {
        return Locator(LocatorUtils.GetByPlaceholderSelector(text, options?.Exact));
    }

    public ILocator GetByText(string text, FrameLocatorGetByTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTextSelector(text, options?.Exact));
    }

    public ILocator GetByText(Regex text, FrameLocatorGetByTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTextSelector(text, options?.Exact));
    }

    public ILocator GetByTitle(string text, FrameLocatorGetByTitleOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTitleSelector(text, options?.Exact));
    }

    public ILocator GetByTitle(Regex text, FrameLocatorGetByTitleOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTitleSelector(text, options?.Exact));
    }

    public ILocator GetByRole(AriaRole role, FrameLocatorGetByRoleOptions? options = default)
    {
        return Locator(LocatorUtils.GetByRoleSelector(role, new()
        {
            Checked = options?.Checked,
            DescriptionString = options?.Description ?? options?.DescriptionString,
            DescriptionRegex = options?.DescriptionRegex,
            Disabled = options?.Disabled,
            Exact = options?.Exact,
            Expanded = options?.Expanded,
            IncludeHidden = options?.IncludeHidden,
            Level = options?.Level,
            NameString = options?.Name ?? options?.NameString,
            NameRegex = options?.NameRegex,
            Pressed = options?.Pressed,
            Selected = options?.Selected,
        }));
    }

    public ILocator Owner => new Locator(_frame, _frameSelector);

    // .NET: a member can not have the name of its class, so the member of IFrameLocator is explicit.
    IFrameLocator IFrameLocator.FrameLocator(string selector)
    {
        return new FrameLocator(_frame, ChildSelector(selector));
    }

    private string NthSelector(string nth)
    {
        if (_frameSelector == AnyFrameSelector)
        {
            throw new PlaywrightException("Selecting the nth frame is not allowed on frameLocator().");
        }
        return _frameSelector + $" >> nth={nth}";
    }

    public IFrameLocator First => new FrameLocator(_frame, NthSelector("0"));

    public IFrameLocator Last => new FrameLocator(_frame, NthSelector("-1"));

    public IFrameLocator Nth(int index)
    {
        return new FrameLocator(_frame, NthSelector(index.ToJsString()));
    }
}
