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
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/frame.ts.

internal class WaitForNavigationOptions
{
    public float? Timeout { get; set; }

    public WaitUntilState? WaitUntil { get; set; }

    public URLMatch? Url { get; set; }

    // .NET: no signal, .NET has no cancellation.
}

internal class Frame : ChannelOwner<channels.FrameChannel, channels.FrameInitializer>, IFrame
{
    // .NET: kLifecycleEvents of types.ts, which has no port.
    private static readonly HashSet<string> _lifecycleEvents = new() { "load", "domcontentloaded", "networkidle", "commit" };

    // .NET: _eventEmitter is the two C# events below, with the name of each for Waiter.
    private static readonly PlaywrightEvent<string> _loadstateEvent = new("Loadstate");
    private static readonly PlaywrightEvent<channels.FrameNavigatedEvent> _navigatedEvent = new("Navigated");

    private readonly HashSet<string> _loadStates;
    internal Frame? _parentFrame;
    private string _url = string.Empty;
    private string _name = string.Empty;
    internal bool _detached;
    internal List<Frame> _childFrames = new();
    internal Page? _page;

    public WebMCP Webmcp { get; }

    IWebMCP IFrame.Webmcp => Webmcp;

    internal static Frame From(channels.FrameChannel frame)
    {
        return (Frame)frame._object!;
    }

    internal static Frame? FromNullable(channels.FrameChannel? frame)
    {
        return frame != null ? From(frame) : null;
    }

    internal Frame(ChannelOwner parent, string type, string guid, channels.FrameInitializer initializer) : base(parent, type, guid, initializer)
    {
        Webmcp = new WebMCP(this);
        _parentFrame = FromNullable(initializer.ParentFrame);
        if (_parentFrame != null)
        {
            CopyOnWrite.Add(ref _parentFrame._childFrames, this);
        }
        _name = initializer.Name;
        _url = initializer.Url;
        _loadStates = new HashSet<string>(initializer.LoadStates);
        _channel.Loadstate += @event =>
        {
            if (!string.IsNullOrEmpty(@event.Add))
            {
                _loadStates.Add(@event.Add!);
                Loadstate?.Invoke(this, @event.Add!);
            }
            if (!string.IsNullOrEmpty(@event.Remove))
            {
                _loadStates.Remove(@event.Remove!);
            }
            if (_parentFrame == null && @event.Add == "load" && _page != null)
            {
                _page.EmitLoad(_page);
                ((BrowserContext)_page.Context).EmitPageLoad(_page);
            }
            if (_parentFrame == null && @event.Add == "domcontentloaded" && _page != null)
            {
                _page.EmitDOMContentLoaded(_page);
            }
        };
        _channel.Navigated += @event =>
        {
            _url = @event.Url;
            _name = @event.Name;
            // .NET: no _eraseEvaluateCallbacks(), a function is never an argument of evaluate().
            Navigated?.Invoke(this, @event);
            if (string.IsNullOrEmpty(@event.Error) && _page != null)
            {
                _page.EmitFrameNavigated(this);
                ((BrowserContext)_page.Context).EmitFrameNavigated(this);
            }
        };
    }

    // .NET: the events of _eventEmitter, 'loadstate' and 'navigated'.
    internal event EventHandler<string>? Loadstate;

    internal event EventHandler<channels.FrameNavigatedEvent>? Navigated;

    public IPage Page => _page!;

    internal channels.TimeoutOptions Timeout(float? timeout)
    {
        var timeoutSettings = _page?._timeoutSettings ?? new TimeoutSettings();
        return timeoutSettings.Timeout(timeout);
    }

