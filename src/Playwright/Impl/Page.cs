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
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/page.ts.
// .NET: no PDFOptions, the width, the height and the margins of PagePdfOptions are strings.
// No ExpectScreenshotOptions and no _expectScreenshot(): .NET has no toHaveScreenshot().

// .NET: a member of this class has the name of a class when the API says so: the method Frame(),
// the event Worker. An expression that needs such a class names it with its namespace: Impl.Frame.From().
internal class Page : ChannelOwner<channels.PageChannel, channels.PageInitializer>, IPage
{
    private readonly BrowserContext _browserContext;
    internal BrowserContext? _ownedContext;

    private readonly Frame _mainFrame;
    private List<Frame> _frames = new();
    internal List<Worker> _workers = new();
    private bool _closed;
    internal readonly LongStandingScope _closedOrCrashedScope;
    private PageViewportSizeResult? _viewportSize;
    internal List<RouteHandler> _routes = new();
    internal List<WebSocketRouteHandler> _webSocketRoutes = new();

    // .NET: no coverage.
    public IKeyboard Keyboard { get; }

    public IMouse Mouse { get; }

    public IAPIRequestContext APIRequest { get; }

    public ITouchscreen Touchscreen { get; }

    public IClock Clock { get; }

    public IScreencast Screencast { get; }

    public IWebStorage LocalStorage { get; }

    public IWebStorage SessionStorage { get; }

    public IWebMCP Webmcp { get; }

    // .NET: a binding is a delegate whose first parameter is a BindingSource, see BindingCall.CallAsync().
    internal readonly Dictionary<string, Delegate> _bindings = new();
    internal readonly TimeoutSettings _timeoutSettings;
    private readonly Video _video;
    internal readonly Page? _opener;
    private string? _closeReason;
    internal bool _closeWasCalled;
    private List<HarRouter> _harRouters = new();

    private readonly Dictionary<int, LocatorHandler> _locatorHandlers = new();

    // .NET: no _evaluateCallbacks, there is no "exposeFunctions" option.
    private class LocatorHandler
    {
        public required Locator Locator { get; set; }

        public required Func<ILocator, Task> Handler { get; set; }

        public int? Times { get; set; }
    }

    internal static Page From(channels.PageChannel page)
    {
        return (Page)page._object!;
    }

    internal static Page? FromNullable(channels.PageChannel? page)
    {
        return page != null ? From(page) : null;
    }

    internal Page(ChannelOwner parent, string type, string guid, channels.PageInitializer initializer) : base(parent, type, guid, initializer)
    {
        _closedOrCrashedScope = new LongStandingScope(_connection.Dispatcher);
        _instrumentation.OnPage(this);
        _browserContext = (BrowserContext)parent;
        _timeoutSettings = new TimeoutSettings(_browserContext._timeoutSettings);

        Keyboard = new Keyboard(this);
        Mouse = new Mouse(this);
        APIRequest = _browserContext.APIRequest;
        Touchscreen = new Touchscreen(this);
        Clock = _browserContext.Clock;
        LocalStorage = new WebStorage(this, "local");
        SessionStorage = new WebStorage(this, "session");

        _mainFrame = Impl.Frame.From(initializer.MainFrame);
        _mainFrame._page = this;
        Webmcp = _mainFrame.Webmcp;
        CopyOnWrite.Add(ref _frames, _mainFrame);
        _viewportSize = initializer.ViewportSize != null ? new() { Width = initializer.ViewportSize.Width, Height = initializer.ViewportSize.Height } : null;
        _closed = initializer.IsClosed;
        _opener = FromNullable(initializer.Opener);
        _video = new Video(_connection, initializer.Video != null ? Artifact.From(initializer.Video) : null);
        Screencast = new Screencast(this);

        // .NET: the handler of an event of the channel returns nothing, so the task of an async
        // handler is dropped, as its promise is upstream.
        _channel.BindingCall += e => _ = OnBindingAsync(BindingCall.From(e.Binding));
        _channel.Close += _ => OnClose();
        _channel.Crash += _ => OnCrash();
        _channel.Download += e =>
        {
            var artifactObject = Artifact.From(e.Artifact);
            var download = new Download(this, e.Url, e.SuggestedFilename, artifactObject);
            Download?.Invoke(this, download);
            _browserContext.EmitDownload(download);
        };
        _channel.FileChooser += e => _fileChooserImpl?.Invoke(this, new FileChooser(this, ElementHandle.From(e.Element), e.IsMultiple));
        _channel.FrameAttached += e => OnFrameAttached(Impl.Frame.From(e.Frame));
        _channel.FrameDetached += e => OnFrameDetached(Impl.Frame.From(e.Frame));
        _channel.LocatorHandlerTriggered += e => _ = OnLocatorHandlerTriggeredAsync(e.Uid);
        _channel.Route += e => _ = OnRouteAsync(Route.From(e.Route));
        _channel.WebSocketRoute += e => _ = OnWebSocketRouteAsync(WebSocketRoute.From(e.WebSocketRoute));
        _channel.ViewportSizeChanged += e => _viewportSize = e.ViewportSize != null ? new() { Width = e.ViewportSize.Width, Height = e.ViewportSize.Height } : null;
        _channel.WebSocket += e => WebSocket?.Invoke(this, Impl.WebSocket.From(e.WebSocket));
        _channel.WebmcpToolsUpdated += e => Impl.Frame.From(e.Frame).Webmcp.EmitToolsUpdated();
        _channel.Worker += e => OnWorker(Impl.Worker.From(e.Worker));

        EventHandler<IPage>? onClose = null;
        onClose = (_, _) =>
        {
            Close -= onClose;
            _closedOrCrashedScope.Close(CloseErrorWithReason());
        };
        Close += onClose;
        EventHandler<IPage>? onCrash = null;
        onCrash = (_, _) =>
        {
            Crash -= onCrash;
            _closedOrCrashedScope.Close(new TargetClosedException());
        };
        Crash += onCrash;

        SetEventToSubscriptionMapping(new()
        {
            [Events.Page.Console.Name] = "console",
            [Events.Page.ConsoleWithoutArgs.Name] = "consoleText",
            [Events.Page.Dialog.Name] = "dialog",
            [Events.Page.DialogClosed.Name] = "dialogClosed",
            [Events.Page.Request.Name] = "request",
            [Events.Page.Response.Name] = "response",
            [Events.Page.RequestFinished.Name] = "requestFinished",
            [Events.Page.RequestFailed.Name] = "requestFailed",
            [Events.Page.FileChooser.Name] = "fileChooser",
            [Events.WebMCP.ToolsUpdated.Name] = "webmcpToolsUpdated",
        });
    }

    public event EventHandler<IPage>? Close;

    public event EventHandler<IPage>? Crash;

    private EventHandler<IConsoleMessage>? _consoleImpl;

    public event EventHandler<IConsoleMessage> Console
    {
        add => UpdateEventHandler(Events.Page.Console, ref _consoleImpl, value, true);
        remove => UpdateEventHandler(Events.Page.Console, ref _consoleImpl, value, false);
    }

    // .NET: the omitArgs option is a separate event in the .NET API.
    private EventHandler<IConsoleMessage>? _consoleWithoutArgsImpl;

    public event EventHandler<IConsoleMessage> ConsoleWithoutArgs
    {
        add => UpdateEventHandler(Events.Page.ConsoleWithoutArgs, ref _consoleWithoutArgsImpl, value, true);
        remove => UpdateEventHandler(Events.Page.ConsoleWithoutArgs, ref _consoleWithoutArgsImpl, value, false);
    }

    private EventHandler<IDialog>? _dialogImpl;

    public event EventHandler<IDialog> Dialog
    {
        add => UpdateEventHandler(Events.Page.Dialog, ref _dialogImpl, value, true);
        remove => UpdateEventHandler(Events.Page.Dialog, ref _dialogImpl, value, false);
    }

    private EventHandler<IDialog>? _dialogClosedImpl;

    public event EventHandler<IDialog> DialogClosed
    {
        add => UpdateEventHandler(Events.Page.DialogClosed, ref _dialogClosedImpl, value, true);
        remove => UpdateEventHandler(Events.Page.DialogClosed, ref _dialogClosedImpl, value, false);
    }

    public event EventHandler<IDownload>? Download;

    private EventHandler<IFileChooser>? _fileChooserImpl;

    public event EventHandler<IFileChooser> FileChooser
    {
        add => UpdateEventHandler(Events.Page.FileChooser, ref _fileChooserImpl, value, true);
        remove => UpdateEventHandler(Events.Page.FileChooser, ref _fileChooserImpl, value, false);
    }

