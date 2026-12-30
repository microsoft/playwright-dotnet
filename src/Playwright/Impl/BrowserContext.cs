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
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/browserContext.ts.</summary>
// .NET: no RecorderEventSink, the API has no recorder: no _onRecorderEventSink,
// _showRecorder(), _startRecording(), _stopRecording() and _exposeConsoleApi().
// .NET: a member of this class has the name of a class when the API says so: the events Page,
// Dialog, Request and Response. An expression that needs such a class names it with its
// namespace: Impl.Page.From().
internal class BrowserContext : ChannelOwner<channels.BrowserContextChannel, channels.BrowserContextInitializer>, IBrowserContext
{
    internal List<Page> _pages = new();
    internal List<RouteHandler> _routes = new();
    internal List<WebSocketRouteHandler> _webSocketRoutes = new();
    // Browser is null for browser contexts created outside of normal browser, e.g. android or electron.
    internal Browser? _browser;
    // .NET: a binding is a delegate whose first parameter is a BindingSource, see BindingCall.CallAsync().
    internal readonly Dictionary<string, Delegate> _bindings = new();
    internal readonly TimeoutSettings _timeoutSettings;
    internal Page? _ownerPage;
    // .NET: no _forReuse, there is no Browser._newContextForReuse().
    private readonly ManualPromise<bool> _closedPromise;
    internal readonly channels.BrowserContextInitializerOptions _options;

    // .NET: the public fields of upstream have the class as their type, and the API has the
    // interface. C# has no covariant implementation of an interface, so the properties of
    // IBrowserContext are implemented explicitly, below the constructor.
    public Debugger Debugger { get; }

    public APIRequestContext APIRequest { get; }

    public Tracing Tracing { get; }

    public Clock Clock { get; }

    public Credentials Credentials { get; }

    // .NET: the API has no serviceWorkers(), the list is for the console messages.
    internal List<Worker> _serviceWorkers = new();
    // 'none' | 'closing' | 'closed'
    private string _closingStatus = "none";
    private string? _closeReason;
    private List<HarRouter> _harRouters = new();

    internal static BrowserContext From(channels.BrowserContextChannel context)
    {
        return (BrowserContext)context._object!;
    }

    internal static BrowserContext? FromNullable(channels.BrowserContextChannel? context)
    {
        return context != null ? From(context) : null;
    }

    internal BrowserContext(ChannelOwner parent, string type, string guid, channels.BrowserContextInitializer initializer) : base(parent, type, guid, initializer)
    {
        _options = initializer.Options;
        _timeoutSettings = new TimeoutSettings();
        Debugger = Debugger.From(initializer.Debugger);
        Tracing = Tracing.From(initializer.Tracing);
        APIRequest = APIRequestContext.From(initializer.RequestContext);
        APIRequest._timeoutSettings = _timeoutSettings;
        Clock = new Clock(this);
        Credentials = new Credentials(this);

        // .NET: the handler of an event of the channel returns nothing, so the task of an async
        // handler is dropped, as its promise is upstream.
        _channel.BindingCall += e => _ = OnBindingAsync(BindingCall.From(e.Binding));
        _channel.Close += _ => OnClose();
        _channel.Page += e => OnPage(Impl.Page.From(e.Page));
        _channel.Route += e => _ = OnRouteAsync(Route.From(e.Route));
        _channel.WebSocketRoute += e => _ = OnWebSocketRouteAsync(WebSocketRoute.From(e.WebSocketRoute));
        _channel.ServiceWorker += e =>
        {
            var serviceWorker = Worker.From(e.Worker);
            serviceWorker._context = this;
            CopyOnWrite.Add(ref _serviceWorkers, serviceWorker);
            // .NET: no ServiceWorker event in the API.
        };
        _channel.Console += @event =>
        {
            var worker = Worker.FromNullable(@event.Worker);
            var page = Impl.Page.FromNullable(@event.Page);
            var consoleMessage = new ConsoleMessage(@event, page, worker);
            var messageWithoutArgs = new ConsoleMessage(@event, page, worker, omitArgs: true);
            if (@event.Args != null)
            {
                worker?.EmitConsole(consoleMessage);
            }
            page?.EmitConsole(@event.Args != null ? consoleMessage : null, messageWithoutArgs);
            if (worker != null && _serviceWorkers.Contains(worker))
            {
                string? scope = ServiceWorkerScope(worker);
                foreach (var scopePage in _pages)
                {
                    if (!string.IsNullOrEmpty(scope) && scopePage.Url.StartsWith(scope!, StringComparison.Ordinal))
                    {
                        scopePage.EmitConsole(@event.Args != null ? consoleMessage : null, messageWithoutArgs);
                    }
                }
            }
            if (@event.Args != null)
            {
                _consoleImpl?.Invoke(this, consoleMessage);
            }
            _consoleWithoutArgsImpl?.Invoke(this, messageWithoutArgs);
        };
        _channel.PageError += e =>
        {
            var pageObject = Impl.Page.From(e.Page);
            string parsedError = Impl.Page.ParsePageError(e.Error);
            WebError?.Invoke(this, new WebError(pageObject, parsedError, e.Location));
            pageObject.EmitPageError(parsedError);
        };
        _channel.Dialog += e =>
        {
            var dialog = e.Dialog;
            var dialogObject = Impl.Dialog.From(dialog);
            // .NET: emit() returns whether the event has listeners.
            var dialogListeners = _dialogImpl;
            dialogListeners?.Invoke(this, dialogObject);
            bool hasListeners = dialogListeners != null;
            var page = dialogObject.Page as Page;
            if (page != null)
            {
                hasListeners = page.EmitDialog(dialogObject) || hasListeners;
            }
            if (!hasListeners)
            {
                // Although we do similar handling on the server side, we still need this logic
                // on the client side due to a possible race condition between two async calls:
                // a) removing "dialog" listener subscription (client->server)
                // b) actual "dialog" event (server->client)
                if (dialogObject.Type == "beforeunload")
                {
                    dialog.AcceptAsync(new(), TimeoutSettings.NoTimeout).IgnoreException();
                }
                else
                {
                    dialog.DismissAsync(new(), TimeoutSettings.NoTimeout).IgnoreException();
                }
            }
        };
        _channel.DialogClosed += e =>
        {
            var dialogObject = Impl.Dialog.From(e.Dialog);
            _dialogClosedImpl?.Invoke(this, dialogObject);
            var page = dialogObject.Page as Page;
            page?.EmitDialogClosed(dialogObject);
        };
        _channel.Request += e => OnRequest(Impl.Request.From(e.Request), Impl.Page.FromNullable(e.Page));
        _channel.RequestFailed += e => OnRequestFailed(Impl.Request.From(e.Request), e.ResponseEndTiming, e.FailureText, Impl.Page.FromNullable(e.Page));
        _channel.RequestFinished += @params => OnRequestFinished(@params);
        _channel.Response += e => OnResponse(Impl.Response.From(e.Response), Impl.Page.FromNullable(e.Page));
        _closedPromise = new ManualPromise<bool>(_connection.Dispatcher);
        // .NET: "this.once(...)". The event is raised once, so the handler stays.
        Close += (_, _) => _closedPromise.Resolve(true);

        SetEventToSubscriptionMapping(new()
        {
            [Events.BrowserContext.Console.Name] = "console",
            [Events.BrowserContext.ConsoleWithoutArgs.Name] = "consoleText",
            [Events.BrowserContext.Dialog.Name] = "dialog",
            [Events.BrowserContext.DialogClosed.Name] = "dialogClosed",
            [Events.BrowserContext.Request.Name] = "request",
            [Events.BrowserContext.Response.Name] = "response",
            [Events.BrowserContext.RequestFinished.Name] = "requestFinished",
            [Events.BrowserContext.RequestFailed.Name] = "requestFailed",
        });
    }