    internal channels.TimeoutOptions NavigationTimeout(float? timeout)
    {
        var timeoutSettings = _page?._timeoutSettings ?? new TimeoutSettings();
        return timeoutSettings.NavigationTimeout(timeout);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> GotoAsync(string url, FrameGotoOptions? options = default)
    {
        string waitUntil = VerifyLoadState("waitUntil", options?.WaitUntil.ToValueString() ?? "load");
        return Response.FromNullable((await _channel.GotoAsync(new() { Url = url, Referer = options?.Referer, WaitUntil = waitUntil }, NavigationTimeout(options?.Timeout)).ConfigureAwait(false)).Response);
    }

    private Waiter SetupNavigationWaiter(float? timeout)
    {
        var waiter = new Waiter(_page!, string.Empty);
        if (_page!.IsClosed)
        {
            waiter.RejectImmediately(_page!.CloseErrorWithReason());
        }
        waiter.RejectOnEvent(_page!, Events.Page.Close, () => _page!.CloseErrorWithReason());
        waiter.RejectOnEvent(_page!, Events.Page.Crash, new PlaywrightException("Navigation failed because page crashed!"));
        waiter.RejectOnEvent(_page!, Events.Page.FrameDetached, new PlaywrightException("Navigating frame was detached!"), frame => frame == this);
        var timeoutOptions = _page!._timeoutSettings.NavigationTimeout(timeout);
        waiter.RejectOnTimeout(timeoutOptions, $"Timeout {timeoutOptions.Timeout.ToJsString()}ms exceeded.");
        return waiter;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse?> WaitForNavigationAsync(FrameWaitForNavigationOptions? options = default)
        => WaitForNavigationAsync(new WaitForNavigationOptions { Timeout = options?.Timeout, WaitUntil = options?.WaitUntil, Url = ToURLMatch(options?.Url ?? options?.UrlString, options?.UrlRegex, options?.UrlFunc) }, null);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse?> RunAndWaitForNavigationAsync(Func<Task> action, FrameRunAndWaitForNavigationOptions? options = default)
        => WaitForNavigationAsync(new WaitForNavigationOptions { Timeout = options?.Timeout, WaitUntil = options?.WaitUntil, Url = ToURLMatch(options?.Url ?? options?.UrlString, options?.UrlRegex, options?.UrlFunc) }, action);

    // .NET: the union "string | RegExp | function" of the url option is three properties.
    private static URLMatch? ToURLMatch(string? glob, Regex? regExp, Func<string, bool>? function)
    {
        if (glob == null && regExp == null && function == null)
        {
            return null;
        }
        return new() { Glob = glob, RegExp = regExp, Function = function };
    }

    // .NET: "action" is the action of RunAndWaitForNavigationAsync(), see Waiter.WaitForPromiseAsync().
    private Task<IResponse?> WaitForNavigationAsync(WaitForNavigationOptions options, Func<Task>? action)
        => WrapApiCallAsync(
            async () =>
            {
                string waitUntil = VerifyLoadState("waitUntil", options.WaitUntil.ToValueString() ?? "load");
                var waiter = SetupNavigationWaiter(options.Timeout);

                string toUrl = options.Url?.Glob != null ? $" to \"{options.Url.Glob}\"" : string.Empty;
                waiter.Log($"waiting for navigation{toUrl} until \"{waitUntil}\"");

                var navigatedEvent = await waiter.WaitForEventAsync(
                    this,
                    _navigatedEvent,
                    @event =>
                    {
                        // Any failed navigation results in a rejection.
                        if (!string.IsNullOrEmpty(@event.Error))
                        {
                            return true;
                        }
                        waiter.Log($"  navigated to \"{@event.Url}\"");
                        return UrlMatch.UrlMatches(((BrowserContext?)_page?.Context)?._options.BaseURL, @event.Url, options.Url);
                    },
                    action).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(navigatedEvent.Error))
                {
                    // .NET: no "e.stack = ''", an exception gets its stack where it is thrown.
                    var e = new PlaywrightException(navigatedEvent.Error!);
                    await waiter.WaitForPromiseAsync(Task.FromException<bool>(e)).ConfigureAwait(false);
                }

                if (!_loadStates.Contains(waitUntil))
                {
                    await waiter.WaitForEventAsync(this, _loadstateEvent, s =>
                    {
                        waiter.Log($"  \"{s}\" event fired");
                        return s == waitUntil;
                    }).ConfigureAwait(false);
                }

                var request = navigatedEvent.NewDocument != null ? Request.FromNullable(navigatedEvent.NewDocument.Request) : null;
                IResponse? response = request != null ? await waiter.WaitForPromiseAsync(request.FinalRequest().InternalResponseAsync()).ConfigureAwait(false) : null;
                await waiter.WaitForActionAsync().ConfigureAwait(false);
                waiter.Dispose();
                return response;
            },
            new() { Title = "Wait for navigation" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task WaitForLoadStateAsync(LoadState? state = default, FrameWaitForLoadStateOptions? options = default)
        => WaitForLoadStateAsync(state.ToValueString(), options?.Timeout);

    // .NET: the state is a LifecycleEvent upstream. WaitForURLAsync() passes a WaitUntilState,
    // which has "commit", and a LoadState does not.
    private Task WaitForLoadStateAsync(string? state, float? timeout)
        => WrapApiCallAsync(
            async () =>
            {
                state = VerifyLoadState("state", state ?? "load");
                var waiter = SetupNavigationWaiter(timeout);
                try
                {
                    if (_loadStates.Contains(state))
                    {
                        waiter.Log($"  not waiting, \"{state}\" event already fired");
                        waiter.ThrowIfImmediatelyRejected();
                    }
                    else
                    {
                        await waiter.WaitForEventAsync(this, _loadstateEvent, s =>
                        {
                            waiter.Log($"  \"{s}\" event fired");
                            return s == state;
                        }).ConfigureAwait(false);
                    }
                }
                finally
                {
                    waiter.Dispose();
                }
            },
            new() { Title = "Wait for load state" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task WaitForURLAsync(string url, FrameWaitForURLOptions? options = default)
        => WaitForURLAsync(new URLMatch { Glob = url }, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task WaitForURLAsync(Regex url, FrameWaitForURLOptions? options = default)
        => WaitForURLAsync(new URLMatch { RegExp = url }, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task WaitForURLAsync(Func<string, bool> url, FrameWaitForURLOptions? options = default)
        => WaitForURLAsync(new URLMatch { Function = url }, options);

    // .NET: the body reads state and calls the predicate, so it is wrapped, see docs/threading.md.
    private Task WaitForURLAsync(URLMatch url, FrameWaitForURLOptions? options) => RunOnDispatcherAsync(async () =>
    {
        var waitOptions = options ?? new();
        // .NET: a predicate is user code, which does not run inside the zone of this call.
        var savedZone = _connection.ApiZone.Value;
        _connection.ApiZone.Value = null;
        bool matches;
        try
        {
            matches = UrlMatch.UrlMatches(((BrowserContext?)_page?.Context)?._options.BaseURL, Url, url);
        }
        finally
        {
            _connection.ApiZone.Value = savedZone;
        }
        if (matches)
        {
            await WaitForLoadStateAsync(waitOptions.WaitUntil.ToValueString(), waitOptions.Timeout).ConfigureAwait(false);
            return;
        }

        await WaitForNavigationAsync(new WaitForNavigationOptions { Url = url, Timeout = waitOptions.Timeout, WaitUntil = waitOptions.WaitUntil }, null).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle> FrameElementAsync()
    {
        return ElementHandle.From((await _channel.FrameElementAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Element);
    }

    // .NET: no assertMaxArguments(), no assertEvaluateOptions() and no "exposeFunctions" option,
    // and "isFunction" is not sent, see JSHandle.EvaluateAsync().
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = default)
    {
        var serializedArg = JSHandle.SerializeArgument(arg);
        var result = await _channel.EvaluateExpressionHandleAsync(new() { Expression = expression, Arg = serializedArg }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return JSHandle.From(result.Handle);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvaluateAsync<T>(string expression, object? arg = default)
    {
        var serializedArg = JSHandle.SerializeArgument(arg);
        var result = await _channel.EvaluateExpressionAsync(new() { Expression = expression, Arg = serializedArg }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return JSHandle.ParseResult<T>(result.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvaluateAsync(string expression, object? arg = default)
        => EvaluateAsync<JsonElement?>(expression, arg);

    // .NET: no _evaluateExposeUtilityScript(), nothing calls it.

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle?> QuerySelectorAsync(string selector, FrameQuerySelectorOptions? options = default)
    {
        var result = await _channel.QuerySelectorAsync(new() { Selector = selector, Strict = options?.Strict }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return ElementHandle.FromNullable(result.Element);
    }

    // .NET: no check of "options.visibility" and "options.waitFor", the options are a class.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle?> WaitForSelectorAsync(string selector, FrameWaitForSelectorOptions? options = default)
    {
        var result = await _channel.WaitForSelectorAsync(new() { Selector = selector, Strict = options?.Strict, State = options?.State.ToValueString() }, Timeout(options?.Timeout)).ConfigureAwait(false);
        return ElementHandle.FromNullable(result.Element);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DispatchEventAsync(string selector, string type, object? eventInit = default, FrameDispatchEventOptions? options = default)
    {
        await _channel.DispatchEventAsync(new() { Selector = selector, Type = type, EventInit = JSHandle.SerializeArgument(eventInit), Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvalOnSelectorAsync<T>(string selector, string expression, object? arg = default, FrameEvalOnSelectorOptions? options = default)
    {
        var result = await _channel.EvalOnSelectorAsync(new() { Selector = selector, Strict = options?.Strict, Expression = expression, Arg = JSHandle.SerializeArgument(arg) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return JSHandle.ParseResult<T>(result.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvalOnSelectorAsync(string selector, string expression, object? arg = default, FrameEvalOnSelectorOptions? options = default)
        => EvalOnSelectorAsync<JsonElement?>(selector, expression, arg, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvalOnSelectorAllAsync<T>(string selector, string expression, object? arg = default)
    {
        var result = await _channel.EvalOnSelectorAllAsync(new() { Selector = selector, Expression = expression, Arg = JSHandle.SerializeArgument(arg) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return JSHandle.ParseResult<T>(result.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvalOnSelectorAllAsync(string selector, string expression, object? arg = default)
        => EvalOnSelectorAllAsync<JsonElement?>(selector, expression, arg);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<IElementHandle>> QuerySelectorAllAsync(string selector)
    {
        var result = await _channel.QuerySelectorAllAsync(new() { Selector = selector }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Elements.Select(e => ElementHandle.From(e)).ToList();
    }

    internal async Task<int> QueryCountAsync(string selector)
    {
        return (await _channel.QueryCountAsync(new() { Selector = selector }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> ContentAsync(FrameContentOptions? options = default)
    {
        return (await _channel.ContentAsync(new() { IncludeShadow = options?.IncludeShadow }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetContentAsync(string html, FrameSetContentOptions? options = default)
    {
        string waitUntil = VerifyLoadState("waitUntil", options?.WaitUntil.ToValueString() ?? "load");
        await _channel.SetContentAsync(new() { Html = html, WaitUntil = waitUntil }, NavigationTimeout(options?.Timeout)).ConfigureAwait(false);
    }

    public string Name => _name ?? string.Empty;

    public string Url => _url;

    public IFrame? ParentFrame => _parentFrame;

    // .NET: a copy-on-write list, see docs/threading.md.
    public IReadOnlyList<IFrame> ChildFrames => _childFrames;

    public bool IsDetached => _detached;

    // .NET: fs.promises.readFile() is File.ReadAllText(), which is synchronous on
    // netstandard2.0, so the method stays one call.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle> AddScriptTagAsync(FrameAddScriptTagOptions? options = default)
    {
        var copy = options != null ? new FrameAddScriptTagOptions(options) : new FrameAddScriptTagOptions();
        if (!string.IsNullOrEmpty(copy.Path))
        {
            copy.Content = System.IO.File.ReadAllText(copy.Path!);
            copy.Content = ClientHelper.AddSourceUrlToScript(copy.Content, copy.Path!);
        }
        return ElementHandle.From((await _channel.AddScriptTagAsync(new() { Url = copy.Url, Content = copy.Content, Type = copy.Type }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Element);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle> AddStyleTagAsync(FrameAddStyleTagOptions? options = default)
    {
        var copy = options != null ? new FrameAddStyleTagOptions(options) : new FrameAddStyleTagOptions();
        if (!string.IsNullOrEmpty(copy.Path))
        {
            copy.Content = System.IO.File.ReadAllText(copy.Path!);
            copy.Content += "/*# sourceURL=" + copy.Path!.Replace("\n", string.Empty) + "*/";
        }
        return ElementHandle.From((await _channel.AddStyleTagAsync(new() { Url = copy.Url, Content = copy.Content }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Element);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClickAsync(string selector, FrameClickOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        bool? noWaitAfter = options?.NoWaitAfter;
#pragma warning restore CS0612, CS0618
        await _channel.ClickAsync(
            new()
            {
                Selector = selector,
                Strict = options?.Strict,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                NoWaitAfter = noWaitAfter,
                Modifiers = options?.Modifiers?.Select(m => m.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Delay = options?.Delay.ToDouble(),
                Button = options?.Button.ToValueString(),
                ClickCount = options?.ClickCount,
                Trial = options?.Trial,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DblClickAsync(string selector, FrameDblClickOptions? options = default)
    {
        await _channel.DblclickAsync(
            new()
            {
                Selector = selector,
                Strict = options?.Strict,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Modifiers = options?.Modifiers?.Select(m => m.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Delay = options?.Delay.ToDouble(),
                Button = options?.Button.ToValueString(),
                Trial = options?.Trial,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DragAndDropAsync(string source, string target, FrameDragAndDropOptions? options = default)
    {
        await _channel.DragAndDropAsync(
            new()
            {
                Source = source,
                Target = target,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Trial = options?.Trial,
                SourcePosition = options?.SourcePosition != null ? new channels.Point { X = options.SourcePosition.X.ToDouble(), Y = options.SourcePosition.Y.ToDouble() } : null,
                TargetPosition = options?.TargetPosition != null ? new channels.Point { X = options.TargetPosition.X.ToDouble(), Y = options.TargetPosition.Y.ToDouble() } : null,
                Strict = options?.Strict,
                Steps = options?.Steps,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    // .NET: the body makes more than one call, so it is wrapped, see docs/threading.md.
    internal Task DropAsync(string selector, DropPayload payload, FrameDropOptions? options = null) => RunOnDispatcherAsync(async () =>
    {
        List<channels.FrameDropParamsPayloads>? payloads = null;
        List<string>? localPaths = null;
        List<channels.WritableStreamChannel>? streams = null;
        // .NET: "files" of upstream is two properties, FilePaths and Files.
        if (payload.FilePaths != null || payload.Files != null)
        {
            if (payload.FilePaths != null && payload.Files != null)
            {
                throw new PlaywrightException("File paths cannot be mixed with buffers");
            }
            var converted = payload.FilePaths != null
                ? await ElementHandle.ConvertInputFilesAsync(payload.FilePaths, (BrowserContext)Page.Context).ConfigureAwait(false)
                : await ElementHandle.ConvertInputFilesAsync(payload.Files!, (BrowserContext)Page.Context).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(converted.LocalDirectory) || converted.DirectoryStream != null)
            {
                throw new PlaywrightException("Dropping a directory is not supported — pass individual files.");
            }
            // .NET: the payloads of setInputFiles and of drop are two classes of the protocol, so they are copied.
            payloads = converted.Payloads?.Select(p => new channels.FrameDropParamsPayloads { Name = p.Name, MimeType = p.MimeType, Buffer = p.Buffer }).ToList();
            localPaths = converted.LocalPaths;
            streams = converted.Streams;
        }
        var dataArray = payload.Data?.Select(e => new channels.FrameDropParamsData { MimeType = e.Key, Value = e.Value }).ToList();
        await _channel.DropAsync(
            new()
            {
                Selector = selector,
                Payloads = payloads,
                LocalPaths = localPaths,
                Streams = streams,
                Data = dataArray,
                Strict = options?.Strict,
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TapAsync(string selector, FrameTapOptions? options = default)
    {
        await _channel.TapAsync(
            new()
            {
                Selector = selector,
                Strict = options?.Strict,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Modifiers = options?.Modifiers?.Select(m => m.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FillAsync(string selector, string value, FrameFillOptions? options = default)
    {
        await _channel.FillAsync(new() { Selector = selector, Value = value, Strict = options?.Strict, Force = options?.Force }, Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    internal async Task HighlightAsync(string selector, string? style = null)
    {
        await _channel.HighlightAsync(new() { Selector = selector, Style = style }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task HideHighlightAsync(string selector)
    {
        await _channel.HideHighlightAsync(new() { Selector = selector }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    public ILocator Locator(string selector, FrameLocatorOptions? options = default)
    {
        return new Locator(this, selector, new()
        {
            HasTextString = options?.HasText ?? options?.HasTextString,
            HasTextRegex = options?.HasTextRegex,
            HasNotTextString = options?.HasNotText ?? options?.HasNotTextString,
            HasNotTextRegex = options?.HasNotTextRegex,
            Has = (Locator?)options?.Has,
            HasNot = (Locator?)options?.HasNot,
        });
    }

    // .NET: "Locator" alone is the method of this class, so the class is Impl.Locator here.
    public ILocator GetByTestId(string testId)
    {
        return Locator(LocatorUtils.GetByTestIdSelector(Impl.Locator.TestIdAttributeName(), testId));
    }

    public ILocator GetByTestId(Regex testId)
    {
        return Locator(LocatorUtils.GetByTestIdSelector(Impl.Locator.TestIdAttributeName(), testId));
    }

    public ILocator GetByAltText(string text, FrameGetByAltTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByAltTextSelector(text, options?.Exact));
    }

    public ILocator GetByAltText(Regex text, FrameGetByAltTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByAltTextSelector(text, options?.Exact));
    }

    public ILocator GetByLabel(string text, FrameGetByLabelOptions? options = default)
    {
        return Locator(LocatorUtils.GetByLabelSelector(text, options?.Exact));
    }

    public ILocator GetByLabel(Regex text, FrameGetByLabelOptions? options = default)
    {
        return Locator(LocatorUtils.GetByLabelSelector(text, options?.Exact));
    }

    public ILocator GetByPlaceholder(string text, FrameGetByPlaceholderOptions? options = default)
    {
        return Locator(LocatorUtils.GetByPlaceholderSelector(text, options?.Exact));
    }

    public ILocator GetByPlaceholder(Regex text, FrameGetByPlaceholderOptions? options = default)
    {
        return Locator(LocatorUtils.GetByPlaceholderSelector(text, options?.Exact));
    }

    public ILocator GetByText(string text, FrameGetByTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTextSelector(text, options?.Exact));
    }

    public ILocator GetByText(Regex text, FrameGetByTextOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTextSelector(text, options?.Exact));
    }

    public ILocator GetByTitle(string text, FrameGetByTitleOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTitleSelector(text, options?.Exact));
    }

    public ILocator GetByTitle(Regex text, FrameGetByTitleOptions? options = default)
    {
        return Locator(LocatorUtils.GetByTitleSelector(text, options?.Exact));
    }

    public ILocator GetByRole(AriaRole role, FrameGetByRoleOptions? options = default)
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

    public IFrameLocator FrameLocator(string? selector = default)
    {
        return new FrameLocator(this, selector == null ? Impl.FrameLocator.AnyFrameSelector : selector);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FocusAsync(string selector, FrameFocusOptions? options = default)
    {
        await _channel.FocusAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> TextContentAsync(string selector, FrameTextContentOptions? options = default)
    {
        string? value = (await _channel.TextContentAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
        return value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerTextAsync(string selector, FrameInnerTextOptions? options = default)
    {
        return (await _channel.InnerTextAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerHTMLAsync(string selector, FrameInnerHTMLOptions? options = default)
    {
        return (await _channel.InnerHTMLAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> GetAttributeAsync(string selector, string name, FrameGetAttributeOptions? options = default)
    {
        string? value = (await _channel.GetAttributeAsync(new() { Selector = selector, Name = name, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
        return value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InputValueAsync(string selector, FrameInputValueOptions? options = default)
    {
        return (await _channel.InputValueAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsCheckedAsync(string selector, FrameIsCheckedOptions? options = default)
    {
        return (await _channel.IsCheckedAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsDisabledAsync(string selector, FrameIsDisabledOptions? options = default)
    {
        return (await _channel.IsDisabledAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEditableAsync(string selector, FrameIsEditableOptions? options = default)
    {
        return (await _channel.IsEditableAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEnabledAsync(string selector, FrameIsEnabledOptions? options = default)
    {
        return (await _channel.IsEnabledAsync(new() { Selector = selector, Strict = options?.Strict }, Timeout(options?.Timeout)).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsHiddenAsync(string selector, FrameIsHiddenOptions? options = default)
    {
        return (await _channel.IsHiddenAsync(new() { Selector = selector, Strict = options?.Strict }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsVisibleAsync(string selector, FrameIsVisibleOptions? options = default)
    {
        return (await _channel.IsVisibleAsync(new() { Selector = selector, Strict = options?.Strict }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HoverAsync(string selector, FrameHoverOptions? options = default)
    {
        await _channel.HoverAsync(
            new()
            {
                Selector = selector,
                Strict = options?.Strict,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Modifiers = options?.Modifiers?.Select(m => m.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    // .NET: the union of the values is six overloads. A single value that is null is the null
    // of upstream, which selects nothing.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, string values, FrameSelectOptionOptions? options = default)
        => await SelectOptionAsync(selector, ElementHandle.ConvertSelectOptionValues(values == null ? null : new[] { values }), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IElementHandle values, FrameSelectOptionOptions? options = default)
        => await SelectOptionAsync(selector, ElementHandle.ConvertSelectOptionValues(values == null ? null : new[] { values }), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, SelectOptionValue values, FrameSelectOptionOptions? options = default)
        => await SelectOptionAsync(selector, ElementHandle.ConvertSelectOptionValues(values == null ? null : new[] { values }), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IEnumerable<string> values, FrameSelectOptionOptions? options = default)
        => await SelectOptionAsync(selector, ElementHandle.ConvertSelectOptionValues(values), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IEnumerable<IElementHandle> values, FrameSelectOptionOptions? options = default)
        => await SelectOptionAsync(selector, ElementHandle.ConvertSelectOptionValues(values), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IEnumerable<SelectOptionValue> values, FrameSelectOptionOptions? options = default)
        => await SelectOptionAsync(selector, ElementHandle.ConvertSelectOptionValues(values), options).ConfigureAwait(false);

    // .NET: "values" is what convertSelectOptionValues() returns. Its options are the ones of
    // the params of ElementHandle.selectOption, another class of the protocol, so they are copied.
    private async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, (List<channels.ElementHandleChannel>? Elements, List<channels.ElementHandleSelectOptionParamsOptions>? Options) values, FrameSelectOptionOptions? options)
    {
        return (await _channel.SelectOptionAsync(
            new()
            {
                Selector = selector,
                Elements = values.Elements,
                Options = values.Options?.Select(o => new channels.FrameSelectOptionParamsOptions { ValueOrLabel = o.ValueOrLabel, Value = o.Value, Label = o.Label, Index = o.Index }).ToList(),
                Force = options?.Force,
                Strict = options?.Strict,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false)).Values;
    }

    // .NET: the union of the files is four overloads, and two of convertInputFiles().
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(string selector, string files, FrameSetInputFilesOptions? options = default)
        => SetInputFilesAsync(selector, context => ElementHandle.ConvertInputFilesAsync(new[] { files }, context), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(string selector, IEnumerable<string> files, FrameSetInputFilesOptions? options = default)
        => SetInputFilesAsync(selector, context => ElementHandle.ConvertInputFilesAsync(files, context), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(string selector, FilePayload files, FrameSetInputFilesOptions? options = default)
        => SetInputFilesAsync(selector, context => ElementHandle.ConvertInputFilesAsync(new[] { files }, context), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(string selector, IEnumerable<FilePayload> files, FrameSetInputFilesOptions? options = default)
        => SetInputFilesAsync(selector, context => ElementHandle.ConvertInputFilesAsync(files, context), options);

    // .NET: the body makes more than one call, so it is wrapped, see docs/threading.md. The
    // payloads are the ones of the params of ElementHandle.setInputFiles, another class of the
    // protocol, so they are copied.
    private Task SetInputFilesAsync(string selector, Func<BrowserContext, Task<SetInputFilesFiles>> convertInputFiles, FrameSetInputFilesOptions? options) => RunOnDispatcherAsync(async () =>
    {
        var converted = await convertInputFiles((BrowserContext)Page.Context).ConfigureAwait(false);
        await _channel.SetInputFilesAsync(
            new()
            {
                Selector = selector,
                Payloads = converted.Payloads?.Select(p => new channels.FrameSetInputFilesParamsPayloads { Name = p.Name, MimeType = p.MimeType, Buffer = p.Buffer }).ToList(),
                LocalDirectory = converted.LocalDirectory,
                DirectoryStream = converted.DirectoryStream,
                LocalPaths = converted.LocalPaths,
                Streams = converted.Streams,
                Strict = options?.Strict,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TypeAsync(string selector, string text, FrameTypeOptions? options = default)
    {
        await _channel.TypeAsync(new() { Selector = selector, Text = text, Strict = options?.Strict, Delay = options?.Delay.ToDouble() }, Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PressAsync(string selector, string key, FramePressOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        bool? noWaitAfter = options?.NoWaitAfter;
#pragma warning restore CS0612, CS0618
        await _channel.PressAsync(new() { Selector = selector, Key = key, Strict = options?.Strict, Delay = options?.Delay.ToDouble(), NoWaitAfter = noWaitAfter }, Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task CheckAsync(string selector, FrameCheckOptions? options = default)
    {
        await _channel.CheckAsync(
            new()
            {
                Selector = selector,
                Strict = options?.Strict,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task UncheckAsync(string selector, FrameUncheckOptions? options = default)
    {
        await _channel.UncheckAsync(
            new()
            {
                Selector = selector,
                Strict = options?.Strict,
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetCheckedAsync(string selector, bool checkedState, FrameSetCheckedOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        bool? noWaitAfter = options?.NoWaitAfter;
        if (checkedState)
        {
            await CheckAsync(selector, new() { Force = options?.Force, NoWaitAfter = noWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
        }
        else
        {
            await UncheckAsync(selector, new() { Force = options?.Force, NoWaitAfter = noWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
        }
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForTimeoutAsync(float timeout)
    {
        await _channel.WaitForTimeoutAsync(new() { WaitTimeout = timeout.ToDouble() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    // .NET: no "polling" option that is 'raf' or a number: PollingInterval is the number.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IJSHandle> WaitForFunctionAsync(string expression, object? arg = default, FrameWaitForFunctionOptions? options = default)
    {
        var result = await _channel.WaitForFunctionAsync(
            new()
            {
                PollingInterval = options?.PollingInterval.ToDouble(),
                Expression = expression,
                Arg = JSHandle.SerializeArgument(arg),
            },
            Timeout(options?.Timeout)).ConfigureAwait(false);
        return JSHandle.From(result.Handle!);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> TitleAsync()
    {
        return (await _channel.TitleAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    internal Task<ExpectResult> ExpectAsync(string expression, FrameExpectOptions options)
    {
        // .NET: no signal, .NET has no cancellation.
        double timeout = options.Timeout;
        string? title = options.Title;
        return WrapApiCallAsync(
            async () =>
            {
                var @params = new channels.FrameExpectParams
                {
                    Expression = expression,
                    Selector = options.Selector,
                    ExpressionArg = options.ExpressionArg,
                    Pseudo = options.Pseudo,
                    ExpectedText = options.ExpectedText,
                    ExpectedNumber = options.ExpectedNumber,
                    UseInnerText = options.UseInnerText,
                    IsNot = options.IsNot,
                };
                @params.ExpectedValue = JSHandle.SerializeArgument(options.ExpectedValue);
                try
                {
                    await _channel.ExpectAsync(@params, new() { Signal = null, Timeout = timeout }).ConfigureAwait(false);
                    return new ExpectResult { Matches = !@params.IsNot };
                }
                catch (Exception e)
                {
                    // .NET: no AbortError. TimeoutError is a PlaywrightError upstream, and
                    // System.TimeoutException is not a PlaywrightException.
                    if (e is not PlaywrightException && e is not TimeoutException)
                    {
                        throw;
                    }
                    // .NET: a call that the closing connection failed has no details. Upstream
                    // fails with a TypeError there.
                    if (_connection.ErrorDetails(e, _type, "expect") is not channels.FrameExpectErrorDetails details)
                    {
                        throw;
                    }
                    var received = details.Received != null
                        ? new ExpectReceived
                        {
                            Value = details.Received.Value != null ? JSHandle.ParseResult<object>(details.Received.Value) : null,
                            AriaSnapshot = details.Received.AriaSnapshot,
                        }
                        : null;
                    var customErrorMessage = details.CustomErrorMessage ?? (Errors.IsTargetClosedError(e) ? e.Message : null);
                    return new ExpectResult
                    {
                        Matches = @params.IsNot,
                        Received = received,
                        Log = e.Data[Connection.LogDataKey] as string[],
                        TimedOut = details.TimedOut,
                        ErrorMessage = !string.IsNullOrEmpty(customErrorMessage) ? "Error: " + customErrorMessage : null,
                    };
                }
            },
            new() { Title = title });
    }

    internal static string VerifyLoadState(string name, string waitUntil)
    {
        if (waitUntil == "networkidle0")
        {
            waitUntil = "networkidle";
        }
        if (!_lifecycleEvents.Contains(waitUntil))
        {
            throw new PlaywrightException($"{name}: expected one of (load|domcontentloaded|networkidle|commit)");
        }
        return waitUntil;
    }
}

// .NET: the options of _drop(), "Omit<channels.FrameDropOptions, 'payloads' | 'localPaths' | 'streams' | 'data'> & TimeoutOptions".
internal class FrameDropOptions
{
    public bool? Strict { get; set; }

    public Position? Position { get; set; }

    public float? Timeout { get; set; }
}

// .NET: the options of _expect(), "Omit<channels.FrameExpectParams, 'expression'> & { timeout, title }".
// ExpectedValue is the value as the caller has it, _expect() serializes it. There is no signal.
internal class FrameExpectOptions
{
    public string? Selector { get; set; }

    public object? ExpressionArg { get; set; }

    // 'before' | 'after'
    public string? Pseudo { get; set; }

    public List<channels.ExpectedTextValue>? ExpectedText { get; set; }

    public double? ExpectedNumber { get; set; }

    public object? ExpectedValue { get; set; }

    public bool? UseInnerText { get; set; }

    public bool IsNot { get; set; }

    public double Timeout { get; set; }

    public string? Title { get; set; }
}

internal class ExpectReceived
{
    public object? Value { get; set; }

    public string? AriaSnapshot { get; set; }
}

internal class ExpectResult
{
    public bool Matches { get; set; }

    public ExpectReceived? Received { get; set; }

    public string[]? Log { get; set; }

    public bool? TimedOut { get; set; }

    public string? ErrorMessage { get; set; }
}
