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
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/network.ts.

// .NET: NetworkCookie, SetNetworkCookieParam, ResourceTiming and RequestSizes of upstream are
// Cookie, RequestTimingResult and RequestSizesResult of the API. ClearNetworkCookieOptions is
// BrowserContextClearCookiesOptions, with a property per alternative of "string | RegExp".

internal static partial class Network
{
    internal static channels.BrowserContextClearCookiesParams ToClearCookiesParams(BrowserContextClearCookiesOptions? options)
    {
        var nameRegex = options?.NameRegex?.GetSourceAndFlags();
        var domainRegex = options?.DomainRegex?.GetSourceAndFlags();
        var pathRegex = options?.PathRegex?.GetSourceAndFlags();
        return new()
        {
            Name = options?.Name ?? options?.NameString,
            NameRegexSource = nameRegex?.Source,
            NameRegexFlags = nameRegex?.Flags,
            Domain = options?.Domain ?? options?.DomainString,
            DomainRegexSource = domainRegex?.Source,
            DomainRegexFlags = domainRegex?.Flags,
            Path = options?.Path ?? options?.PathString,
            PathRegexSource = pathRegex?.Source,
            PathRegexFlags = pathRegex?.Flags,
        };
    }
}

internal class SerializedFallbackOverrides
{
    public string? Url { get; set; }

    public string? Method { get; set; }

    public IEnumerable<KeyValuePair<string, string>>? Headers { get; set; }

    public byte[]? PostDataBuffer { get; set; }
}

// .NET: the options of ContinueAsync(), FallbackAsync() and FetchAsync(), which are three
// classes. PostData is a byte[] in all of them.
internal class FallbackOverrides
{
    public string? Url { get; set; }

    public string? Method { get; set; }

    public IEnumerable<KeyValuePair<string, string>>? Headers { get; set; }

    public byte[]? PostData { get; set; }
}

internal class Request : ChannelOwner<channels.RequestChannel, channels.RequestInitializer>, IRequest
{
    private readonly Request? _redirectedFrom;
    private Request? _redirectedTo;
    internal string? _failureText;
    internal Response? _response;
    private readonly RawHeaders _provisionalHeaders;
    private Task<RawHeaders>? _actualHeadersPromise;
    internal RequestTimingResult _timing;
    private readonly SerializedFallbackOverrides _fallbackOverrides = new();

    internal static Request From(channels.RequestChannel request)
    {
        return (Request)request._object!;
    }

    internal static Request? FromNullable(channels.RequestChannel? request)
    {
        return request != null ? From(request) : null;
    }

    internal Request(ChannelOwner parent, string type, string guid, channels.RequestInitializer initializer) : base(parent, type, guid, initializer)
    {
        _redirectedFrom = FromNullable(initializer.RedirectedFrom);
        if (_redirectedFrom != null)
        {
            _redirectedFrom._redirectedTo = this;
        }
        _provisionalHeaders = new RawHeaders(initializer.Headers);
        _timing = new()
        {
            StartTime = 0,
            DomainLookupStart = -1,
            DomainLookupEnd = -1,
            ConnectStart = -1,
            SecureConnectionStart = -1,
            ConnectEnd = -1,
            RequestStart = -1,
            ResponseStart = -1,
            ResponseEnd = -1,
        };
    }

    public string Url => !string.IsNullOrEmpty(_fallbackOverrides.Url) ? _fallbackOverrides.Url! : _initializer.Url;

    public string ResourceType => _initializer.ResourceType;

    public string Method => !string.IsNullOrEmpty(_fallbackOverrides.Method) ? _fallbackOverrides.Method! : _initializer.Method;

    public string? PostData
    {
        get
        {
            byte[]? postData = _fallbackOverrides.PostDataBuffer ?? _initializer.PostData;
            return postData != null ? Encoding.UTF8.GetString(postData) : null;
        }
    }

    public byte[]? PostDataBuffer => _fallbackOverrides.PostDataBuffer ?? _initializer.PostData;

    public JsonElement? PostDataJSON()
    {
        string? postData = PostData;
        if (string.IsNullOrEmpty(postData))
        {
            return null;
        }

        Headers.TryGetValue("content-type", out string? contentType);
        if (contentType?.Contains("application/x-www-form-urlencoded") == true)
        {
            var entries = new Dictionary<string, string>();
            foreach (var entry in ParseURLSearchParams(postData!))
            {
                entries[entry.Key] = entry.Value;
            }
            return JsonSerializer.SerializeToElement(entries);
        }

        try
        {
            return JsonSerializer.Deserialize<JsonElement>(postData!);
        }
        catch (JsonException)
        {
            throw new PlaywrightException("POST data is not a valid JSON object: " + postData);
        }
    }

    // .NET: the entries of "new URLSearchParams(postData)".
    private static List<KeyValuePair<string, string>> ParseURLSearchParams(string init)
    {
        var result = new List<KeyValuePair<string, string>>();
        if (init.StartsWith("?", StringComparison.Ordinal))
        {
            init = init.Substring(1);
        }
        foreach (string sequence in init.Split('&'))
        {
            if (sequence.Length == 0)
            {
                continue;
            }
            int equalsIndex = sequence.IndexOf('=');
            string name = equalsIndex == -1 ? sequence : sequence.Substring(0, equalsIndex);
            string value = equalsIndex == -1 ? string.Empty : sequence.Substring(equalsIndex + 1);
            result.Add(new(WebUtility.UrlDecode(name), WebUtility.UrlDecode(value)));
        }
        return result;
    }