    IDebugger IBrowserContext.Debugger => Debugger;

    IAPIRequestContext IBrowserContext.APIRequest => APIRequest;

    ITracing IBrowserContext.Tracing => Tracing;

    IClock IBrowserContext.Clock => Clock;

    ICredentials IBrowserContext.Credentials => Credentials;

    // Deprecated in v1.56, never emitted anymore.
    public event EventHandler<IPage> BackgroundPage
    {
        add { }
        remove { }
    }

    public event EventHandler<IBrowserContext>? Close;

    private EventHandler<IConsoleMessage>? _consoleImpl;

    public event EventHandler<IConsoleMessage> Console
    {
        add => UpdateEventHandler(Events.BrowserContext.Console, ref _consoleImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.Console, ref _consoleImpl, value, false);
    }

    // .NET: the omitArgs option is a separate event in the .NET API.
    private EventHandler<IConsoleMessage>? _consoleWithoutArgsImpl;

    public event EventHandler<IConsoleMessage> ConsoleWithoutArgs
    {
        add => UpdateEventHandler(Events.BrowserContext.ConsoleWithoutArgs, ref _consoleWithoutArgsImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.ConsoleWithoutArgs, ref _consoleWithoutArgsImpl, value, false);
    }

    private EventHandler<IDialog>? _dialogImpl;

    public event EventHandler<IDialog> Dialog
    {
        add => UpdateEventHandler(Events.BrowserContext.Dialog, ref _dialogImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.Dialog, ref _dialogImpl, value, false);
    }

    private EventHandler<IDialog>? _dialogClosedImpl;

    public event EventHandler<IDialog> DialogClosed
    {
        add => UpdateEventHandler(Events.BrowserContext.DialogClosed, ref _dialogClosedImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.DialogClosed, ref _dialogClosedImpl, value, false);
    }

    public event EventHandler<IDownload>? Download;

    public event EventHandler<IFrame>? FrameAttached;

    public event EventHandler<IFrame>? FrameDetached;

    public event EventHandler<IFrame>? FrameNavigated;

    public event EventHandler<IPage>? Page;

    public event EventHandler<IPage>? PageClose;

    public event EventHandler<IPage>? PageLoad;

    public event EventHandler<IWebError>? WebError;

    private EventHandler<IRequest>? _requestImpl;

    public event EventHandler<IRequest> Request
    {
        add => UpdateEventHandler(Events.BrowserContext.Request, ref _requestImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.Request, ref _requestImpl, value, false);
    }