    public event EventHandler<IPage>? DOMContentLoaded;

    public event EventHandler<string>? PageError;

    private EventHandler<IRequest>? _requestImpl;

    public event EventHandler<IRequest> Request
    {
        add => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, true);
        remove => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, false);
    }

    private EventHandler<IResponse>? _responseImpl;

    public event EventHandler<IResponse> Response
    {
        add => UpdateEventHandler(Events.Page.Response, ref _responseImpl, value, true);
        remove => UpdateEventHandler(Events.Page.Response, ref _responseImpl, value, false);
    }

    private EventHandler<IRequest>? _requestFailedImpl;

    public event EventHandler<IRequest> RequestFailed
    {
        add => UpdateEventHandler(Events.Page.RequestFailed, ref _requestFailedImpl, value, true);
        remove => UpdateEventHandler(Events.Page.RequestFailed, ref _requestFailedImpl, value, false);
    }

    private EventHandler<IRequest>? _requestFinishedImpl;

    public event EventHandler<IRequest> RequestFinished
    {
        add => UpdateEventHandler(Events.Page.RequestFinished, ref _requestFinishedImpl, value, true);
        remove => UpdateEventHandler(Events.Page.RequestFinished, ref _requestFinishedImpl, value, false);
    }

    public event EventHandler<IFrame>? FrameAttached;

    public event EventHandler<IFrame>? FrameDetached;

    public event EventHandler<IFrame>? FrameNavigated;

    public event EventHandler<IPage>? Load;

    public event EventHandler<IPage>? Popup;

    public event EventHandler<IWebSocket>? WebSocket;

    public event EventHandler<IWorker>? Worker;

    // .NET: "page.emit(Events.Page.Xxx, ...)" of browserContext.ts and frame.ts.
    internal void EmitConsole(IConsoleMessage? consoleMessage, IConsoleMessage messageWithoutArgs)
    {
        if (consoleMessage != null)
        {
            _consoleImpl?.Invoke(this, consoleMessage);
        }
        _consoleWithoutArgsImpl?.Invoke(this, messageWithoutArgs);
    }

    // .NET: returns whether the event has listeners, as emit() does upstream.
    internal bool EmitDialog(IDialog dialog)
    {
        var listeners = _dialogImpl;
        listeners?.Invoke(this, dialog);
        return listeners != null;
    }

    internal void EmitDialogClosed(IDialog dialog) => _dialogClosedImpl?.Invoke(this, dialog);

    internal void EmitDOMContentLoaded(IPage page) => DOMContentLoaded?.Invoke(this, page);

    internal void EmitPageError(string error) => PageError?.Invoke(this, error);

    internal void EmitRequest(IRequest request) => _requestImpl?.Invoke(this, request);

    internal void EmitResponse(IResponse response) => _responseImpl?.Invoke(this, response);

    internal void EmitRequestFailed(IRequest request) => _requestFailedImpl?.Invoke(this, request);

    internal void EmitRequestFinished(IRequest request) => _requestFinishedImpl?.Invoke(this, request);

    internal void EmitFrameNavigated(IFrame frame) => FrameNavigated?.Invoke(this, frame);

    internal void EmitLoad(IPage page) => Load?.Invoke(this, page);

    internal void EmitPopup(IPage page) => Popup?.Invoke(this, page);

    private void OnFrameAttached(Frame frame)
    {
        frame._page = this;
        CopyOnWrite.Add(ref _frames, frame);
        // .NET: _childFrames is a Set upstream, and the constructor of Frame has added the frame already.
        if (frame._parentFrame != null && !frame._parentFrame._childFrames.Contains(frame))
        {
            CopyOnWrite.Add(ref frame._parentFrame._childFrames, frame);
        }
        FrameAttached?.Invoke(this, frame);
        _browserContext.EmitFrameAttached(frame);
    }

    private void OnFrameDetached(Frame frame)
    {
        CopyOnWrite.Remove(ref _frames, frame);
        frame._detached = true;
        if (frame._parentFrame != null)
        {
            CopyOnWrite.Remove(ref frame._parentFrame._childFrames, frame);
        }
        FrameDetached?.Invoke(this, frame);
        _browserContext.EmitFrameDetached(frame);
    }

    private async Task OnRouteAsync(Route route)
    {
        route._context = _browserContext;
        var routeHandlers = _routes;
        foreach (var routeHandler in routeHandlers.ToArray())
        {
            // If the page was closed we stall all requests right away.
            if (_closeWasCalled || _browserContext.IsClosed)
            {
                return;
            }
            if (!routeHandler.Matches(route.Request.Url))
            {
                continue;
            }
            int index = _routes.IndexOf(routeHandler);
            if (index == -1)
            {
                continue;
            }
            if (routeHandler.WillExpire())
            {
                _routes.RemoveAt(index);
            }
            bool handled = await routeHandler.HandleAsync(route).ConfigureAwait(false);
            await _connection.Dispatcher.SwitchTo();
            // unrouteAll() replaces _routes and updates interception after waiting for handlers.
            if (routeHandlers == _routes && _routes.Count == 0)
            {
                DisableInterceptionAsync().IgnoreException();
            }
            if (handled)
            {
                return;
            }
        }

        await _browserContext.OnRouteAsync(route).ConfigureAwait(false);
    }

    private async Task OnWebSocketRouteAsync(WebSocketRoute webSocketRoute)
    {
        var routeHandler = _webSocketRoutes.Find(route => route.Matches(webSocketRoute.Url));
        if (routeHandler != null)
        {
            await routeHandler.HandleAsync(webSocketRoute).ConfigureAwait(false);
        }
        else
        {
            await _browserContext.OnWebSocketRouteAsync(webSocketRoute).ConfigureAwait(false);
        }
    }

    internal async Task OnBindingAsync(BindingCall bindingCall)
    {
        if (_bindings.TryGetValue(bindingCall._initializer.Name, out var func))
        {
            await bindingCall.CallAsync(func).ConfigureAwait(false);
            return;
        }
        await _browserContext.OnBindingAsync(bindingCall).ConfigureAwait(false);
    }

    internal void OnWorker(Worker worker)
    {
        CopyOnWrite.Add(ref _workers, worker);
        worker._page = this;
        Worker?.Invoke(this, worker);
    }

    internal void OnClose()
    {
        _closed = true;
        CopyOnWrite.Remove(ref _browserContext._pages, this);
        DisposeHarRouters();
        Close?.Invoke(this, this);
        _browserContext.EmitPageClose(this);
    }

    private void OnCrash()
    {
        Crash?.Invoke(this, this);
    }

    public IBrowserContext Context => _browserContext;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IPage?> OpenerAsync()
    {
        if (_opener == null || _opener.IsClosed)
        {
            return Task.FromResult<IPage?>(null);
        }
        return Task.FromResult<IPage?>(_opener);
    }

    public IFrame MainFrame => _mainFrame;

    public IFrame? Frame(string name)
    {
        return Frame(name, null);
    }

    public IFrame? FrameByUrl(string url)
    {
        return Frame(null, new() { Glob = url });
    }

    public IFrame? FrameByUrl(Regex url)
    {
        return Frame(null, new() { RegExp = url });
    }

    public IFrame? FrameByUrl(Func<string, bool> url)
    {
        return Frame(null, new() { Function = url });
    }

    // .NET: frameSelector of upstream is a name or a url matcher here.
    private Frame? Frame(string? name, URLMatch? url)
    {
        if (string.IsNullOrEmpty(name) && (url == null || (string.IsNullOrEmpty(url.Glob) && url.RegExp == null && url.Function == null)))
        {
            throw new PlaywrightException("Either name or url matcher should be specified");
        }
        return _frames.Find(f =>
        {
            if (!string.IsNullOrEmpty(name))
            {
                return f.Name == name;
            }
            return UrlMatch.UrlMatches(_browserContext._options.BaseURL, f.Url, url);
        });
    }

    public IReadOnlyList<IFrame> Frames => _frames;

    public void SetDefaultNavigationTimeout(float timeout)
    {
        _timeoutSettings.SetDefaultNavigationTimeout(timeout);
    }

    public void SetDefaultTimeout(float timeout)
    {
        _timeoutSettings.SetDefaultTimeout(timeout);
    }

    public IVideo? Video
    {
        get
        {
            // Note: we are creating Video object lazily, because we do not know
            // BrowserContextOptions when constructing the page - it is assigned
            // too late during launchPersistentContext.
            if (_browserContext._options.RecordVideo == null)
            {
                return null;
            }
            return _video;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ILocator> PickLocatorAsync()
    {
        var result = await _channel.PickLocatorAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return Locator(result.Selector);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task CancelPickLocatorAsync()
    {
        await _channel.CancelPickLocatorAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HideHighlightAsync()
    {
        await _channel.HideHighlightAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle?> QuerySelectorAsync(string selector, PageQuerySelectorOptions? options = default)
    {
        return await _mainFrame.QuerySelectorAsync(selector, new() { Strict = options?.Strict }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle?> WaitForSelectorAsync(string selector, PageWaitForSelectorOptions? options = default)
    {
        return await _mainFrame.WaitForSelectorAsync(selector, new() { State = options?.State, Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DispatchEventAsync(string selector, string type, object? eventInit = default, PageDispatchEventOptions? options = default)
    {
        await _mainFrame.DispatchEventAsync(selector, type, eventInit, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    // .NET: no assertMaxArguments(), here and below: a method takes one argument.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = default)
    {
        return await _mainFrame.EvaluateHandleAsync(expression, arg).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvalOnSelectorAsync<T>(string selector, string expression, object? arg = default, PageEvalOnSelectorOptions? options = default)
    {
        return await _mainFrame.EvalOnSelectorAsync<T>(selector, expression, arg, new() { Strict = options?.Strict }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvalOnSelectorAsync(string selector, string expression, object? arg = default, PageEvalOnSelectorOptions? options = default)
        => EvalOnSelectorAsync<JsonElement?>(selector, expression, arg, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvalOnSelectorAllAsync<T>(string selector, string expression, object? arg = default)
    {
        return await _mainFrame.EvalOnSelectorAllAsync<T>(selector, expression, arg).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvalOnSelectorAllAsync(string selector, string expression, object? arg = default)
        => EvalOnSelectorAllAsync<JsonElement?>(selector, expression, arg);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<IElementHandle>> QuerySelectorAllAsync(string selector)
    {
        return await _mainFrame.QuerySelectorAllAsync(selector).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle> AddScriptTagAsync(PageAddScriptTagOptions? options = default)
    {
        return await _mainFrame.AddScriptTagAsync(new() { Content = options?.Content, Path = options?.Path, Type = options?.Type, Url = options?.Url }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle> AddStyleTagAsync(PageAddStyleTagOptions? options = default)
    {
        return await _mainFrame.AddStyleTagAsync(new() { Content = options?.Content, Path = options?.Path, Url = options?.Url }).ConfigureAwait(false);
    }

    // .NET: "binding" is "(source, ...args) => callback(...args)" of upstream. The overloads below
    // make it, because the types of the arguments are in their signature.
    private Task<IAsyncDisposable> ExposeFunctionAsync(string name, Delegate binding) => RunOnDispatcherAsync<IAsyncDisposable>(async () =>
    {
        var result = await _channel.ExposeBindingAsync(new() { Name = name }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        _bindings[name] = binding;
        return DisposableObject.From(result.Disposable);
    });

    // .NET: the cast picks the method above, and not an overload with a type argument for BindingSource.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeFunctionAsync(string name, Action callback)
        => ExposeFunctionAsync(name, (Delegate)((BindingSource _) => callback()));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeFunctionAsync<T>(string name, Action<T> callback)
        => ExposeFunctionAsync(name, (Delegate)((BindingSource _, T t) => callback(t)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeFunctionAsync<TResult>(string name, Func<TResult> callback)
        => ExposeFunctionAsync(name, (Delegate)((BindingSource _) => callback()));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeFunctionAsync<T, TResult>(string name, Func<T, TResult> callback)
        => ExposeFunctionAsync(name, (Delegate)((BindingSource _, T t) => callback(t)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeFunctionAsync<T1, T2, TResult>(string name, Func<T1, T2, TResult> callback)
        => ExposeFunctionAsync(name, (Delegate)((BindingSource _, T1 t1, T2 t2) => callback(t1, t2)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeFunctionAsync<T1, T2, T3, TResult>(string name, Func<T1, T2, T3, TResult> callback)
        => ExposeFunctionAsync(name, (Delegate)((BindingSource _, T1 t1, T2 t2, T3 t3) => callback(t1, t2, t3)));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeFunctionAsync<T1, T2, T3, T4, TResult>(string name, Func<T1, T2, T3, T4, TResult> callback)
        => ExposeFunctionAsync(name, (Delegate)((BindingSource _, T1 t1, T2 t2, T3 t3, T4 t4) => callback(t1, t2, t3, t4)));

    private Task<IAsyncDisposable> ExposeBindingAsync(string name, Delegate callback) => RunOnDispatcherAsync<IAsyncDisposable>(async () =>
    {
        var result = await _channel.ExposeBindingAsync(new() { Name = name }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        _bindings[name] = callback;
        return DisposableObject.From(result.Disposable);
    });

    // .NET: an Action has no parameter for the source.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync(string name, Action callback)
        => ExposeBindingAsync(name, (Delegate)((BindingSource _) => callback()));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync(string name, Action<BindingSource> callback)
        => ExposeBindingAsync(name, (Delegate)callback);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync<T>(string name, Action<BindingSource, T> callback)
        => ExposeBindingAsync(name, (Delegate)callback);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync<TResult>(string name, Func<BindingSource, TResult> callback)
        => ExposeBindingAsync(name, (Delegate)callback);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync<T, TResult>(string name, Func<BindingSource, T, TResult> callback)
        => ExposeBindingAsync(name, (Delegate)callback);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync<T1, T2, TResult>(string name, Func<BindingSource, T1, T2, TResult> callback)
        => ExposeBindingAsync(name, (Delegate)callback);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync<T1, T2, T3, TResult>(string name, Func<BindingSource, T1, T2, T3, TResult> callback)
        => ExposeBindingAsync(name, (Delegate)callback);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> ExposeBindingAsync<T1, T2, T3, T4, TResult>(string name, Func<BindingSource, T1, T2, T3, T4, TResult> callback)
        => ExposeBindingAsync(name, (Delegate)callback);

    // .NET: no _exposeCallbackBinding(), _exposeEvaluateCallback() and _eraseEvaluateCallbacks(),
    // there is no "exposeFunctions" option.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetExtraHTTPHeadersAsync(IEnumerable<KeyValuePair<string, string>> headers)
    {
        Network.ValidateHeaders(headers);
        await _channel.SetExtraHTTPHeadersAsync(new() { Headers = Headers.HeadersObjectToArray(headers) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    public string Url => _mainFrame.Url;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> ContentAsync(PageContentOptions? options = default)
    {
        return await _mainFrame.ContentAsync(new() { IncludeShadow = options?.IncludeShadow }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetContentAsync(string html, PageSetContentOptions? options = default)
    {
        await _mainFrame.SetContentAsync(html, new() { Timeout = options?.Timeout, WaitUntil = options?.WaitUntil }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> GotoAsync(string url, PageGotoOptions? options = default)
    {
        return await _mainFrame.GotoAsync(url, new() { Referer = options?.Referer, Timeout = options?.Timeout, WaitUntil = options?.WaitUntil }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> ReloadAsync(PageReloadOptions? options = default)
    {
        string waitUntil = Impl.Frame.VerifyLoadState("waitUntil", options?.WaitUntil == null ? "load" : options.WaitUntil.Value.ToValueString());
        return Impl.Response.FromNullable((await _channel.ReloadAsync(new() { WaitUntil = waitUntil }, _timeoutSettings.NavigationTimeout(options?.Timeout)).ConfigureAwait(false)).Response);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task AddLocatorHandlerAsync(ILocator locator, Func<ILocator, Task> handler, PageAddLocatorHandlerOptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        var locatorImpl = (Locator)locator;
        if (locatorImpl._frame != _mainFrame)
        {
            throw new PlaywrightException("Locator must belong to the main frame of this page");
        }
        if (options?.Times == 0)
        {
            return;
        }
        var result = await _channel.RegisterLocatorHandlerAsync(new() { Selector = locatorImpl.SelectorForQuery(), NoWaitAfter = options?.NoWaitAfter }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        _locatorHandlers[result.Uid] = new() { Locator = locatorImpl, Handler = handler, Times = options?.Times };
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task AddLocatorHandlerAsync(ILocator locator, Func<Task> handler, PageAddLocatorHandlerOptions? options = default)
        => AddLocatorHandlerAsync(locator, _ => handler(), options);

    private async Task OnLocatorHandlerTriggeredAsync(int uid)
    {
        bool remove = false;
        try
        {
            _locatorHandlers.TryGetValue(uid, out var handler);
            if (handler != null && handler.Times != 0)
            {
                if (handler.Times != null)
                {
                    handler.Times--;
                }
                try
                {
                    await handler.Handler(handler.Locator).ConfigureAwait(false);
                }
                finally
                {
                    await _connection.Dispatcher.SwitchTo();
                }
            }
            remove = handler?.Times == 0;
        }
        finally
        {
            if (remove)
            {
                _locatorHandlers.Remove(uid);
            }
            _channel.ResolveLocatorHandlerNoReplyAsync(new() { Uid = uid, Remove = remove }, TimeoutSettings.NoTimeout).IgnoreException();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task RemoveLocatorHandlerAsync(ILocator locator) => WrapApiCallAsync(async () =>
    {
        // .NET: a dictionary can not be changed while it is enumerated, so this goes over a copy.
        foreach (var entry in _locatorHandlers.ToArray())
        {
            int uid = entry.Key;
            var data = entry.Value;
            if (data.Locator.EqualsInternal((Locator)locator))
            {
                _locatorHandlers.Remove(uid);
                try
                {
                    await _channel.UnregisterLocatorHandlerAsync(new() { Uid = uid }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
                }
                catch (Exception)
                {
                }
            }
        }
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForLoadStateAsync(LoadState? state = default, PageWaitForLoadStateOptions? options = default)
    {
        await _mainFrame.WaitForLoadStateAsync(state, new() { Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> WaitForNavigationAsync(PageWaitForNavigationOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        return await _mainFrame.WaitForNavigationAsync(new() { Timeout = options?.Timeout, Url = options?.Url, UrlFunc = options?.UrlFunc, UrlRegex = options?.UrlRegex, UrlString = options?.UrlString, WaitUntil = options?.WaitUntil }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> RunAndWaitForNavigationAsync(Func<Task> action, PageRunAndWaitForNavigationOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        return await _mainFrame.RunAndWaitForNavigationAsync(action, new() { Timeout = options?.Timeout, Url = options?.Url, UrlFunc = options?.UrlFunc, UrlRegex = options?.UrlRegex, UrlString = options?.UrlString, WaitUntil = options?.WaitUntil }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForURLAsync(string url, PageWaitForURLOptions? options = default)
    {
        await _mainFrame.WaitForURLAsync(url, new() { Timeout = options?.Timeout, WaitUntil = options?.WaitUntil }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForURLAsync(Regex url, PageWaitForURLOptions? options = default)
    {
        await _mainFrame.WaitForURLAsync(url, new() { Timeout = options?.Timeout, WaitUntil = options?.WaitUntil }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForURLAsync(Func<string, bool> url, PageWaitForURLOptions? options = default)
    {
        await _mainFrame.WaitForURLAsync(url, new() { Timeout = options?.Timeout, WaitUntil = options?.WaitUntil }).ConfigureAwait(false);
    }

    // .NET: urlOrPredicate of upstream is a url matcher or a predicate here, and "action" is the
    // action of RunAndWaitForRequestAsync().
    private Task<IRequest> WaitForRequestAsync(URLMatch? url, Func<IRequest, bool>? urlPredicate, float? timeout, Func<Task>? action = null) => WrapApiCallAsync(async () =>
    {
        Func<IRequest, bool> predicate = request =>
        {
            if (url != null)
            {
                return UrlMatch.UrlMatches(_browserContext._options.BaseURL, request.Url, url);
            }
            return urlPredicate!(request);
        };
        string? trimmedUrl = TrimUrl(url);
        string? logLine = !string.IsNullOrEmpty(trimmedUrl) ? $"waiting for request {trimmedUrl}" : null;
        return await WaitForEventInternalAsync(Events.Page.Request, predicate, timeout, logLine, action).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> WaitForRequestAsync(string urlOrPredicate, PageWaitForRequestOptions? options = default)
        => WaitForRequestAsync(new URLMatch { Glob = urlOrPredicate }, null, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> WaitForRequestAsync(Regex urlOrPredicate, PageWaitForRequestOptions? options = default)
        => WaitForRequestAsync(new URLMatch { RegExp = urlOrPredicate }, null, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> WaitForRequestAsync(Func<IRequest, bool> urlOrPredicate, PageWaitForRequestOptions? options = default)
        => WaitForRequestAsync(null, urlOrPredicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> RunAndWaitForRequestAsync(Func<Task> action, string urlOrPredicate, PageRunAndWaitForRequestOptions? options = default)
        => WaitForRequestAsync(new URLMatch { Glob = urlOrPredicate }, null, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> RunAndWaitForRequestAsync(Func<Task> action, Regex urlOrPredicate, PageRunAndWaitForRequestOptions? options = default)
        => WaitForRequestAsync(new URLMatch { RegExp = urlOrPredicate }, null, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> RunAndWaitForRequestAsync(Func<Task> action, Func<IRequest, bool> urlOrPredicate, PageRunAndWaitForRequestOptions? options = default)
        => WaitForRequestAsync(null, urlOrPredicate, options?.Timeout, action);

    // .NET: urlOrPredicate of upstream is a url matcher or a predicate here, and "action" is the
    // action of RunAndWaitForResponseAsync().
    private Task<IResponse> WaitForResponseAsync(URLMatch? url, Func<IResponse, bool>? urlPredicate, float? timeout, Func<Task>? action = null) => WrapApiCallAsync(async () =>
    {
        Func<IResponse, bool> predicate = response =>
        {
            if (url != null)
            {
                return UrlMatch.UrlMatches(_browserContext._options.BaseURL, response.Url, url);
            }
            return urlPredicate!(response);
        };
        string? trimmedUrl = TrimUrl(url);
        string? logLine = !string.IsNullOrEmpty(trimmedUrl) ? $"waiting for response {trimmedUrl}" : null;
        return await WaitForEventInternalAsync(Events.Page.Response, predicate, timeout, logLine, action).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse> WaitForResponseAsync(string urlOrPredicate, PageWaitForResponseOptions? options = default)
        => WaitForResponseAsync(new URLMatch { Glob = urlOrPredicate }, null, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse> WaitForResponseAsync(Regex urlOrPredicate, PageWaitForResponseOptions? options = default)
        => WaitForResponseAsync(new URLMatch { RegExp = urlOrPredicate }, null, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse> WaitForResponseAsync(Func<IResponse, bool> urlOrPredicate, PageWaitForResponseOptions? options = default)
        => WaitForResponseAsync(null, urlOrPredicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse> RunAndWaitForResponseAsync(Func<Task> action, string urlOrPredicate, PageRunAndWaitForResponseOptions? options = default)
        => WaitForResponseAsync(new URLMatch { Glob = urlOrPredicate }, null, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse> RunAndWaitForResponseAsync(Func<Task> action, Regex urlOrPredicate, PageRunAndWaitForResponseOptions? options = default)
        => WaitForResponseAsync(new URLMatch { RegExp = urlOrPredicate }, null, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IResponse> RunAndWaitForResponseAsync(Func<Task> action, Func<IResponse, bool> urlOrPredicate, PageRunAndWaitForResponseOptions? options = default)
        => WaitForResponseAsync(null, urlOrPredicate, options?.Timeout, action);

    // .NET: waitForEvent(event, optionsOrPredicate) of upstream is a pair of methods per event in
    // the API, below. "action" is the action of RunAndWaitForXxxAsync().
    private Task<T> WaitForEventAsync<T>(PlaywrightEvent<T> @event, Func<T, bool>? predicate, float? timeout, Func<Task>? action = null) => WrapApiCallAsync(async () =>
    {
        return await WaitForEventInternalAsync(@event, predicate, timeout, $"waiting for event \"{@event.Name}\"", action).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IConsoleMessage> WaitForConsoleMessageAsync(PageWaitForConsoleMessageOptions? options = default)
        => WaitForEventAsync(Events.Page.Console, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IConsoleMessage> RunAndWaitForConsoleMessageAsync(Func<Task> action, PageRunAndWaitForConsoleMessageOptions? options = default)
        => WaitForEventAsync(Events.Page.Console, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IDownload> WaitForDownloadAsync(PageWaitForDownloadOptions? options = default)
        => WaitForEventAsync(Events.Page.Download, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IDownload> RunAndWaitForDownloadAsync(Func<Task> action, PageRunAndWaitForDownloadOptions? options = default)
        => WaitForEventAsync(Events.Page.Download, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IFileChooser> WaitForFileChooserAsync(PageWaitForFileChooserOptions? options = default)
        => WaitForEventAsync(Events.Page.FileChooser, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IFileChooser> RunAndWaitForFileChooserAsync(Func<Task> action, PageRunAndWaitForFileChooserOptions? options = default)
        => WaitForEventAsync(Events.Page.FileChooser, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IPage> WaitForPopupAsync(PageWaitForPopupOptions? options = default)
        => WaitForEventAsync(Events.Page.Popup, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IPage> RunAndWaitForPopupAsync(Func<Task> action, PageRunAndWaitForPopupOptions? options = default)
        => WaitForEventAsync(Events.Page.Popup, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> WaitForRequestFinishedAsync(PageWaitForRequestFinishedOptions? options = default)
        => WaitForEventAsync(Events.Page.RequestFinished, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IRequest> RunAndWaitForRequestFinishedAsync(Func<Task> action, PageRunAndWaitForRequestFinishedOptions? options = default)
        => WaitForEventAsync(Events.Page.RequestFinished, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocket> WaitForWebSocketAsync(PageWaitForWebSocketOptions? options = default)
        => WaitForEventAsync(Events.Page.WebSocket, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocket> RunAndWaitForWebSocketAsync(Func<Task> action, PageRunAndWaitForWebSocketOptions? options = default)
        => WaitForEventAsync(Events.Page.WebSocket, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWorker> WaitForWorkerAsync(PageWaitForWorkerOptions? options = default)
        => WaitForEventAsync(Events.Page.Worker, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWorker> RunAndWaitForWorkerAsync(Func<Task> action, PageRunAndWaitForWorkerOptions? options = default)
        => WaitForEventAsync(Events.Page.Worker, options?.Predicate, options?.Timeout, action);

    internal Exception CloseErrorWithReason()
    {
        return new TargetClosedException(!string.IsNullOrEmpty(_closeReason) ? _closeReason : _browserContext.EffectiveCloseReason());
    }

    // .NET: optionsOrPredicate of upstream is the predicate and the timeout of the options here,
    // and "action" is the action of RunAndWaitForXxxAsync(), see Waiter.WaitForEventAsync().
    private async Task<T> WaitForEventInternalAsync<T>(PlaywrightEvent<T> @event, Func<T, bool>? predicate, float? timeout, string? logLine = null, Func<Task>? action = null)
    {
        var timeoutOptions = _timeoutSettings.Timeout(timeout);
        var waiter = Waiter.CreateForEvent(this, @event.Name);
        if (!string.IsNullOrEmpty(logLine))
        {
            waiter.Log(logLine!);
        }
        waiter.RejectOnTimeout(timeoutOptions, $"Timeout {timeoutOptions.Timeout.ToJsString()}ms exceeded while waiting for event \"{@event.Name}\"");
        if (@event.Name != Events.Page.Crash.Name)
        {
            waiter.RejectOnEvent(this, Events.Page.Crash, new PlaywrightException("Page crashed"));
        }
        if (@event.Name != Events.Page.Close.Name)
        {
            waiter.RejectOnEvent(this, Events.Page.Close, () => CloseErrorWithReason());
        }
        var result = await waiter.WaitForEventAsync(this, @event, predicate, action).ConfigureAwait(false);
        await waiter.WaitForActionAsync().ConfigureAwait(false);
        waiter.Dispose();
        return result;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> GoBackAsync(PageGoBackOptions? options = default)
    {
        string waitUntil = Impl.Frame.VerifyLoadState("waitUntil", options?.WaitUntil == null ? "load" : options.WaitUntil.Value.ToValueString());
        return Impl.Response.FromNullable((await _channel.GoBackAsync(new() { WaitUntil = waitUntil }, _timeoutSettings.NavigationTimeout(options?.Timeout)).ConfigureAwait(false)).Response);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> GoForwardAsync(PageGoForwardOptions? options = default)
    {
        string waitUntil = Impl.Frame.VerifyLoadState("waitUntil", options?.WaitUntil == null ? "load" : options.WaitUntil.Value.ToValueString());
        return Impl.Response.FromNullable((await _channel.GoForwardAsync(new() { WaitUntil = waitUntil }, _timeoutSettings.NavigationTimeout(options?.Timeout)).ConfigureAwait(false)).Response);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task RequestGCAsync()
    {
        await _channel.RequestGCAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    // .NET: the member Null of an enum stands for the null of upstream, which turns the emulation off.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task EmulateMediaAsync(PageEmulateMediaOptions? options = default)
    {
        await _channel.EmulateMediaAsync(
            new()
            {
                Media = options?.Media == Media.Null ? "no-override" : options?.Media.ToValueString(),
                ColorScheme = options?.ColorScheme == ColorScheme.Null ? "no-override" : options?.ColorScheme.ToValueString(),
                ReducedMotion = options?.ReducedMotion == ReducedMotion.Null ? "no-override" : options?.ReducedMotion.ToValueString(),
                ForcedColors = options?.ForcedColors == ForcedColors.Null ? "no-override" : options?.ForcedColors.ToValueString(),
                Contrast = options?.Contrast == Contrast.Null ? "no-override" : options?.Contrast.ToValueString(),
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetViewportSizeAsync(int width, int height) => RunOnDispatcherAsync(async () =>
    {
        _viewportSize = new() { Width = width, Height = height };
        await _channel.SetViewportSizeAsync(new() { ViewportSize = new() { Width = width, Height = height } }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    });

    public PageViewportSizeResult? ViewportSize => _viewportSize;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvaluateAsync<T>(string expression, object? arg = default)
    {
        return await _mainFrame.EvaluateAsync<T>(expression, arg).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvaluateAsync(string expression, object? arg = default)
        => EvaluateAsync<JsonElement?>(expression, arg);

    // .NET: no "exposeFunctions" option, so there is no assertEvaluateOptions() and no
    // addInitScriptWithExposedFunctions().
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IAsyncDisposable> AddInitScriptAsync(string? script = default, string? scriptPath = default)
    {
        string source = await ClientHelper.EvaluationScriptAsync(script, scriptPath).ConfigureAwait(false);
        return DisposableObject.From((await _channel.AddInitScriptAsync(new() { Source = source }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Disposable);
    }

    // .NET: the handler is an Action<IRoute> or a Func<IRoute, Task>, see RouteHandler.
    internal Task<IAsyncDisposable> RouteAsync(URLMatch url, Delegate handler, PageRouteOptions? options = default) => WrapApiCallAsync<IAsyncDisposable>(
        async () =>
        {
            _routes.Insert(0, new RouteHandler(_browserContext._options.BaseURL, url, handler, options?.Times));
            await UpdateInterceptionPatternsAsync().ConfigureAwait(false);
            return new DisposableStub(() => UnrouteAsync(url, handler));
        },
        new() { Title = "Route requests" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(string url, Action<IRoute> handler, PageRouteOptions? options = default)
        => RouteAsync(new URLMatch { Glob = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Regex url, Action<IRoute> handler, PageRouteOptions? options = default)
        => RouteAsync(new URLMatch { RegExp = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Func<string, bool> url, Action<IRoute> handler, PageRouteOptions? options = default)
        => RouteAsync(new URLMatch { Function = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(string url, Func<IRoute, Task> handler, PageRouteOptions? options = default)
        => RouteAsync(new URLMatch { Glob = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Regex url, Func<IRoute, Task> handler, PageRouteOptions? options = default)
        => RouteAsync(new URLMatch { RegExp = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Func<string, bool> url, Func<IRoute, Task> handler, PageRouteOptions? options = default)
        => RouteAsync(new URLMatch { Function = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task RouteFromHARAsync(string har, PageRouteFromHAROptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        var localUtils = _connection.LocalUtils();
        if (localUtils == null)
        {
            throw new PlaywrightException("Route from har is not supported in thin clients");
        }
        // .NET: "url" of upstream is three properties of the options.
        URLMatch? url = null;
        if (options?.UrlRegex != null)
        {
            url = new() { RegExp = options.UrlRegex };
        }
        else if (!string.IsNullOrEmpty(options?.UrlString ?? options?.Url))
        {
            url = new() { Glob = options!.UrlString ?? options.Url };
        }
        if (options?.Update == true)
        {
            var handler = await HarRouter.CreateHarUpdateHandlerAsync(
                _browserContext.Tracing,
                har,
                this,
                new()
                {
                    UrlString = options.UrlString ?? options.Url,
                    UrlRegex = options.UrlRegex,
                    UpdateContent = options.UpdateContent.ToValueString(),
                    UpdateMode = options.UpdateMode.ToValueString(),
                }).ConfigureAwait(false);
            await RouteAsync(url ?? new() { Glob = "**/*" }, handler).ConfigureAwait(false);
            return;
        }
        var harRouter = await HarRouter.CreateAsync(localUtils, har, options?.NotFound ?? HarNotFound.Abort, new() { UrlMatch = url }).ConfigureAwait(false);
        _harRouters.Add(harRouter);
        await harRouter.AddPageRouteAsync(this).ConfigureAwait(false);
    });

    // .NET: the handler is an Action<IWebSocketRoute>, see WebSocketRouteHandler.
    private Task RouteWebSocketAsync(URLMatch url, Delegate handler) => WrapApiCallAsync(
        async () =>
        {
            _webSocketRoutes.Insert(0, new WebSocketRouteHandler(_browserContext._options.BaseURL, url, handler));
            await UpdateWebSocketInterceptionPatternsAsync().ConfigureAwait(false);
        },
        new() { Title = "Route WebSockets" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task RouteWebSocketAsync(string url, Action<IWebSocketRoute> handler)
        => RouteWebSocketAsync(new URLMatch { Glob = url }, handler);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task RouteWebSocketAsync(Regex url, Action<IWebSocketRoute> handler)
        => RouteWebSocketAsync(new URLMatch { RegExp = url }, handler);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task RouteWebSocketAsync(Func<string, bool> url, Action<IWebSocketRoute> handler)
        => RouteWebSocketAsync(new URLMatch { Function = url }, handler);

    private void DisposeHarRouters()
    {
        foreach (var router in _harRouters)
        {
            router.Dispose();
        }
        _harRouters = new();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAllAsync(PageUnrouteAllOptions? options = default) => WrapApiCallAsync(
        async () =>
        {
            await UnrouteInternalAsync(_routes, new(), options?.Behavior).ConfigureAwait(false);
            DisposeHarRouters();
        },
        new() { Title = "Unroute requests" });

    internal Task UnrouteAsync(URLMatch url, Delegate? handler = null) => WrapApiCallAsync(
        async () =>
        {
            var removed = new List<RouteHandler>();
            var remaining = new List<RouteHandler>();
            foreach (var route in _routes)
            {
                if (UrlMatch.UrlMatchesEqual(route.Url, url) && (handler == null || route.Handler.Equals(handler)))
                {
                    removed.Add(route);
                }
                else
                {
                    remaining.Add(route);
                }
            }
            await UnrouteInternalAsync(removed, remaining, UnrouteBehavior.Default).ConfigureAwait(false);
        },
        new() { Title = "Unroute requests" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAsync(string url, Action<IRoute>? handler = default)
        => UnrouteAsync(new URLMatch { Glob = url }, handler);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAsync(Regex url, Action<IRoute>? handler = default)
        => UnrouteAsync(new URLMatch { RegExp = url }, handler);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAsync(Func<string, bool> url, Action<IRoute>? handler = default)
        => UnrouteAsync(new URLMatch { Function = url }, handler);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAsync(string url, Func<IRoute, Task> handler)
        => UnrouteAsync(new URLMatch { Glob = url }, handler);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAsync(Regex url, Func<IRoute, Task> handler)
        => UnrouteAsync(new URLMatch { RegExp = url }, handler);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAsync(Func<string, bool> url, Func<IRoute, Task> handler)
        => UnrouteAsync(new URLMatch { Function = url }, handler);

    private async Task UnrouteInternalAsync(List<RouteHandler> removed, List<RouteHandler> remaining, UnrouteBehavior? behavior)
    {
        _routes = remaining;
        if (behavior != null && behavior != UnrouteBehavior.Default)
        {
            var promises = removed.Select(routeHandler => routeHandler.StopAsync(behavior.Value)).ToArray();
            await Task.WhenAll(promises).ConfigureAwait(false);
        }
        await UpdateInterceptionPatternsAsync().ConfigureAwait(false);
    }

    private Task DisableInterceptionAsync() => WrapApiCallAsync(
        async () =>
        {
            await UpdateInterceptionPatternsAsync().ConfigureAwait(false);
        },
        new() { Internal = true });

    // .NET: the patterns of a context and the patterns of a page are two classes of the protocol,
    // here and in the method below. There is no "urlPattern": the API has no URLPattern.
    private async Task UpdateInterceptionPatternsAsync()
    {
        var patterns = RouteHandler.PrepareInterceptionPatterns(_routes);
        await _channel.SetNetworkInterceptionPatternsAsync(new() { Patterns = patterns.Select(pattern => new channels.PageSetNetworkInterceptionPatternsParamsPatterns { Glob = pattern.Glob, RegexSource = pattern.RegexSource, RegexFlags = pattern.RegexFlags }).ToList() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    private async Task UpdateWebSocketInterceptionPatternsAsync()
    {
        var patterns = WebSocketRouteHandler.PrepareInterceptionPatterns(_webSocketRoutes);
        await _channel.SetWebSocketInterceptionPatternsAsync(new() { Patterns = patterns.Select(pattern => new channels.PageSetWebSocketInterceptionPatternsParamsPatterns { Glob = pattern.Glob, RegexSource = pattern.RegexSource, RegexFlags = pattern.RegexFlags }).ToList() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<byte[]> ScreenshotAsync(PageScreenshotOptions? options = default)
    {
        var mask = options?.Mask;
        var copy = new channels.PageScreenshotParams
        {
            Type = options?.Type.ToValueString(),
            Quality = options?.Quality,
            FullPage = options?.FullPage,
            Clip = options?.Clip != null ? new() { X = options.Clip.X.ToDouble(), Y = options.Clip.Y.ToDouble(), Width = options.Clip.Width.ToDouble(), Height = options.Clip.Height.ToDouble() } : null,
            OmitBackground = options?.OmitBackground,
            Caret = options?.Caret.ToValueString(),
            Animations = options?.Animations.ToValueString(),
            Scale = options?.Scale.ToValueString(),
            Mask = null,
            MaskColor = options?.MaskColor,
            Style = options?.Style,
        };
        if (string.IsNullOrEmpty(copy.Type))
        {
            copy.Type = ElementHandle.DetermineScreenshotType(options?.Type, options?.Path);
        }
        if (mask != null)
        {
            copy.Mask = mask.Select(locator => new channels.CommonScreenshotOptionsMask
            {
                Frame = ((Locator)locator)._frame._channel,
                Selector = ((Locator)locator).SelectorForQuery(),
            }).ToList();
        }
        var result = await _channel.ScreenshotAsync(copy, _timeoutSettings.Timeout(options?.Timeout)).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(options?.Path))
        {
            await FileUtils.MkdirIfNeededAsync(options!.Path!).ConfigureAwait(false);
            File.WriteAllBytes(options.Path!, result.Binary);
        }
        return result.Binary;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> TitleAsync()
    {
        return await _mainFrame.TitleAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task BringToFrontAsync()
    {
        await _channel.BringToFrontAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task CloseAsync(PageCloseOptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        _closeReason = options?.Reason;
        if (options?.RunBeforeUnload != true)
        {
            _closeWasCalled = true;
        }
        try
        {
            if (_ownedContext != null)
            {
                await _ownedContext.CloseAsync().ConfigureAwait(false);
            }
            else if (options?.RunBeforeUnload == true)
            {
                await _channel.RunBeforeUnloadAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
            }
            else
            {
                await _channel.CloseAsync(new() { Reason = options?.Reason }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            if (Errors.IsTargetClosedError(e) && options?.RunBeforeUnload != true)
            {
                return;
            }
            throw;
        }
    });

    public bool IsClosed => _closed;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClickAsync(string selector, PageClickOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.ClickAsync(selector, new() { Button = options?.Button, ClickCount = options?.ClickCount, Delay = options?.Delay, Force = options?.Force, Modifiers = options?.Modifiers, NoWaitAfter = options?.NoWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DragAndDropAsync(string source, string target, PageDragAndDropOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.DragAndDropAsync(source, target, new() { Force = options?.Force, NoWaitAfter = options?.NoWaitAfter, Scroll = options?.Scroll, SourcePosition = options?.SourcePosition, Steps = options?.Steps, Strict = options?.Strict, TargetPosition = options?.TargetPosition, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DblClickAsync(string selector, PageDblClickOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.DblClickAsync(selector, new() { Button = options?.Button, Delay = options?.Delay, Force = options?.Force, Modifiers = options?.Modifiers, NoWaitAfter = options?.NoWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TapAsync(string selector, PageTapOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.TapAsync(selector, new() { Force = options?.Force, Modifiers = options?.Modifiers, NoWaitAfter = options?.NoWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FillAsync(string selector, string value, PageFillOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.FillAsync(selector, value, new() { Force = options?.Force, NoWaitAfter = options?.NoWaitAfter, Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClearConsoleMessagesAsync()
    {
        await _channel.ClearConsoleMessagesAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<IConsoleMessage>> ConsoleMessagesAsync(PageConsoleMessagesOptions? options = default)
    {
        var result = await _channel.ConsoleMessagesAsync(new() { Filter = options?.Filter.ToValueString() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Messages.Select(message => (IConsoleMessage)new ConsoleMessage(message, this, null)).ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClearPageErrorsAsync()
    {
        await _channel.ClearPageErrorsAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    // .NET: keep the parameterless overload for binary compatibility.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<string>> PageErrorsAsync() => PageErrorsAsync(null);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> PageErrorsAsync(PagePageErrorsOptions? options = default)
    {
        var result = await _channel.PageErrorsAsync(new() { Filter = options?.Filter.ToValueString() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Errors.Select(error => ParsePageError(error)).ToList();
    }

    public ILocator Locator(string selector, PageLocatorOptions? options = default)
    {
        return _mainFrame.Locator(selector, new() { Has = options?.Has, HasNot = options?.HasNot, HasNotText = options?.HasNotText, HasNotTextRegex = options?.HasNotTextRegex, HasNotTextString = options?.HasNotTextString, HasText = options?.HasText, HasTextRegex = options?.HasTextRegex, HasTextString = options?.HasTextString });
    }

    public ILocator GetByTestId(string testId)
    {
        return _mainFrame.GetByTestId(testId);
    }

    public ILocator GetByTestId(Regex testId)
    {
        return _mainFrame.GetByTestId(testId);
    }

    public ILocator GetByAltText(string text, PageGetByAltTextOptions? options = default)
    {
        return _mainFrame.GetByAltText(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByAltText(Regex text, PageGetByAltTextOptions? options = default)
    {
        return _mainFrame.GetByAltText(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByLabel(string text, PageGetByLabelOptions? options = default)
    {
        return _mainFrame.GetByLabel(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByLabel(Regex text, PageGetByLabelOptions? options = default)
    {
        return _mainFrame.GetByLabel(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByPlaceholder(string text, PageGetByPlaceholderOptions? options = default)
    {
        return _mainFrame.GetByPlaceholder(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByPlaceholder(Regex text, PageGetByPlaceholderOptions? options = default)
    {
        return _mainFrame.GetByPlaceholder(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByRef(string @ref)
    {
        return Locator($"aria-ref={@ref}");
    }

    public ILocator GetByText(string text, PageGetByTextOptions? options = default)
    {
        return _mainFrame.GetByText(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByText(Regex text, PageGetByTextOptions? options = default)
    {
        return _mainFrame.GetByText(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByTitle(string text, PageGetByTitleOptions? options = default)
    {
        return _mainFrame.GetByTitle(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByTitle(Regex text, PageGetByTitleOptions? options = default)
    {
        return _mainFrame.GetByTitle(text, new() { Exact = options?.Exact });
    }

    public ILocator GetByRole(AriaRole role, PageGetByRoleOptions? options = default)
    {
        return _mainFrame.GetByRole(role, new() { Checked = options?.Checked, Description = options?.Description, DescriptionRegex = options?.DescriptionRegex, DescriptionString = options?.DescriptionString, Disabled = options?.Disabled, Exact = options?.Exact, Expanded = options?.Expanded, IncludeHidden = options?.IncludeHidden, Level = options?.Level, Name = options?.Name, NameRegex = options?.NameRegex, NameString = options?.NameString, Pressed = options?.Pressed, Selected = options?.Selected });
    }

    public IFrameLocator FrameLocator(string? selector = default)
    {
        return _mainFrame.FrameLocator(selector);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FocusAsync(string selector, PageFocusOptions? options = default)
    {
        await _mainFrame.FocusAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> TextContentAsync(string selector, PageTextContentOptions? options = default)
    {
        return await _mainFrame.TextContentAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerTextAsync(string selector, PageInnerTextOptions? options = default)
    {
        return await _mainFrame.InnerTextAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerHTMLAsync(string selector, PageInnerHTMLOptions? options = default)
    {
        return await _mainFrame.InnerHTMLAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> GetAttributeAsync(string selector, string name, PageGetAttributeOptions? options = default)
    {
        return await _mainFrame.GetAttributeAsync(selector, name, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InputValueAsync(string selector, PageInputValueOptions? options = default)
    {
        return await _mainFrame.InputValueAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsCheckedAsync(string selector, PageIsCheckedOptions? options = default)
    {
        return await _mainFrame.IsCheckedAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsDisabledAsync(string selector, PageIsDisabledOptions? options = default)
    {
        return await _mainFrame.IsDisabledAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEditableAsync(string selector, PageIsEditableOptions? options = default)
    {
        return await _mainFrame.IsEditableAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEnabledAsync(string selector, PageIsEnabledOptions? options = default)
    {
        return await _mainFrame.IsEnabledAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsHiddenAsync(string selector, PageIsHiddenOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        return await _mainFrame.IsHiddenAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsVisibleAsync(string selector, PageIsVisibleOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        return await _mainFrame.IsVisibleAsync(selector, new() { Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HoverAsync(string selector, PageHoverOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.HoverAsync(selector, new() { Force = options?.Force, Modifiers = options?.Modifiers, NoWaitAfter = options?.NoWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    // .NET: "values" of upstream is six overloads in the API.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, string values, PageSelectOptionOptions? options = default)
    {
        return await _mainFrame.SelectOptionAsync(selector, values, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IElementHandle values, PageSelectOptionOptions? options = default)
    {
        return await _mainFrame.SelectOptionAsync(selector, values, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IEnumerable<string> values, PageSelectOptionOptions? options = default)
    {
        return await _mainFrame.SelectOptionAsync(selector, values, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, SelectOptionValue values, PageSelectOptionOptions? options = default)
    {
        return await _mainFrame.SelectOptionAsync(selector, values, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IEnumerable<IElementHandle> values, PageSelectOptionOptions? options = default)
    {
        return await _mainFrame.SelectOptionAsync(selector, values, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string selector, IEnumerable<SelectOptionValue> values, PageSelectOptionOptions? options = default)
    {
        return await _mainFrame.SelectOptionAsync(selector, values, ToFrameOptions(options)).ConfigureAwait(false);
    }

    private static FrameSelectOptionOptions ToFrameOptions(PageSelectOptionOptions? options)
    {
#pragma warning disable CS0612, CS0618
        return new() { Force = options?.Force, NoWaitAfter = options?.NoWaitAfter, Strict = options?.Strict, Timeout = options?.Timeout };
#pragma warning restore CS0612, CS0618
    }

    // .NET: "files" of upstream is four overloads in the API.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(string selector, string files, PageSetInputFilesOptions? options = default)
    {
        await _mainFrame.SetInputFilesAsync(selector, files, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(string selector, IEnumerable<string> files, PageSetInputFilesOptions? options = default)
    {
        await _mainFrame.SetInputFilesAsync(selector, files, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(string selector, FilePayload files, PageSetInputFilesOptions? options = default)
    {
        await _mainFrame.SetInputFilesAsync(selector, files, ToFrameOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetInputFilesAsync(string selector, IEnumerable<FilePayload> files, PageSetInputFilesOptions? options = default)
    {
        await _mainFrame.SetInputFilesAsync(selector, files, ToFrameOptions(options)).ConfigureAwait(false);
    }

    private static FrameSetInputFilesOptions ToFrameOptions(PageSetInputFilesOptions? options)
    {
#pragma warning disable CS0612, CS0618
        return new() { NoWaitAfter = options?.NoWaitAfter, Strict = options?.Strict, Timeout = options?.Timeout };
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TypeAsync(string selector, string text, PageTypeOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.TypeAsync(selector, text, new() { Delay = options?.Delay, NoWaitAfter = options?.NoWaitAfter, Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PressAsync(string selector, string key, PagePressOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.PressAsync(selector, key, new() { Delay = options?.Delay, NoWaitAfter = options?.NoWaitAfter, Strict = options?.Strict, Timeout = options?.Timeout }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task CheckAsync(string selector, PageCheckOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.CheckAsync(selector, new() { Force = options?.Force, NoWaitAfter = options?.NoWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task UncheckAsync(string selector, PageUncheckOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.UncheckAsync(selector, new() { Force = options?.Force, NoWaitAfter = options?.NoWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetCheckedAsync(string selector, bool checkedState, PageSetCheckedOptions? options = default)
    {
#pragma warning disable CS0612, CS0618
        await _mainFrame.SetCheckedAsync(selector, checkedState, new() { Force = options?.Force, NoWaitAfter = options?.NoWaitAfter, Position = options?.Position, Scroll = options?.Scroll, Strict = options?.Strict, Timeout = options?.Timeout, Trial = options?.Trial }).ConfigureAwait(false);
#pragma warning restore CS0612, CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForTimeoutAsync(float timeout)
    {
        await _mainFrame.WaitForTimeoutAsync(timeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IJSHandle> WaitForFunctionAsync(string expression, object? arg = default, PageWaitForFunctionOptions? options = default)
    {
        return await _mainFrame.WaitForFunctionAsync(expression, arg, new() { PollingInterval = options?.PollingInterval, Timeout = options?.Timeout }).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<IRequest>> RequestsAsync()
    {
        var result = await _channel.RequestsAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Requests.Select(request => (IRequest)Impl.Request.From(request)).ToList();
    }

    public IReadOnlyList<IWorker> Workers => _workers;

    // .NET: no test hook, and no check for a JavaScript debugger: inspector.url() of upstream
    // is about the Node.js process of the test.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task PauseAsync() => RunOnDispatcherAsync(async () =>
    {
        double? defaultNavigationTimeout = _browserContext._timeoutSettings.DefaultNavigationTimeout();
        double? defaultTimeout = _browserContext._timeoutSettings.DefaultTimeout();
        _browserContext.SetDefaultNavigationTimeout(0);
        _browserContext.SetDefaultTimeout(0);
        _instrumentation.OnWillPause(new() { KeepTestTimeout = false });
        // .NET: LongStandingScope.SafeRaceAsync() takes a task with a value.
        async Task<bool> PauseContextAsync()
        {
            await _browserContext._channel.PauseAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
            return true;
        }
        await _closedOrCrashedScope.SafeRaceAsync(PauseContextAsync()).ConfigureAwait(false);
        // .NET: BrowserContext.SetDefaultNavigationTimeout() of the API takes no null, which is
        // "no default" here.
        _browserContext._timeoutSettings.SetDefaultNavigationTimeout((float?)defaultNavigationTimeout);
        _browserContext._timeoutSettings.SetDefaultTimeout((float?)defaultTimeout);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<byte[]> PdfAsync(PagePdfOptions? options = default)
    {
        // .NET: the width, the height and the margins are strings in the API, so there is no
        // number to add "px" to.
        var transportOptions = new channels.PagePdfParams
        {
            Scale = options?.Scale.ToDouble(),
            DisplayHeaderFooter = options?.DisplayHeaderFooter,
            HeaderTemplate = options?.HeaderTemplate,
            FooterTemplate = options?.FooterTemplate,
            PrintBackground = options?.PrintBackground,
            Landscape = options?.Landscape,
            PageRanges = options?.PageRanges,
            Format = options?.Format,
            Width = options?.Width,
            Height = options?.Height,
            PreferCSSPageSize = options?.PreferCSSPageSize,
            Tagged = options?.Tagged,
            Outline = options?.Outline,
        };
        if (options?.Margin != null)
        {
            transportOptions.Margin = new() { Top = options.Margin.Top, Bottom = options.Margin.Bottom, Left = options.Margin.Left, Right = options.Margin.Right };
        }
        var result = await _channel.PdfAsync(transportOptions, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(options?.Path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(options!.Path!))!);
            File.WriteAllBytes(options.Path!, result.Pdf);
        }
        return result.Pdf;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> AriaSnapshotAsync(PageAriaSnapshotOptions? options = default)
    {
        var result = await _mainFrame._channel.AriaSnapshotAsync(new() { Mode = options?.Mode.ToValueString(), Depth = options?.Depth, Boxes = options?.Boxes }, _timeoutSettings.Timeout(options?.Timeout)).ConfigureAwait(false);
        return result.Snapshot;
    }

    // .NET: the free-form JSON result is a JSON string in the API.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> AriaSnapshotJSONAsync(PageAriaSnapshotJSONOptions? options = default)
    {
        var result = await _mainFrame._channel.AriaSnapshotJSONAsync(new() { Mode = options?.Mode.ToValueString(), Depth = options?.Depth, Boxes = options?.Boxes }, _timeoutSettings.Timeout(options?.Timeout)).ConfigureAwait(false);
        return ((JsonElement)result.Snapshot!).GetRawText();
    }

    // .NET: no _setDockTile().

    // .NET: trimUrl() of upstream, a function of the module.
    private static string? TrimUrl(URLMatch? param)
    {
        if (param?.RegExp != null)
        {
            // .NET: the text of the regular expression as it is written, with its options as
            // flags. The expression runs here, so an option that JavaScript does not have is fine.
            var regexOptions = param.RegExp.Options;
            string flags = (regexOptions.HasFlag(RegexOptions.IgnoreCase) ? "i" : string.Empty) + (regexOptions.HasFlag(RegexOptions.Singleline) ? "s" : string.Empty) + (regexOptions.HasFlag(RegexOptions.Multiline) ? "m" : string.Empty);
            return $"/{StringUtils.TrimStringWithEllipsis(param.RegExp.ToString(), 50)}/{flags}";
        }
        if (param?.Glob != null)
        {
            return $"\"{StringUtils.TrimStringWithEllipsis(param.Glob, 50)}\"";
        }
        return null;
    }

    // .NET: parseError() of upstream for a page error, which is a string in the API: the stack
    // of the error, or "name: message". See "Events" in docs/porting.md.
    internal static string ParsePageError(channels.SerializedError error)
    {
        if (error.Error == null)
        {
            return Errors.ParseError(error).Message;
        }
        if (!string.IsNullOrEmpty(error.Error.Stack))
        {
            return error.Error.Stack!;
        }
        return $"{error.Error.Name}: {error.Error.Message}";
    }
}

internal class BindingCall : ChannelOwner<channels.BindingCallChannel, channels.BindingCallInitializer>
{
    internal static BindingCall From(channels.BindingCallChannel channel)
    {
        return (BindingCall)channel._object!;
    }

    internal BindingCall(ChannelOwner parent, string type, string guid, channels.BindingCallInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    // .NET: a binding is a delegate. Its first parameter is the BindingSource, and an argument
    // is converted to the type of its parameter. This flow is started by a message, so it
    // switches back to the dispatcher thread after the binding, which is user code.
    internal async Task CallAsync(Delegate func)
    {
        try
        {
            var frame = Frame.From(_initializer.Frame);
            var source = new BindingSource(frame._page!.Context, frame._page!, frame);
            var parameters = func.GetType().GetMethod("Invoke")!.GetParameters();
            object?[] args = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                if (i == 0)
                {
                    args[i] = source;
                    continue;
                }
                object? arg = i - 1 < _initializer.Args.Count ? Serializers.ParseSerializedValue(_initializer.Args[i - 1], null) : null;
                args[i] = ValueConverter.ToExpectedType(arg, parameters[i].ParameterType);
            }
            object? result;
            try
            {
                result = func.DynamicInvoke(args);
                if (result is Task task)
                {
                    await task.ConfigureAwait(false);
                    // .NET: the result of a Task<T>. A Task of an async method without a result
                    // is a Task<VoidTaskResult> at run time.
                    var resultProperty = task.GetType().GetProperty("Result");
                    result = resultProperty != null && resultProperty.PropertyType.Name != "VoidTaskResult" ? resultProperty.GetValue(task) : null;
                }
            }
            finally
            {
                await _connection.Dispatcher.SwitchTo();
            }
            _channel.ResolveAsync(new() { Result = JSHandle.SerializeArgument(result) }, TimeoutSettings.NoTimeout).IgnoreException();
        }
        catch (Exception e)
        {
            // .NET: DynamicInvoke() wraps what the binding throws.
            if (e is TargetInvocationException && e.InnerException != null)
            {
                e = e.InnerException;
            }
            _channel.RejectAsync(new() { Error = Errors.SerializeError(e) }, TimeoutSettings.NoTimeout).IgnoreException();
        }
    }
}