    // @deprecated
    public Dictionary<string, string> Headers
    {
        get
        {
            if (_fallbackOverrides.Headers != null)
            {
                return RawHeaders.FromHeadersObjectLossy(_fallbackOverrides.Headers).Headers();
            }
            return _provisionalHeaders.Headers();
        }
    }

    internal async Task<RawHeaders> ActualHeadersAsync()
    {
        if (_fallbackOverrides.Headers != null)
        {
            return RawHeaders.FromHeadersObjectLossy(_fallbackOverrides.Headers);
        }

        if (_actualHeadersPromise == null)
        {
            async Task<RawHeaders> RawRequestHeadersAsync()
            {
                var result = await _channel.RawRequestHeadersAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
                return new RawHeaders(result.Headers);
            }
            _actualHeadersPromise = RawRequestHeadersAsync();
        }
        var headers = await _actualHeadersPromise.ConfigureAwait(false);
        // .NET: the task can be the one of another call.
        await _connection.Dispatcher.SwitchTo();
        return headers;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<Dictionary<string, string>> AllHeadersAsync() => WrapApiCallAsync(
        async () =>
        {
            return (await ActualHeadersAsync().ConfigureAwait(false)).Headers();
        },
        new() { Internal = true });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<Header>> HeadersArrayAsync() => WrapApiCallAsync<IReadOnlyList<Header>>(
        async () =>
        {
            return (await ActualHeadersAsync().ConfigureAwait(false)).HeadersArray().Select(header => new Header { Name = header.Name, Value = header.Value }).ToList();
        },
        new() { Internal = true });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<string?> HeaderValueAsync(string name) => WrapApiCallAsync(
        async () =>
        {
            return (await ActualHeadersAsync().ConfigureAwait(false)).Get(name);
        },
        new() { Internal = true });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IResponse?> ResponseAsync()
    {
        return Response.FromNullable((await _channel.ResponseAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Response);
    }

    internal async Task<Response?> InternalResponseAsync()
    {
        return Response.FromNullable((await _channel.ResponseAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Response);
    }

    public IResponse? ExistingResponse => _response;

    public IFrame Frame
    {
        get
        {
            if (_initializer.Frame == null)
            {
                if (ServiceWorker() == null)
                {
                    throw new PlaywrightException("Assertion error");
                }
                throw new PlaywrightException("Service Worker requests do not have an associated frame.");
            }
            var frame = Impl.Frame.From(_initializer.Frame);
            if (frame._page == null)
            {
                throw new PlaywrightException(
                    "Frame for this navigation request is not available, because the request\n" +
                    "was issued before the frame is created. You can check whether the request\n" +
                    "is a navigation request by reading the IsNavigationRequest property.");
            }
            return frame;
        }
    }

    internal Page? SafePage()
    {
        return Impl.Frame.FromNullable(_initializer.Frame)?._page;
    }

    // .NET: IRequest has no ServiceWorker. The method is for Frame and TargetClosedScope().
    internal Worker? ServiceWorker()
    {
        return _initializer.ServiceWorker != null ? Worker.From(_initializer.ServiceWorker) : null;
    }

    public bool IsNavigationRequest => _initializer.IsNavigationRequest;

    public IRequest? RedirectedFrom => _redirectedFrom;

    public IRequest? RedirectedTo => _redirectedTo;

    // .NET: the text of the error, and not an object with it.
    public string? Failure => _failureText;

    public RequestTimingResult Timing => _timing;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<RequestSizesResult> SizesAsync() => RunOnDispatcherAsync(async () =>
    {
        var response = (Response?)await ResponseAsync().ConfigureAwait(false);
        if (response == null)
        {
            throw new PlaywrightException("Unable to fetch sizes for failed request");
        }
        var sizes = (await response._channel.SizesAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Sizes;
        return new RequestSizesResult
        {
            RequestBodySize = sizes.RequestBodySize,
            RequestHeadersSize = sizes.RequestHeadersSize,
            ResponseBodySize = sizes.ResponseBodySize,
            ResponseHeadersSize = sizes.ResponseHeadersSize,
        };
    });

    internal void SetResponseEndTiming(double responseEndTiming)
    {
        _timing.ResponseEnd = (float)responseEndTiming;
        if (_timing.ResponseStart == -1)
        {
            _timing.ResponseStart = (float)responseEndTiming;
        }
    }

    internal Request FinalRequest()
    {
        return _redirectedTo != null ? _redirectedTo.FinalRequest() : this;
    }

    internal void ApplyFallbackOverrides(FallbackOverrides overrides)
    {
        if (!string.IsNullOrEmpty(overrides.Url))
        {
            _fallbackOverrides.Url = overrides.Url;
        }
        if (!string.IsNullOrEmpty(overrides.Method))
        {
            _fallbackOverrides.Method = overrides.Method;
        }
        if (overrides.Headers != null)
        {
            _fallbackOverrides.Headers = overrides.Headers;
        }

        // .NET: PostData is a byte[], there is no string and no object to serialize.
        if (overrides.PostData != null)
        {
            _fallbackOverrides.PostDataBuffer = overrides.PostData;
        }
    }

    internal SerializedFallbackOverrides FallbackOverridesForContinue()
    {
        return _fallbackOverrides;
    }

    internal LongStandingScope TargetClosedScope()
    {
        return ServiceWorker()?._closedScope ?? SafePage()?._closedOrCrashedScope ?? new LongStandingScope(_connection.Dispatcher);
    }
}

internal class Route : ChannelOwner<channels.RouteChannel, channels.RouteInitializer>, IRoute
{
    private ManualPromise<bool>? _handlingPromise;
    private ManualPromise<bool>? _didThrowPromise;
    internal BrowserContext _context = null!;

    internal static Route From(channels.RouteChannel route)
    {
        return (Route)route._object!;
    }

    internal Route(ChannelOwner parent, string type, string guid, channels.RouteInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    public IRequest Request => Impl.Request.From(_initializer.Request);

    private async Task RaceWithTargetCloseAsync(Task promise)
    {
        // When page closes or crashes, we catch any potential rejects from this Route.
        // Note that page could be missing when routing popup's initial request that
        // does not have a Page initialized just yet.
        // .NET: SafeRaceAsync() takes a task with a result.
        async Task<bool> WithResultAsync()
        {
            await promise.ConfigureAwait(false);
            return true;
        }
        await ((Request)Request).TargetClosedScope().SafeRaceAsync(WithResultAsync()).ConfigureAwait(false);
    }

    internal (Task<bool> HandledPromise, Task DidThrowPromise) StartHandling()
    {
        _handlingPromise = new ManualPromise<bool>(_connection.Dispatcher);
        _didThrowPromise = new ManualPromise<bool>(_connection.Dispatcher);
        return (_handlingPromise.Task, _didThrowPromise.Task);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task FallbackAsync(RouteFallbackOptions? options = default) => RunOnDispatcherAsync(() =>
    {
        CheckNotHandled();
        ((Request)Request).ApplyFallbackOverrides(new() { Url = options?.Url, Method = options?.Method, Headers = options?.Headers, PostData = options?.PostData });
        ReportHandled(false);
        return Task.CompletedTask;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task AbortAsync(string? errorCode = default) => RunOnDispatcherAsync(async () =>
    {
        await HandleRouteAsync(async () =>
        {
            await RaceWithTargetCloseAsync(_channel.AbortAsync(new() { ErrorCode = errorCode }, TimeoutSettings.NoTimeout)).ConfigureAwait(false);
        }).ConfigureAwait(false);
    });

    internal Task RedirectNavigationRequestAsync(string url) => RunOnDispatcherAsync(async () =>
    {
        await HandleRouteAsync(async () =>
        {
            await RaceWithTargetCloseAsync(_channel.RedirectNavigationRequestAsync(new() { Url = url }, TimeoutSettings.NoTimeout)).ConfigureAwait(false);
        }).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> FetchAsync(RouteFetchOptions? options = default) => WrapApiCallAsync(async () =>
    {
        // .NET: "url" and "request" are parameters of InnerFetchAsync(), and the options of
        // FetchAsync() are written out into the options of a fetch.
        var fetchOptions = new APIRequestContextOptions
        {
            DataByte = options?.PostData,
            Headers = options?.Headers,
            MaxRedirects = options?.MaxRedirects,
            MaxRetries = options?.MaxRetries,
            Method = options?.Method,
            Timeout = options?.Timeout,
        };
        return await _context.APIRequest.InnerFetchAsync(options?.Url, Request, fetchOptions).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task FulfillAsync(RouteFulfillOptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        await HandleRouteAsync(async () =>
        {
            await InnerFulfillAsync(options).ConfigureAwait(false);
        }).ConfigureAwait(false);
    });

    private async Task HandleRouteAsync(Func<Task> callback)
    {
        CheckNotHandled();
        var didThrowPromise = _didThrowPromise!;
        try
        {
            await callback().ConfigureAwait(false);
            ReportHandled(true);
        }
        catch (Exception)
        {
            didThrowPromise.Resolve(true);
            throw;
        }
    }

    private async Task InnerFulfillAsync(RouteFulfillOptions? options)
    {
        string? fetchResponseUid = null;
        int? statusOption = options?.Status;
        var headersOption = options?.Headers;
        // .NET: the union "string | Buffer" of the body is Body and BodyBytes.
        string? body = options?.Body;
        byte[]? bodyBytes = options?.BodyBytes;

        if (options?.Json != null)
        {
            if (!(options.Body == null && options.BodyBytes == null))
            {
                // .NET: an ArgumentException, as before the port.
                throw new ArgumentException("Can specify either body or json parameters");
            }
            body = Fetch.JsonStringify(options.Json);
        }

        if (options?.Response is APIResponse response)
        {
            statusOption ??= response.Status;
            headersOption ??= response.Headers;
            if (body == null && bodyBytes == null && options.Path == null)
            {
                if (response._request._connection == _connection)
                {
                    fetchResponseUid = response.FetchUid();
                }
                else
                {
                    try
                    {
                        bodyBytes = await response.BodyAsync().ConfigureAwait(false);
                    }
                    finally
                    {
                        // .NET: a call of another connection.
                        await _connection.Dispatcher.SwitchTo();
                    }
                }
            }
        }

        bool isBase64 = false;
        int length = 0;
        if (!string.IsNullOrEmpty(options?.Path))
        {
            // .NET: netstandard2.0 has no File.ReadAllBytesAsync().
            string path = options!.Path!;
            byte[] buffer;
            try
            {
                buffer = await Task.Run(() => File.ReadAllBytes(path)).ConfigureAwait(false);
            }
            finally
            {
                await _connection.Dispatcher.SwitchTo();
            }
            body = Convert.ToBase64String(buffer);
            isBase64 = true;
            length = buffer.Length;
        }
        else if (body != null)
        {
            isBase64 = false;
            length = Encoding.UTF8.GetByteCount(body);
        }
        else if (bodyBytes != null)
        {
            length = bodyBytes.Length;
            body = Convert.ToBase64String(bodyBytes);
            isBase64 = true;
        }

        var headers = new Dictionary<string, string>();
        if (headersOption != null)
        {
            foreach (var header in headersOption)
            {
                headers[header.Key.ToLowerInvariant()] = header.Value;
            }
        }
        if (!string.IsNullOrEmpty(options?.ContentType))
        {
            headers["content-type"] = options!.ContentType!;
        }
        else if (options?.Json != null)
        {
            if (!headers.ContainsKey("content-type"))
            {
                headers["content-type"] = "application/json";
            }
        }
        else if (!string.IsNullOrEmpty(options?.Path))
        {
            headers["content-type"] = MimeType.GetMimeTypeForPath(options!.Path!) ?? "application/octet-stream";
        }
        if (length != 0 && !headers.ContainsKey("content-length"))
        {
            headers["content-length"] = length.ToJsString();
        }

        await RaceWithTargetCloseAsync(_channel.FulfillAsync(
            new()
            {
                Status = statusOption == null || statusOption == 0 ? 200 : statusOption,
                Headers = Headers.HeadersObjectToArray(headers),
                Body = body,
                IsBase64 = isBase64,
                FetchResponseUid = fetchResponseUid,
            },
            TimeoutSettings.NoTimeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ContinueAsync(RouteContinueOptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        await HandleRouteAsync(async () =>
        {
            ((Request)Request).ApplyFallbackOverrides(new() { Url = options?.Url, Method = options?.Method, Headers = options?.Headers, PostData = options?.PostData });
            await InnerContinueAsync(false /* isFallback */).ConfigureAwait(false);
        }).ConfigureAwait(false);
    });

    internal void CheckNotHandled()
    {
        if (_handlingPromise == null)
        {
            // .NET: an InvalidOperationException, as before the port.
            throw new InvalidOperationException("Route is already handled!");
        }
    }

    internal void ReportHandled(bool done)
    {
        var chain = _handlingPromise!;
        _handlingPromise = null;
        _didThrowPromise = null;
        chain.Resolve(done);
    }

    internal async Task InnerContinueAsync(bool isFallback)
    {
        var options = ((Request)Request).FallbackOverridesForContinue();
        await RaceWithTargetCloseAsync(_channel.ContinueAsync(
            new()
            {
                Url = options.Url,
                Method = options.Method,
                Headers = options.Headers != null ? Headers.HeadersObjectToArray(options.Headers) : null,
                PostData = options.PostDataBuffer,
                IsFallback = isFallback,
            },
            TimeoutSettings.NoTimeout)).ConfigureAwait(false);
    }
}

internal class WebSocketRoute : ChannelOwner<channels.WebSocketRouteChannel, channels.WebSocketRouteInitializer>, IWebSocketRoute
{
    internal static WebSocketRoute From(channels.WebSocketRouteChannel route)
    {
        return (WebSocketRoute)route._object!;
    }

    private Action<IWebSocketFrame>? _onPageMessage;
    private Action<int?, string?>? _onPageClose;
    private Action<IWebSocketFrame>? _onServerMessage;
    private Action<int?, string?>? _onServerClose;
    private readonly ServerWebSocketRoute _server;
    private bool _connected;

    internal WebSocketRoute(ChannelOwner parent, string type, string guid, channels.WebSocketRouteInitializer initializer) : base(parent, type, guid, initializer)
    {
        _server = new ServerWebSocketRoute(this);

        _channel.MessageFromPage += e =>
        {
            if (_onPageMessage != null)
            {
                _onPageMessage(new WebSocketFrame(e.Message, e.IsBase64));
            }
            else if (_connected)
            {
                _channel.SendToServerAsync(new() { Message = e.Message, IsBase64 = e.IsBase64 }, TimeoutSettings.NoTimeout).IgnoreException();
            }
        };

        _channel.MessageFromServer += e =>
        {
            if (_onServerMessage != null)
            {
                _onServerMessage(new WebSocketFrame(e.Message, e.IsBase64));
            }
            else
            {
                _channel.SendToPageAsync(new() { Message = e.Message, IsBase64 = e.IsBase64 }, TimeoutSettings.NoTimeout).IgnoreException();
            }
        };

        _channel.ClosePage += e =>
        {
            if (_onPageClose != null)
            {
                _onPageClose(e.Code, e.Reason);
            }
            else
            {
                _channel.CloseServerAsync(new() { Code = e.Code, Reason = e.Reason, WasClean = e.WasClean }, TimeoutSettings.NoTimeout).IgnoreException();
            }
        };

        _channel.CloseServer += e =>
        {
            if (_onServerClose != null)
            {
                _onServerClose(e.Code, e.Reason);
            }
            else
            {
                _channel.ClosePageAsync(new() { Code = e.Code, Reason = e.Reason, WasClean = e.WasClean }, TimeoutSettings.NoTimeout).IgnoreException();
            }
        };
    }

    // .NET: the object literal of "this._server" upstream.
    private sealed class ServerWebSocketRoute : IWebSocketRoute
    {
        private readonly WebSocketRoute _route;

        internal ServerWebSocketRoute(WebSocketRoute route)
        {
            _route = route;
        }

        public void OnMessage(Action<IWebSocketFrame> handler)
        {
            _route._onServerMessage = handler;
        }

        public void OnClose(Action<int?, string?> handler)
        {
            _route._onServerClose = handler;
        }

        public IWebSocketRoute ConnectToServer()
        {
            throw new PlaywrightException("ConnectToServer must be called on the page-side WebSocketRoute");
        }

        public string Url => _route._initializer.Url;

        public IReadOnlyList<string> Protocols => _route._initializer.Protocols.ToList();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public async Task CloseAsync(WebSocketRouteCloseOptions? options = default)
        {
            try
            {
                await _route._channel.CloseServerAsync(new() { Code = options?.Code, Reason = options?.Reason, WasClean = true }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Send(string message)
        {
            _route._channel.SendToServerAsync(new() { Message = message, IsBase64 = false }, TimeoutSettings.NoTimeout).IgnoreException();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Send(byte[] message)
        {
            _route._channel.SendToServerAsync(new() { Message = Convert.ToBase64String(message), IsBase64 = true }, TimeoutSettings.NoTimeout).IgnoreException();
        }
    }

    public string Url => _initializer.Url;

    public IReadOnlyList<string> Protocols => _initializer.Protocols.ToList();

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task CloseAsync(WebSocketRouteCloseOptions? options = default)
    {
        try
        {
            await _channel.ClosePageAsync(new() { Code = options?.Code, Reason = options?.Reason, WasClean = true }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public IWebSocketRoute ConnectToServer()
    {
        if (_connected)
        {
            throw new PlaywrightException("Already connected to the server");
        }
        _connected = true;
        _channel.ConnectAsync(new(), TimeoutSettings.NoTimeout).IgnoreException();
        return _server;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Send(string message)
    {
        _channel.SendToPageAsync(new() { Message = message, IsBase64 = false }, TimeoutSettings.NoTimeout).IgnoreException();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Send(byte[] message)
    {
        _channel.SendToPageAsync(new() { Message = Convert.ToBase64String(message), IsBase64 = true }, TimeoutSettings.NoTimeout).IgnoreException();
    }

    public void OnMessage(Action<IWebSocketFrame> handler)
    {
        _onPageMessage = handler;
    }

    public void OnClose(Action<int?, string?> handler)
    {
        _onPageClose = handler;
    }

    internal async Task AfterHandleAsync()
    {
        if (_connected)
        {
            return;
        }
        // Ensure that websocket is "open" and can send messages without an actual server connection.
        // If this happens after the page has been closed, ignore the error.
        try
        {
            await _channel.EnsureOpenedAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }
}

internal class WebSocketRouteHandler
{
    private readonly string? _baseURL;

    internal URLMatch Url { get; }

    // .NET: an Action<IWebSocketRoute>, or a Func<IWebSocketRoute, Task>.
    internal Delegate Handler { get; }

    internal WebSocketRouteHandler(string? baseURL, URLMatch url, Delegate handler)
    {
        _baseURL = baseURL;
        Url = url;
        Handler = handler;
        // Eagerly validate string globs so that invalid patterns throw at the call site
        // (e.g. page.routeWebSocket()) rather than silently failing later.
        if (url.Glob != null)
        {
            UrlMatch.ResolveGlobToRegexPattern(baseURL, url.Glob, true);
        }
    }

    internal static List<channels.BrowserContextSetWebSocketInterceptionPatternsParamsPatterns> PrepareInterceptionPatterns(List<WebSocketRouteHandler> handlers)
    {
        var patterns = new List<channels.BrowserContextSetWebSocketInterceptionPatternsParamsPatterns>();
        bool all = false;
        foreach (var handler in handlers)
        {
            var serialized = UrlMatch.SerializeURLMatch(handler.Url);
            if (serialized != null)
            {
                patterns.Add(new() { Glob = serialized.Glob, RegexSource = serialized.RegexSource, RegexFlags = serialized.RegexFlags });
            }
            else
            {
                all = true;
            }
        }
        if (all)
        {
            return new() { new() { Glob = "**/*" } };
        }
        return patterns;
    }

    internal bool Matches(string wsURL)
    {
        return UrlMatch.UrlMatches(_baseURL, wsURL, Url, true);
    }

    internal async Task HandleAsync(WebSocketRoute webSocketRoute)
    {
        var handler = Handler;
        await Network.CallHandlerAsync(handler, webSocketRoute).ConfigureAwait(false);
        await webSocketRoute.AfterHandleAsync().ConfigureAwait(false);
    }
}

// .NET: RouteHandlerCallback and WebSocketRouteHandlerCallback are delegates of the API, see
// Network.CallHandlerAsync(). A route handler takes the route only.

internal class Response : ChannelOwner<channels.ResponseChannel, channels.ResponseInitializer>, IResponse
{
    private readonly RawHeaders _provisionalHeaders;
    private Task<RawHeaders>? _actualHeadersPromise;
    private readonly Request _request;
    // .NET: IResponse.FinishedAsync() returns a string, which is always null.
    internal readonly ManualPromise<string?> _finishedPromise;

    internal static Response From(channels.ResponseChannel response)
    {
        return (Response)response._object!;
    }

    internal static Response? FromNullable(channels.ResponseChannel? response)
    {
        return response != null ? From(response) : null;
    }

    internal Response(ChannelOwner parent, string type, string guid, channels.ResponseInitializer initializer) : base(parent, type, guid, initializer)
    {
        _finishedPromise = new ManualPromise<string?>(_connection.Dispatcher);
        _provisionalHeaders = new RawHeaders(initializer.Headers);
        _request = Impl.Request.From(_initializer.Request);
        _request._response = this;
        // .NET: "Object.assign(this._request._timing, this._initializer.timing)".
        _request._timing.StartTime = (float)_initializer.Timing.StartTime;
        _request._timing.DomainLookupStart = (float)_initializer.Timing.DomainLookupStart;
        _request._timing.DomainLookupEnd = (float)_initializer.Timing.DomainLookupEnd;
        _request._timing.ConnectStart = (float)_initializer.Timing.ConnectStart;
        _request._timing.SecureConnectionStart = (float)_initializer.Timing.SecureConnectionStart;
        _request._timing.ConnectEnd = (float)_initializer.Timing.ConnectEnd;
        _request._timing.RequestStart = (float)_initializer.Timing.RequestStart;
        _request._timing.ResponseStart = (float)_initializer.Timing.ResponseStart;
    }

    public string Url => _initializer.Url;

    // Status 0 is for file:// URLs
    public bool Ok => _initializer.Status == 0 || (_initializer.Status >= 200 && _initializer.Status <= 299);

    public int Status => _initializer.Status;

    public string StatusText => _initializer.StatusText;

    public bool FromServiceWorker => _initializer.FromServiceWorker;

    // @deprecated
    public Dictionary<string, string> Headers => _provisionalHeaders.Headers();

    internal async Task<RawHeaders> ActualHeadersAsync()
    {
        if (_actualHeadersPromise == null)
        {
            async Task<RawHeaders> RawResponseHeadersAsync()
            {
                return new RawHeaders((await _channel.RawResponseHeadersAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Headers);
            }
            _actualHeadersPromise = RawResponseHeadersAsync();
        }
        var headers = await _actualHeadersPromise.ConfigureAwait(false);
        // .NET: the task can be the one of another call.
        await _connection.Dispatcher.SwitchTo();
        return headers;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<Dictionary<string, string>> AllHeadersAsync() => RunOnDispatcherAsync(async () =>
    {
        return (await ActualHeadersAsync().ConfigureAwait(false)).Headers();
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<Header>> HeadersArrayAsync() => RunOnDispatcherAsync<IReadOnlyList<Header>>(async () =>
    {
        return (await ActualHeadersAsync().ConfigureAwait(false)).HeadersArray().Select(header => new Header { Name = header.Name, Value = header.Value }).ToList();
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<string?> HeaderValueAsync(string name) => RunOnDispatcherAsync(async () =>
    {
        return (await ActualHeadersAsync().ConfigureAwait(false)).Get(name);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<string>> HeaderValuesAsync(string name) => RunOnDispatcherAsync<IReadOnlyList<string>>(async () =>
    {
        return (await ActualHeadersAsync().ConfigureAwait(false)).GetAll(name);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<string?> FinishedAsync() => RunOnDispatcherAsync(async () =>
    {
        return await _request.TargetClosedScope().RaceAsync(_finishedPromise.Task).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<byte[]> BodyAsync()
    {
        return (await _channel.BodyAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Binary;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> TextAsync()
    {
        byte[] content = await BodyAsync().ConfigureAwait(false);
        return Encoding.UTF8.GetString(content);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<JsonElement?> JsonAsync()
    {
        // .NET: a body of "null" is a JsonElement of the kind Null, as before the port.
        return await JsonAsync<JsonElement>().ConfigureAwait(false);
    }

    // .NET: "JSON.parse(content)" into the type that the caller asked for.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> JsonAsync<T>()
    {
        string content = await TextAsync().ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(content)!;
    }

    public IRequest Request => _request;

    public IFrame Frame => _request.Frame;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ResponseServerAddrResult?> ServerAddrAsync()
    {
        var value = (await _channel.ServerAddrAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
        return value != null ? new() { IpAddress = value.IpAddress, Port = value.Port } : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ResponseSecurityDetailsResult?> SecurityDetailsAsync()
    {
        var value = (await _channel.SecurityDetailsAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
        return value != null ? new() { Issuer = value.Issuer, Protocol = value.Protocol, SubjectName = value.SubjectName, ValidFrom = (float?)value.ValidFrom, ValidTo = (float?)value.ValidTo } : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> HttpVersionAsync()
    {
        return (await _channel.HttpVersionAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }
}

// .NET: a frame is "{ payload: string | Buffer }" upstream, and the message of a
// WebSocketRoute is "string | Buffer". Both are an IWebSocketFrame in the API: Text for a
// string, Binary for a Buffer. A string has its UTF-8 bytes in Binary too, as before the port.
internal class WebSocketFrame : IWebSocketFrame
{
    internal WebSocketFrame(string payload, bool isBase64)
    {
        if (isBase64)
        {
            Binary = Convert.FromBase64String(payload);
        }
        else
        {
            Text = payload;
            Binary = Encoding.UTF8.GetBytes(payload);
        }
    }

    public byte[] Binary { get; }

    public string? Text { get; }
}

internal class WebSocket : ChannelOwner<channels.WebSocketChannel, channels.WebSocketInitializer>, IWebSocket
{
    private readonly Page? _page;
    private readonly Worker? _worker;
    private bool _isClosed;

    internal static WebSocket From(channels.WebSocketChannel webSocket)
    {
        return (WebSocket)webSocket._object!;
    }

    internal WebSocket(ChannelOwner parent, string type, string guid, channels.WebSocketInitializer initializer) : base(parent, type, guid, initializer)
    {
        _isClosed = false;
        _worker = parent as Worker;
        _page = _worker != null ? _worker._page : parent as Page;
        _channel.FrameSent += @event =>
        {
            if (@event.Opcode == 1)
            {
                FrameSent?.Invoke(this, new WebSocketFrame(@event.Data, false));
            }
            else if (@event.Opcode == 2)
            {
                FrameSent?.Invoke(this, new WebSocketFrame(@event.Data, true));
            }
        };
        _channel.FrameReceived += @event =>
        {
            if (@event.Opcode == 1)
            {
                FrameReceived?.Invoke(this, new WebSocketFrame(@event.Data, false));
            }
            else if (@event.Opcode == 2)
            {
                FrameReceived?.Invoke(this, new WebSocketFrame(@event.Data, true));
            }
        };
        _channel.SocketError += e => SocketError?.Invoke(this, e.Error);
        _channel.Close += _ =>
        {
            _isClosed = true;
            Close?.Invoke(this, this);
        };
    }

    public event EventHandler<IWebSocket>? Close;

    public event EventHandler<IWebSocketFrame>? FrameReceived;

    public event EventHandler<IWebSocketFrame>? FrameSent;

    public event EventHandler<string>? SocketError;

    public string Url => _initializer.Url;

    public bool IsClosed => _isClosed;

    // .NET: waitForEvent() is a pair of methods per event, with an action for RunAndWaitForXxxAsync().
    private Task<IWebSocketFrame> WaitForEventAsync(PlaywrightEvent<IWebSocketFrame> @event, Func<IWebSocketFrame, bool>? predicate, float? timeout, Func<Task>? action = null) => WrapApiCallAsync(async () =>
    {
        var timeoutSettings = _page?._timeoutSettings ?? _worker?._context?._timeoutSettings ?? new TimeoutSettings();
        var timeoutOptions = timeoutSettings.Timeout(timeout);
        var waiter = Waiter.CreateForEvent(this, @event.Name);
        waiter.RejectOnTimeout(timeoutOptions, $"Timeout {timeoutOptions.Timeout.ToJsString()}ms exceeded while waiting for event \"{@event.Name}\"");
        waiter.RejectOnEvent(this, Events.WebSocket.Error, new PlaywrightException("Socket error"));
        waiter.RejectOnEvent(this, Events.WebSocket.Close, new PlaywrightException("Socket closed"));
        if (_page != null)
        {
            waiter.RejectOnEvent(_page, Events.Page.Close, () => _page.CloseErrorWithReason());
        }
        if (_worker != null)
        {
            waiter.RejectOnEvent(_worker, Events.Worker.Close, () => _worker.CloseErrorWithReason());
        }
        var result = await waiter.WaitForEventAsync(this, @event, predicate, action).ConfigureAwait(false);
        await waiter.WaitForActionAsync().ConfigureAwait(false);
        waiter.Dispose();
        return result;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocketFrame> WaitForFrameReceivedAsync(WebSocketWaitForFrameReceivedOptions? options = default)
        => WaitForEventAsync(Events.WebSocket.FrameReceived, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocketFrame> RunAndWaitForFrameReceivedAsync(Func<Task> action, WebSocketRunAndWaitForFrameReceivedOptions? options = default)
        => WaitForEventAsync(Events.WebSocket.FrameReceived, options?.Predicate, options?.Timeout, action);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocketFrame> WaitForFrameSentAsync(WebSocketWaitForFrameSentOptions? options = default)
        => WaitForEventAsync(Events.WebSocket.FrameSent, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocketFrame> RunAndWaitForFrameSentAsync(Func<Task> action, WebSocketRunAndWaitForFrameSentOptions? options = default)
        => WaitForEventAsync(Events.WebSocket.FrameSent, options?.Predicate, options?.Timeout, action);
}

internal static partial class Network
{
    // .NET: a value of a header is a string by its type, so only null is left to check,
    // which is an "object" for typeof.
    internal static void ValidateHeaders(IEnumerable<KeyValuePair<string, string>> headers)
    {
        foreach (var entry in headers)
        {
            string key = entry.Key;
            string value = entry.Value;
            if (value == null)
            {
                throw new PlaywrightException($"Expected value of header \"{key}\" to be String, but \"object\" is found.");
            }
        }
    }

    // .NET: "await handler(arg)" for a handler of the API, an Action<T> or a Func<T, Task>,
    // which is called with DynamicInvoke(). The handler is user code: its synchronous part
    // runs on the dispatcher thread, and this switches back when it is done, because the flow
    // is started by a message. See docs/threading.md.
    internal static async Task CallHandlerAsync(Delegate handler, ChannelOwner arg)
    {
        try
        {
            object? result;
            try
            {
                result = handler.DynamicInvoke(arg);
            }
            catch (TargetInvocationException e) when (e.InnerException != null)
            {
                // DynamicInvoke() wraps what the handler throws.
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw;
            }
            if (result is Task task)
            {
                await task.ConfigureAwait(false);
            }
        }
        finally
        {
            await arg._connection.Dispatcher.SwitchTo();
        }
    }
}

internal class RouteHandler
{
    private int _handledCount;
    private readonly string? _baseURL;
    private readonly int _times;

    internal URLMatch Url { get; }

    // .NET: an Action<IRoute> or a Func<IRoute, Task>.
    internal Delegate Handler { get; }

    private bool _ignoreException;
    private readonly HashSet<ManualPromise<bool>> _activeInvocations = new();
    // .NET: no _savedZone. The zone without 'apiZone' is the empty AsyncLocal, see HandleAsync().

    internal RouteHandler(string? baseURL, URLMatch url, Delegate handler, int? times = null)
    {
        _baseURL = baseURL;
        _times = times ?? int.MaxValue;
        Url = url;
        Handler = handler;
        // Eagerly validate string globs so that invalid patterns throw at the call site
        // (e.g. page.route()) rather than silently aborting requests later.
        if (url.Glob != null)
        {
            UrlMatch.ResolveGlobToRegexPattern(baseURL, url.Glob);
        }
    }

    internal static List<channels.BrowserContextSetNetworkInterceptionPatternsParamsPatterns> PrepareInterceptionPatterns(List<RouteHandler> handlers)
    {
        var patterns = new List<channels.BrowserContextSetNetworkInterceptionPatternsParamsPatterns>();
        bool all = false;
        foreach (var handler in handlers)
        {
            var serialized = UrlMatch.SerializeURLMatch(handler.Url);
            if (serialized != null)
            {
                patterns.Add(new() { Glob = serialized.Glob, RegexSource = serialized.RegexSource, RegexFlags = serialized.RegexFlags });
            }
            else
            {
                all = true;
            }
        }
        if (all)
        {
            return new() { new() { Glob = "**/*" } };
        }
        return patterns;
    }

    internal bool Matches(string requestURL)
    {
        return UrlMatch.UrlMatches(_baseURL, requestURL, Url);
    }

    internal async Task<bool> HandleAsync(Route route)
    {
        // .NET: "this._savedZone.run(...)". An async method restores the value of an
        // AsyncLocal when it returns, so the handler does not see the zone of a call.
        route._connection.ApiZone.Value = null;
        return await HandleImplAsync(route).ConfigureAwait(false);
    }

    private async Task<bool> HandleImplAsync(Route route)
    {
        var (handledPromise, didThrowPromise) = route.StartHandling();
        var complete = new ManualPromise<bool>(route._connection.Dispatcher);
        _activeInvocations.Add(complete);
        try
        {
            return await HandleInternalAsync(route, handledPromise, didThrowPromise, complete).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // If the handler was stopped (without waiting for completion), we ignore all exceptions.
            if (_ignoreException)
            {
                return false;
            }
            if (Errors.IsTargetClosedError(e))
            {
                // We are failing in the handler because the target close closed.
                // Give user a hint!
                throw Errors.RewriteErrorMessage(e, $"\"{e.Message}\" while running route callback.\nConsider awaiting `await page.UnrouteAllAsync(new() {{ Behavior = UnrouteBehavior.IgnoreErrors }})`\nbefore the end of the test to ignore remaining routes in flight.");
            }
            // .NET: Page and BrowserContext have no 'error' event, so the error stays unhandled.
            throw;
        }
        finally
        {
            complete.Resolve(true);
            _activeInvocations.Remove(complete);
        }
    }

    // 'wait' | 'ignoreErrors'
    internal async Task StopAsync(UnrouteBehavior behavior)
    {
        // When a handler is manually unrouted or its page/context is closed we either
        // - wait for the current handler invocations to finish
        // - or do not wait, if the user opted out of it, but swallow all exceptions
        //   that happen after the unroute/close.
        if (behavior == UnrouteBehavior.IgnoreErrors)
        {
            _ignoreException = true;
        }
        else
        {
            await Task.WhenAll(_activeInvocations.Select(complete => complete.Task)).ConfigureAwait(false);
        }
    }

    private async Task<bool> HandleInternalAsync(Route route, Task<bool> handledPromise, Task didThrowPromise, ManualPromise<bool> complete)
    {
        ++_handledCount;
        // Extract handler into a variable to avoid [RouteHandler.handler] in the stack.
        var handler = Handler;
        var handlerPromise = Network.CallHandlerAsync(handler, route);
        // unrouteAll({ behavior: 'wait' }) does not wait for a handler that has returned after its route call failed,
        // because such a handler usually does not complete the request. The handler can still complete it later.
        // .NET: the continuation of Promise.all switches back to the dispatcher.
        async Task CompleteAsync()
        {
            await Task.WhenAll(handlerPromise, didThrowPromise).ConfigureAwait(false);
            await route._connection.Dispatcher.SwitchTo();
            complete.Resolve(true);
        }
        CompleteAsync().IgnoreException();
        // .NET: "Promise.all([handledPromise, handler(route, route.request())])". A handler
        // that fails rejects it at once and handledPromise is never rejected, so the two are
        // awaited one after the other.
        await handlerPromise.ConfigureAwait(false);
        return await handledPromise.ConfigureAwait(false);
    }

    internal bool WillExpire()
    {
        return _handledCount + 1 >= _times;
    }
}

internal class RawHeaders
{
    private readonly List<channels.NameValue> _headersArray;
    // .NET: a lookup is the MultiMap of upstream.
    private readonly ILookup<string, string> _headersMap;

    internal static RawHeaders FromHeadersObjectLossy(IEnumerable<KeyValuePair<string, string>> headers)
    {
        var headersArray = headers.Select(header => new channels.NameValue { Name = header.Key, Value = header.Value }).Where(header => header.Value != null).ToList();
        return new RawHeaders(headersArray);
    }

    internal RawHeaders(List<channels.NameValue> headers)
    {
        _headersArray = headers;
        _headersMap = headers.ToLookup(header => header.Name.ToLowerInvariant(), header => header.Value);
    }

    internal string? Get(string name)
    {
        var values = GetAll(name);
        if (values == null || values.Count == 0)
        {
            return null;
        }
        return string.Join(name.ToLowerInvariant() == "set-cookie" ? "\n" : ", ", values);
    }

    internal List<string> GetAll(string name)
    {
        return _headersMap[name.ToLowerInvariant()].ToList();
    }

    internal Dictionary<string, string> Headers()
    {
        var result = new Dictionary<string, string>();
        foreach (string name in _headersMap.Select(values => values.Key))
        {
            result[name] = Get(name)!;
        }
        return result;
    }

    internal List<channels.NameValue> HeadersArray()
    {
        return _headersArray;
    }
}