    private EventHandler<IResponse>? _responseImpl;

    public event EventHandler<IResponse> Response
    {
        add => UpdateEventHandler(Events.BrowserContext.Response, ref _responseImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.Response, ref _responseImpl, value, false);
    }

    private EventHandler<IRequest>? _requestFailedImpl;

    public event EventHandler<IRequest> RequestFailed
    {
        add => UpdateEventHandler(Events.BrowserContext.RequestFailed, ref _requestFailedImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.RequestFailed, ref _requestFailedImpl, value, false);
    }

    private EventHandler<IRequest>? _requestFinishedImpl;

    public event EventHandler<IRequest> RequestFinished
    {
        add => UpdateEventHandler(Events.BrowserContext.RequestFinished, ref _requestFinishedImpl, value, true);
        remove => UpdateEventHandler(Events.BrowserContext.RequestFinished, ref _requestFinishedImpl, value, false);
    }

    // .NET: "context.emit(Events.BrowserContext.Xxx, ...)" of page.ts and frame.ts.
    internal void EmitDownload(IDownload download) => Download?.Invoke(this, download);

    internal void EmitFrameAttached(IFrame frame) => FrameAttached?.Invoke(this, frame);

    internal void EmitFrameDetached(IFrame frame) => FrameDetached?.Invoke(this, frame);

    internal void EmitFrameNavigated(IFrame frame) => FrameNavigated?.Invoke(this, frame);

    internal void EmitPageClose(IPage page) => PageClose?.Invoke(this, page);

    internal void EmitPageLoad(IPage page) => PageLoad?.Invoke(this, page);

    // .NET: "recordHar" of upstream is flat in the options: RecordHarPath, RecordHarContent,
    // RecordHarOmitContent, RecordHarMode and RecordHarUrlFilter*. There is one when the path is set.
    internal async Task InitializeHarFromOptionsAsync(BrowserNewContextOptions? options)
    {
        if (string.IsNullOrEmpty(options?.RecordHarPath))
        {
            return;
        }
        string recordHarPath = options!.RecordHarPath!;
        string defaultContent = recordHarPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? "attach" : "embed";
        var harOptions = new RecordIntoHAROptions
        {
            UrlString = options.RecordHarUrlFilterString ?? options.RecordHarUrlFilter,
            UrlRegex = options.RecordHarUrlFilterRegex,
            UpdateContent = options.RecordHarContent.ToValueString() ?? (options.RecordHarOmitContent == true ? "omit" : defaultContent),
            UpdateMode = options.RecordHarMode.ToValueString() ?? "full",
        };
        await Tracing.RecordIntoHARAsync(recordHarPath, null, harOptions).ConfigureAwait(false);
    }

    private void OnPage(Page page)
    {
        CopyOnWrite.Add(ref _pages, page);
        Page?.Invoke(this, page);
        if (page._opener != null && !page._opener.IsClosed)
        {
            page._opener.EmitPopup(page);
        }
    }

    private void OnRequest(Request request, Page? page)
    {
        _requestImpl?.Invoke(this, request);
        page?.EmitRequest(request);
    }

    private void OnResponse(Response response, Page? page)
    {
        _responseImpl?.Invoke(this, response);
        page?.EmitResponse(response);
    }

    private void OnRequestFailed(Request request, double responseEndTiming, string? failureText, Page? page)
    {
        request._failureText = string.IsNullOrEmpty(failureText) ? null : failureText;
        request.SetResponseEndTiming(responseEndTiming);
        _requestFailedImpl?.Invoke(this, request);
        page?.EmitRequestFailed(request);
        var response = (Response?)request.ExistingResponse;
        response?._finishedPromise.Resolve(null);
    }

    private void OnRequestFinished(channels.BrowserContextRequestFinishedEvent @params)
    {
        double responseEndTiming = @params.ResponseEndTiming;
        var request = Impl.Request.From(@params.Request);
        var response = Impl.Response.FromNullable(@params.Response);
        var page = Impl.Page.FromNullable(@params.Page);
        request.SetResponseEndTiming(responseEndTiming);
        _requestFinishedImpl?.Invoke(this, request);
        page?.EmitRequestFinished(request);
        response?._finishedPromise.Resolve(null);
    }

    // .NET: a flow that a message starts: it switches back to the dispatcher thread after a
    // handler, which is user code. See docs/threading.md.
    internal async Task OnRouteAsync(Route route)
    {
        route._context = this;
        var page = ((Request)route.Request).SafePage();
        var routeHandlers = _routes;
        foreach (var routeHandler in routeHandlers.ToArray())
        {
            // If the page or the context was closed we stall all requests right away.
            if (page?._closeWasCalled == true || IsClosed)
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
        // If the page is closed or unrouteAll() was called without waiting and interception disabled,
        // the method will throw an error - silence it.
        try
        {
            await route.InnerContinueAsync(true /* isFallback */).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    internal async Task OnWebSocketRouteAsync(WebSocketRoute webSocketRoute)
    {
        var routeHandler = _webSocketRoutes.Find(route => route.Matches(webSocketRoute.Url));
        if (routeHandler != null)
        {
            await routeHandler.HandleAsync(webSocketRoute).ConfigureAwait(false);
        }
        else
        {
            webSocketRoute.ConnectToServer();
        }
    }

    internal async Task OnBindingAsync(BindingCall bindingCall)
    {
        if (!_bindings.TryGetValue(bindingCall._initializer.Name, out var func))
        {
            return;
        }
        await bindingCall.CallAsync(func).ConfigureAwait(false);
    }

    private static string? ServiceWorkerScope(Worker serviceWorker)
    {
        try
        {
            string url = new Uri(new Uri(serviceWorker.Url), ".").AbsoluteUri;
            if (!url.EndsWith("/", StringComparison.Ordinal))
            {
                url += "/";
            }
            return url;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void SetDefaultNavigationTimeout(float timeout)
    {
        _timeoutSettings.SetDefaultNavigationTimeout(timeout);
    }

    public void SetDefaultTimeout(float timeout)
    {
        _timeoutSettings.SetDefaultTimeout(timeout);
    }

    public IBrowser? Browser => _browser;

    public IReadOnlyList<IPage> Pages => _pages;

    public bool IsClosed => _closingStatus != "none";

    [MethodImpl(MethodImplOptions.NoInlining)]
    // .NET: keep the parameterless overload for binary compatibility.
    public Task<IPage> NewPageAsync() => NewPageAsync(null);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IPage> NewPageAsync(BrowserContextNewPageOptions? options = default)
    {
        if (_ownerPage != null)
        {
            throw new PlaywrightException("Please use Browser.NewContextAsync()");
        }
        return Impl.Page.From((await _channel.NewPageAsync(new() { Background = options?.Background }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Page);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync()
        => CookiesAsync(Array.Empty<string>());

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync(string urls)
        => CookiesAsync(string.IsNullOrEmpty(urls) ? Array.Empty<string>() : new[] { urls });

    // .NET: a cookie of the protocol is a class of the API here, and in addCookies() below.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync(IEnumerable<string> urls)
    {
        var result = await _channel.CookiesAsync(new() { Urls = (urls ?? Array.Empty<string>()).ToList() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Cookies.Select(cookie => new BrowserContextCookiesResult
        {
            Name = cookie.Name,
            Value = cookie.Value,
            Domain = cookie.Domain,
            Path = cookie.Path,
            Expires = (float)cookie.Expires,
            HttpOnly = cookie.HttpOnly,
            Secure = cookie.Secure,
            SameSite = cookie.SameSite.ToEnum<SameSiteAttribute>(),
            PartitionKey = cookie.PartitionKey,
        }).ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task AddCookiesAsync(IEnumerable<Cookie> cookies)
    {
        await _channel.AddCookiesAsync(
            new()
            {
                Cookies = cookies.Select(cookie => new channels.SetNetworkCookie
                {
                    Name = cookie.Name,
                    Value = cookie.Value,
                    Url = cookie.Url,
                    Domain = cookie.Domain,
                    Path = cookie.Path,
                    Expires = cookie.Expires.ToDouble(),
                    HttpOnly = cookie.HttpOnly,
                    Secure = cookie.Secure,
                    SameSite = cookie.SameSite.ToValueString(),
                    PartitionKey = cookie.PartitionKey,
                }).ToList(),
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClearCookiesAsync(BrowserContextClearCookiesOptions? options = default)
    {
        await _channel.ClearCookiesAsync(Network.ToClearCookiesParams(options), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task GrantPermissionsAsync(IEnumerable<string> permissions, BrowserContextGrantPermissionsOptions? options = default)
    {
        await _channel.GrantPermissionsAsync(new() { Permissions = permissions.ToList(), Origin = options?.Origin }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClearPermissionsAsync()
    {
        await _channel.ClearPermissionsAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetGeolocationAsync(Geolocation? geolocation)
    {
        await _channel.SetGeolocationAsync(
            new()
            {
                Geolocation = geolocation != null ? new() { Longitude = geolocation.Longitude.ToDouble(), Latitude = geolocation.Latitude.ToDouble(), Accuracy = geolocation.Accuracy.ToDouble() } : null,
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetExtraHTTPHeadersAsync(IEnumerable<KeyValuePair<string, string>> headers)
    {
        Network.ValidateHeaders(headers);
        await _channel.SetExtraHTTPHeadersAsync(new() { Headers = Headers.HeadersObjectToArray(headers) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetUserAgentAsync(string userAgent) => RunOnDispatcherAsync(async () =>
    {
        await _channel.SetUserAgentAsync(new() { UserAgent = userAgent }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        _options.UserAgent = userAgent;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetOfflineAsync(bool offline)
    {
        await _channel.SetOfflineAsync(new() { Offline = offline }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetHTTPCredentialsAsync(HttpCredentials httpCredentials)
    {
        await _channel.SetHTTPCredentialsAsync(new() { HttpCredentials = ToHttpCredentialsProtocol(httpCredentials) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetHTTPCredentialsAsync(IEnumerable<HttpCredentials> httpCredentials)
    {
        await _channel.SetHTTPCredentialsAsync(new() { HttpCredentials = ToHttpCredentialsProtocol(null, httpCredentials) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    // .NET: no "exposeFunctions" option, so there is no assertEvaluateOptions() and no
    // addInitScriptWithExposedFunctions().
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IAsyncDisposable> AddInitScriptAsync(string? script = default, string? scriptPath = default)
    {
        string source = await ClientHelper.EvaluationScriptAsync(script, scriptPath).ConfigureAwait(false);
        return DisposableObject.From((await _channel.AddInitScriptAsync(new() { Source = source }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Disposable);
    }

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

    // .NET: the cast picks the method above, and not an overload with a type argument.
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

    // .NET: no _exposeCallbackBinding(), there is no "exposeFunctions" option.

    // .NET: "binding" is "(source, ...args) => callback(...args)" of upstream. The overloads below
    // make it, because the types of the arguments are in their signature.
    private Task<IAsyncDisposable> ExposeFunctionAsync(string name, Delegate binding) => RunOnDispatcherAsync<IAsyncDisposable>(async () =>
    {
        var result = await _channel.ExposeBindingAsync(new() { Name = name }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        _bindings[name] = binding;
        return DisposableObject.From(result.Disposable);
    });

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

    // .NET: the handler is an Action<IRoute> or a Func<IRoute, Task>, see RouteHandler.
    internal Task<IAsyncDisposable> RouteAsync(URLMatch url, Delegate handler, BrowserContextRouteOptions? options = default) => WrapApiCallAsync<IAsyncDisposable>(
        async () =>
        {
            _routes.Insert(0, new RouteHandler(_options.BaseURL, url, handler, options?.Times));
            await UpdateInterceptionPatternsAsync().ConfigureAwait(false);
            return new DisposableStub(() => UnrouteAsync(url, handler));
        },
        new() { Title = "Route requests" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(string url, Action<IRoute> handler, BrowserContextRouteOptions? options = default)
        => RouteAsync(new URLMatch { Glob = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Regex url, Action<IRoute> handler, BrowserContextRouteOptions? options = default)
        => RouteAsync(new URLMatch { RegExp = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Func<string, bool> url, Action<IRoute> handler, BrowserContextRouteOptions? options = default)
        => RouteAsync(new URLMatch { Function = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(string url, Func<IRoute, Task> handler, BrowserContextRouteOptions? options = default)
        => RouteAsync(new URLMatch { Glob = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Regex url, Func<IRoute, Task> handler, BrowserContextRouteOptions? options = default)
        => RouteAsync(new URLMatch { RegExp = url }, handler, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> RouteAsync(Func<string, bool> url, Func<IRoute, Task> handler, BrowserContextRouteOptions? options = default)
        => RouteAsync(new URLMatch { Function = url }, handler, options);

    // .NET: the handler is an Action<IWebSocketRoute>, see WebSocketRouteHandler.
    private Task RouteWebSocketAsync(URLMatch url, Delegate handler) => WrapApiCallAsync(
        async () =>
        {
            _webSocketRoutes.Insert(0, new WebSocketRouteHandler(_options.BaseURL, url, handler));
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

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task RouteFromHARAsync(string har, BrowserContextRouteFromHAROptions? options = default) => RunOnDispatcherAsync(async () =>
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
                Tracing,
                har,
                null,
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
        await harRouter.AddContextRouteAsync(this).ConfigureAwait(false);
    });

    private void DisposeHarRouters()
    {
        foreach (var router in _harRouters)
        {
            router.Dispose();
        }
        _harRouters = new();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task UnrouteAllAsync(BrowserContextUnrouteAllOptions? options = default) => WrapApiCallAsync(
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

    private async Task UpdateInterceptionPatternsAsync()
    {
        var patterns = RouteHandler.PrepareInterceptionPatterns(_routes);
        await _channel.SetNetworkInterceptionPatternsAsync(new() { Patterns = patterns }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    private async Task UpdateWebSocketInterceptionPatternsAsync()
    {
        var patterns = WebSocketRouteHandler.PrepareInterceptionPatterns(_webSocketRoutes);
        await _channel.SetWebSocketInterceptionPatternsAsync(new() { Patterns = patterns }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal string? EffectiveCloseReason()
    {
        return !string.IsNullOrEmpty(_closeReason) ? _closeReason : _browser?._closeReason;
    }

    // .NET: waitForEvent(event, optionsOrPredicate) of upstream is a pair of methods per event in
    // the API, below. optionsOrPredicate is the predicate and the timeout of their options, and
    // "action" is the action of RunAndWaitForXxxAsync(), see Waiter.WaitForEventAsync().
    private Task<T> WaitForEventAsync<T>(PlaywrightEvent<T> @event, Func<T, bool>? predicate, float? timeout, Func<Task>? action = null) => WrapApiCallAsync(async () =>
    {
        var timeoutOptions = _timeoutSettings.Timeout(timeout);
        var waiter = Waiter.CreateForEvent(this, @event.Name);
        waiter.RejectOnTimeout(timeoutOptions, $"Timeout {timeoutOptions.Timeout.ToJsString()}ms exceeded while waiting for event \"{@event.Name}\"");
        if (@event.Name != Events.BrowserContext.Close.Name)
        {
            waiter.RejectOnEvent(this, Events.BrowserContext.Close, () => new TargetClosedException(EffectiveCloseReason()));
        }
        var result = await waiter.WaitForEventAsync(this, @event, predicate, action).ConfigureAwait(false);
        await waiter.WaitForActionAsync().ConfigureAwait(false);
        waiter.Dispose();
        return result;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IConsoleMessage> WaitForConsoleMessageAsync(BrowserContextWaitForConsoleMessageOptions? options = default)
        => WaitForEventAsync(Events.BrowserContext.Console, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IConsoleMessage> RunAndWaitForConsoleMessageAsync(Func<Task> action, BrowserContextRunAndWaitForConsoleMessageOptions? options = default)
        => WaitForEventAsync(Events.BrowserContext.Console, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IPage> WaitForPageAsync(BrowserContextWaitForPageOptions? options = default)
        => WaitForEventAsync(Events.BrowserContext.Page, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IPage> RunAndWaitForPageAsync(Func<Task> action, BrowserContextRunAndWaitForPageOptions? options = default)
        => WaitForEventAsync(Events.BrowserContext.Page, options?.Predicate, options?.Timeout, action);

    // .NET: a storage state is a JSON string in the API: the method returns the text, and
    // writes the same text to the file.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> StorageStateAsync(BrowserContextStorageStateOptions? options = default)
    {
        var state = await _channel.StorageStateAsync(new() { IndexedDB = options?.IndexedDB, Opfs = options?.Opfs, Credentials = options?.Credentials }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        string json = StringifyStorageState(state, _type, ValidatorToWireContext());
        string? path = options?.Path;
        if (!string.IsNullOrEmpty(path))
        {
            await FileUtils.MkdirIfNeededAsync(path!).ConfigureAwait(false);
            await Task.Run(() => File.WriteAllText(path, json)).ConfigureAwait(false);
        }
        return json;
    }

    // .NET: the argument is the path of a file, there is no overload that takes a storage state.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetStorageStateAsync(string storageStatePath) => RunOnDispatcherAsync(async () =>
    {
        var state = await PrepareStorageStateAsync(null, storageStatePath).ConfigureAwait(false);
        await _connection.Dispatcher.SwitchTo();
        await _channel.SetStorageStateAsync(new() { StorageState = new() { Cookies = state.Cookies, Origins = state.Origins, Credentials = state.Credentials } }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    });

    public IReadOnlyList<IPage> BackgroundPages => Array.Empty<IPage>();

    // .NET: no serviceWorkers() in the API.

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ICDPSession> NewCDPSessionAsync(IPage page)
    {
        // channelOwner.ts's validation messages don't handle the pseudo-union type, so we're explicit here
        var pageImpl = page as Page;
        if (pageImpl == null)
        {
            throw new ArgumentException("page: expected Page or Frame");
        }
        var result = await _channel.NewCDPSessionAsync(new() { Page = pageImpl._channel }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return CDPSession.From(result.Session);
    }

    // .NET: the union "Page | Frame" of upstream is two overloads.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ICDPSession> NewCDPSessionAsync(IFrame page)
    {
        var frameImpl = page as Frame;
        if (frameImpl == null)
        {
            throw new ArgumentException("page: expected Page or Frame");
        }
        var result = await _channel.NewCDPSessionAsync(new() { Frame = frameImpl._channel }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return CDPSession.From(result.Session);
    }

    internal void OnClose()
    {
        _closingStatus = "closed";
        if (_browser != null)
        {
            CopyOnWrite.Remove(ref _browser._contexts, this);
        }
        _browser?._browserType._playwright.Selectors._contextsForSelectors.Remove(this);
        DisposeHarRouters();
        Tracing.ResetStackCounter();
        APIRequest._tracing.ResetStackCounter();
        Close?.Invoke(this, this);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task CloseAsync(BrowserContextCloseOptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        if (IsClosed)
        {
            return;
        }
        _closeReason = options?.Reason;
        _closingStatus = "closing";
        await APIRequest.DisposeAsync(options?.Reason).ConfigureAwait(false);
        await _instrumentation.RunBeforeCloseBrowserContextAsync(this).ConfigureAwait(false);
        // .NET: a listener of the instrumentation may end on another thread.
        await _connection.Dispatcher.SwitchTo();
        ExceptionDispatchInfo? harError = null;
        try
        {
            await Tracing.ExportAllHarsAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            harError = ExceptionDispatchInfo.Capture(e);
        }
        await _channel.CloseAsync(new() { Reason = options?.Reason }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        await _closedPromise.Task.ConfigureAwait(false);
        harError?.Throw();
    });

    // .NET: a storage state is a JSON string (StorageState) or the path of a file with one
    // (StorageStatePath), where upstream has an object or a path. So both get parsed, and only
    // an error of the file is rewritten. The path wins when both are set, as before. The file
    // is read on the thread pool: the caller switches back to the dispatcher thread.
    private static async Task<channels.BrowserNewContextParamsStorageState> PrepareStorageStateAsync(string? storageState, string? storageStatePath)
    {
        if (storageState != null && string.IsNullOrEmpty(storageStatePath))
        {
            return ParseStorageState(storageState);
        }
        string json;
        try
        {
            json = await Task.Run(() => File.ReadAllText(storageStatePath!)).ConfigureAwait(false);
            JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 1000 }).Dispose();
        }
        catch (Exception e)
        {
            throw Errors.RewriteErrorMessage(e, $"Error reading storage state from {storageStatePath}:\n" + e.Message);
        }
        return ParseStorageState(json);
    }

    // .NET: "JSON.parse()" of a storage state. The params have a protocol object, which the
    // validator of the params makes from JSON, as it does for a message of the driver. The
    // validator also checks it, as upstream does on the way to the wire:
    // "storageState.cookies[0].name: expected string, got undefined".
    // The result is the params of the method, which have the storage state: the ones of
    // Browser.newContext, and the ones of Playwright.newRequest for APIRequest.NewContextAsync().
    internal static TParams ParseStorageState<TParams>(string json, string type, string method)
    {
        var @params = JsonSerializer.SerializeToElement(new Dictionary<string, JsonElement> { ["storageState"] = JsonSerializer.Deserialize<JsonElement>(json) });
        var validatorContext = new channels.ValidatorContext
        {
            TChannelImpl = (names, arg, path, context) => throw new channels.ValidationException($"{path}: unexpected channel"),
            Binary = "fromBase64",
            IsUnderTest = DebugUtils.IsUnderTest,
        };
        var validator = channels.ValidatorPrimitives.FindValidator(type, method, "Params");
        return (TParams)validator(@params, string.Empty, validatorContext)!;
    }

    private static channels.BrowserNewContextParamsStorageState ParseStorageState(string json)
    {
        return ParseStorageState<channels.BrowserNewContextParams>(json, "Browser", "newContext").StorageState!;
    }

    // .NET: "JSON.stringify(state)" of a storage state. The validator makes what the JSON
    // serializer writes from the protocol object, with the names of the protocol. The text has
    // no indentation and the escapes of System.Text.Json, as before. "type" is the type of
    // the object whose storageState() gave the state.
    internal static string StringifyStorageState(object state, string type, channels.ValidatorContext validatorContext)
    {
        var validator = channels.ValidatorPrimitives.FindValidator(type, "storageState", "Result");
        return JsonSerializer.Serialize(validator(state, string.Empty, validatorContext));
    }

    // .NET: "...options" of upstream is every option written out, into the params that the
    // caller made: newContext() and launchPersistentContext() have params of their own, and
    // both have the context options (IContextOptionsMixin). The options of the selectors are
    // not options of the API, see Selectors.WithSelectorOptions(). The files of the storage
    // state and of the client certificates are read on the thread pool: the caller switches
    // back to the dispatcher thread.
    internal static async Task PrepareBrowserContextParamsAsync(BrowserNewContextOptions? options, channels.IContextOptionsMixin contextParams)
    {
        options ??= new();
        if (options.ExtraHTTPHeaders != null)
        {
            Network.ValidateHeaders(options.ExtraHTTPHeaders);
        }
        contextParams.Screen = options.ScreenSize != null ? new() { Width = options.ScreenSize.Width, Height = options.ScreenSize.Height } : null;
        contextParams.IgnoreHTTPSErrors = options.IgnoreHTTPSErrors;
        contextParams.JavaScriptEnabled = options.JavaScriptEnabled;
        contextParams.BypassCSP = options.BypassCSP;
        contextParams.UserAgent = options.UserAgent;
        contextParams.Locale = options.Locale;
        contextParams.TimezoneId = options.TimezoneId;
        contextParams.Geolocation = options.Geolocation != null ? new() { Longitude = options.Geolocation.Longitude.ToDouble(), Latitude = options.Geolocation.Latitude.ToDouble(), Accuracy = options.Geolocation.Accuracy.ToDouble() } : null;
        contextParams.Permissions = options.Permissions?.ToList();
        contextParams.Offline = options.Offline;
        contextParams.DeviceScaleFactor = options.DeviceScaleFactor.ToDouble();
        contextParams.IsMobile = options.IsMobile;
        contextParams.HasTouch = options.HasTouch;
        contextParams.BaseURL = options.BaseURL;
        // .NET: "recordVideo" is flat in the options: RecordVideoDir, RecordVideoSize and
        // RecordVideoFps. There is one when the directory is set, and the other two need it.
        if (string.IsNullOrEmpty(options.RecordVideoDir) && options.RecordVideoSize != null)
        {
            throw new PlaywrightException("\"RecordVideoSize\" option requires \"RecordVideoDir\" to be specified");
        }
        if (string.IsNullOrEmpty(options.RecordVideoDir) && options.RecordVideoFps != null)
        {
            throw new PlaywrightException("\"RecordVideoFps\" option requires \"RecordVideoDir\" to be specified");
        }
        contextParams.RecordVideo = !string.IsNullOrEmpty(options.RecordVideoDir)
            ? new()
            {
                Dir = options.RecordVideoDir,
                Size = options.RecordVideoSize != null ? new() { Width = options.RecordVideoSize.Width, Height = options.RecordVideoSize.Height } : null,
                Fps = options.RecordVideoFps,
            }
            : null;
        contextParams.StrictSelectors = options.StrictSelectors;
        // .NET: ViewportSize.NoViewport, a size with a width of -1, stands for "viewport: null".
        bool noViewport = options.ViewportSize?.Width == -1;
        contextParams.Viewport = options.ViewportSize == null || noViewport ? null : new() { Width = options.ViewportSize.Width, Height = options.ViewportSize.Height };
        contextParams.NoDefaultViewport = noViewport;
        contextParams.ExtraHTTPHeaders = options.ExtraHTTPHeaders != null ? Headers.HeadersObjectToArray(options.ExtraHTTPHeaders) : null;
        // .NET: "proxy" and "storageState" are not context options of the protocol: only the
        // params of newContext() have them. A persistent context has the proxy of its launch options.
        if (contextParams is channels.BrowserNewContextParams newContextParams)
        {
            newContextParams.Proxy = options.Proxy != null ? new() { Server = options.Proxy.Server, Bypass = options.Proxy.Bypass, Username = options.Proxy.Username, Password = options.Proxy.Password } : null;
            newContextParams.StorageState = !string.IsNullOrEmpty(options.StorageState) || !string.IsNullOrEmpty(options.StorageStatePath) ? await PrepareStorageStateAsync(options.StorageState, options.StorageStatePath).ConfigureAwait(false) : null;
        }
        contextParams.ServiceWorkers = options.ServiceWorkers.ToValueString();
        // .NET: the member Null of an enum stands for the null of upstream.
        contextParams.ColorScheme = options.ColorScheme == ColorScheme.Null ? "no-override" : options.ColorScheme.ToValueString();
        contextParams.ReducedMotion = options.ReducedMotion == ReducedMotion.Null ? "no-override" : options.ReducedMotion.ToValueString();
        contextParams.ForcedColors = options.ForcedColors == ForcedColors.Null ? "no-override" : options.ForcedColors.ToValueString();
        contextParams.Contrast = options.Contrast == Contrast.Null ? "no-override" : options.Contrast.ToValueString();
        contextParams.AcceptDownloads = ToAcceptDownloadsProtocol(options.AcceptDownloads);
        // .NET: the certificates of the context options and the ones of a request context are
        // two classes of the protocol.
        contextParams.ClientCertificates = (await ToClientCertificatesProtocolAsync(options.ClientCertificates).ConfigureAwait(false))
            ?.Select(cert => new channels.ContextOptionsClientCertificates { Origin = cert.Origin, Cert = cert.Cert, Key = cert.Key, Pfx = cert.Pfx, Passphrase = cert.Passphrase }).ToList();
        contextParams.HttpCredentials = ToHttpCredentialsProtocol(options.HttpCredentials, options.HttpCredentialsList);
        if (contextParams.RecordVideo != null && !string.IsNullOrEmpty(contextParams.RecordVideo.Dir))
        {
            contextParams.RecordVideo.Dir = Path.GetFullPath(contextParams.RecordVideo.Dir);
        }
    }

    // .NET: the union "HttpCredentials | HttpCredentials[]" of upstream is two options,
    // HttpCredentials and HttpCredentialsList.
    internal static List<channels.HttpCredentials>? ToHttpCredentialsProtocol(HttpCredentials? credentials, IEnumerable<HttpCredentials>? credentialsList = null)
    {
        if (credentials == null && credentialsList == null)
        {
            return null;
        }
        var list = (credentialsList ?? new[] { credentials! })
            .Select(c => new channels.HttpCredentials { Username = c.Username, Password = c.Password, Origin = c.Origin, Send = c.Send.ToValueString() })
            .ToList();
        return list.Count > 0 ? list : null;
    }

    private static string? ToAcceptDownloadsProtocol(bool? acceptDownloads)
    {
        if (acceptDownloads == null)
        {
            return null;
        }
        if (acceptDownloads.Value)
        {
            return "accept";
        }
        return "deny";
    }

    internal static async Task<List<channels.PlaywrightNewRequestParamsClientCertificates>?> ToClientCertificatesProtocolAsync(IEnumerable<ClientCertificate>? certs)
    {
        if (certs == null)
        {
            return null;
        }

        static async Task<byte[]?> BufferizeContentAsync(byte[]? value, string? filePath)
        {
            if (value != null)
            {
                return value;
            }
            if (!string.IsNullOrEmpty(filePath))
            {
                return await Task.Run(() => File.ReadAllBytes(filePath!)).ConfigureAwait(false);
            }
            return null;
        }

        return (await Task.WhenAll(certs.Select(async cert => new channels.PlaywrightNewRequestParamsClientCertificates
        {
            Origin = cert.Origin,
            Cert = await BufferizeContentAsync(cert.Cert, cert.CertPath).ConfigureAwait(false),
            Key = await BufferizeContentAsync(cert.Key, cert.KeyPath).ConfigureAwait(false),
            Pfx = await BufferizeContentAsync(cert.Pfx, cert.PfxPath).ConfigureAwait(false),
            Passphrase = cert.Passphrase,
        })).ConfigureAwait(false)).ToList();
    }
}
