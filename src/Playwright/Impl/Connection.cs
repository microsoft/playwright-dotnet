/*
 * MIT License
 *
 * Copyright (c) 2020 Darío Kondratiuk
 * Copyright (c) 2020 Meir Blachman
 * Modifications copyright (c) Microsoft Corporation.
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
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright.Protocol;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/connection.ts.

internal class Root : ChannelOwner<channels.RootChannel, channels.RootInitializer>
{
    internal Root(Connection connection) : base(connection, "Root", string.Empty, new())
    {
    }

    internal async Task<Playwright> InitializeAsync()
    {
        return Playwright.From((await _channel.InitializeAsync(
            new()
            {
                SdkLanguage = "csharp",
                // .NET: no supportsLoneSurrogates, System.Text.Json replaces a lone surrogate.
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false)).Playwright);
    }
}

internal class DummyChannelOwner : ChannelOwner
{
    internal DummyChannelOwner(ChannelOwner parent, string type, string guid, object? initializer) : base(parent, type, guid)
    {
    }
}

internal delegate ChannelOwner ChannelOwnerFactory(ChannelOwner parent, string type, string guid, object? initializer);

// .NET: the options of sendMessageToServer(), an inline type upstream.
internal class SendMessageOptions
{
    public SendMessageOptions()
    {
    }

    // .NET: "{ ...apiZone, signal, timeout }" upstream, without the signal: no cancellation.
    public SendMessageOptions(ApiZone apiZone)
    {
        ApiName = apiZone.ApiName;
        Title = apiZone.Title;
        Internal = apiZone.Internal;
        Frames = apiZone.Frames;
        CallId = apiZone.CallId;
    }

    public string? ApiName { get; set; }

    public string? Title { get; set; }

    public bool? Internal { get; set; }

    public List<channels.StackFrame>? Frames { get; set; }

    public string? CallId { get; set; }

    public required double Timeout { get; set; }
}

// .NET: upstream Connection extends EventEmitter for its one event, 'close', which is the
// C# event Closed here: Close() is the method.
internal class Connection
{
    // .NET: the log and the error details of the protocol are in Exception.Data under these
    // keys, "error.log" and "error.details" upstream. See "Errors" in docs/porting.md.
    internal const string ErrorDetailsDataKey = "playwright.errorDetails";
    internal const string LogDataKey = "playwright.log";

    private static int _lastIdOrdinal;

    internal readonly Dictionary<string, ChannelOwner> _objects = new();
    private readonly Func<string> _nextCallId = CreateCallIdGenerator();
    private readonly Dictionary<string, ConnectionCallback> _callbacks = new();
    private readonly Root _rootObject;
    private volatile Exception? _closedError;
    private bool _isRemote;
    private LocalUtils? _localUtils;
    // .NET: no _rawBuffers and no toImpl, the driver is another process.
    private int _tracingCount;
    internal readonly IClientInstrumentation _instrumentation;
    // .NET: no "headers", they are for the fixtures of @playwright/test.
    private readonly Dictionary<string, ChannelOwnerFactory> _objectFactories = new();

    // .NET: writes are serialized by the queue and not awaited by the call.
    private readonly TaskQueue _queue = new();
    private readonly bool _ownsDispatcher;

    // .NET: a connection that BrowserType.ConnectAsync makes over a pipe shares the
    // dispatcher of the connection that owns the pipe.
    internal Connection(LocalUtils? localUtils = null, IClientInstrumentation? instrumentation = null, Dispatcher? dispatcher = null)
    {
        // .NET: read here and not for every message. The driver also reads DEBUG once, when it starts.
        DebugLogger.Reload();
        _ownsDispatcher = dispatcher == null;
        Dispatcher = dispatcher ?? new Dispatcher();
        if (_ownsDispatcher)
        {
            // .NET: an exception in a message, for example in an event handler, closes the connection.
            Dispatcher.UnhandledException += (_, ex) => Close(ex);
        }

        _instrumentation = instrumentation ?? ClientInstrumentation.CreateInstrumentation();
        _localUtils = localUtils;
        _rootObject = new Root(this);
        RegisterObjectFactories(new()
        {
            ["Android"] = (parent, type, guid, init) => new DummyChannelOwner(parent, type, guid, init),
            ["AndroidDevice"] = (parent, type, guid, init) => new DummyChannelOwner(parent, type, guid, init),
            ["AndroidSocket"] = (parent, type, guid, init) => new DummyChannelOwner(parent, type, guid, init),
            ["APIRequestContext"] = (parent, type, guid, init) => new APIRequestContext(parent, type, guid, (channels.APIRequestContextInitializer)init!),
            ["Artifact"] = (parent, type, guid, init) => new Artifact(parent, type, guid, (channels.ArtifactInitializer)init!),
            ["BindingCall"] = (parent, type, guid, init) => new BindingCall(parent, type, guid, (channels.BindingCallInitializer)init!),
            ["Browser"] = (parent, type, guid, init) => new Browser(parent, type, guid, (channels.BrowserInitializer)init!),
            ["BrowserContext"] = (parent, type, guid, init) => new BrowserContext(parent, type, guid, (channels.BrowserContextInitializer)init!),
            ["BrowserType"] = (parent, type, guid, init) => new BrowserType(parent, type, guid, (channels.BrowserTypeInitializer)init!),
            ["CDPSession"] = (parent, type, guid, init) => new CDPSession(parent, type, guid, (channels.CDPSessionInitializer)init!),
            ["Debugger"] = (parent, type, guid, init) => new Debugger(parent, type, guid, (channels.DebuggerInitializer)init!),
            ["Dialog"] = (parent, type, guid, init) => new Dialog(parent, type, guid, (channels.DialogInitializer)init!),
            ["Disposable"] = (parent, type, guid, init) => new DisposableObject(parent, type, guid, (channels.DisposableInitializer)init!),
            // .NET: Android and Electron are not in the .NET API. The driver creates the objects all
            // the same, and PlaywrightInitializer has their channels, so they need an owner.
            ["Electron"] = (parent, type, guid, init) => new DummyChannelOwner(parent, type, guid, init),
            ["ElectronApplication"] = (parent, type, guid, init) => new DummyChannelOwner(parent, type, guid, init),
            ["ElementHandle"] = (parent, type, guid, init) => new ElementHandle(parent, type, guid, (channels.ElementHandleInitializer)init!),
            ["Frame"] = (parent, type, guid, init) => new Frame(parent, type, guid, (channels.FrameInitializer)init!),
            ["JSHandle"] = (parent, type, guid, init) => new JSHandle(parent, type, guid, (channels.JSHandleInitializer)init!),
            ["JsonPipe"] = (parent, type, guid, init) => new JsonPipe(parent, type, guid, (channels.JsonPipeInitializer)init!),
            ["LocalUtils"] = (parent, type, guid, init) =>
            {
                var result = new LocalUtils(parent, type, guid, (channels.LocalUtilsInitializer)init!);
                _localUtils ??= result;
                return result;
            },
            ["Page"] = (parent, type, guid, init) => new Page(parent, type, guid, (channels.PageInitializer)init!),
            ["Playwright"] = (parent, type, guid, init) => new Playwright(parent, type, guid, (channels.PlaywrightInitializer)init!),
            ["Request"] = (parent, type, guid, init) => new Request(parent, type, guid, (channels.RequestInitializer)init!),
            ["Response"] = (parent, type, guid, init) => new Response(parent, type, guid, (channels.ResponseInitializer)init!),
            ["Route"] = (parent, type, guid, init) => new Route(parent, type, guid, (channels.RouteInitializer)init!),
            ["Stream"] = (parent, type, guid, init) => new Stream(parent, type, guid, (channels.StreamInitializer)init!),
            ["SocksSupport"] = (parent, type, guid, init) => new DummyChannelOwner(parent, type, guid, init),
            ["Tracing"] = (parent, type, guid, init) => new Tracing(parent, type, guid, (channels.TracingInitializer)init!),
            ["WebSocket"] = (parent, type, guid, init) => new WebSocket(parent, type, guid, (channels.WebSocketInitializer)init!),
            ["WebSocketRoute"] = (parent, type, guid, init) => new WebSocketRoute(parent, type, guid, (channels.WebSocketRouteInitializer)init!),
            ["Worker"] = (parent, type, guid, init) => new Worker(parent, type, guid, (channels.WorkerInitializer)init!),
            ["WritableStream"] = (parent, type, guid, init) => new WritableStream(parent, type, guid, (channels.WritableStreamInitializer)init!),
        });
    }

    // .NET: this.emit('close') upstream. The argument is the error that the pending calls got.
    internal event EventHandler<Exception>? Closed;

    // .NET: the function that sends a message, "onmessage" upstream. It returns the task of
    // the write, and a write that fails - fails the call.
    internal Func<object, Task>? OnMessage { get; set; }

    /// <summary>
    /// The thread that handles messages and runs library code for this connection; see <see cref="Impl.Dispatcher"/>.
    /// </summary>
    internal Dispatcher Dispatcher { get; }

    /// <summary>
    /// The API call that the current async flow is inside of, "currentZone().data('apiZone')"
    /// upstream. Connections that share a dispatcher share it: a call that crosses from one to
    /// the other (BrowserType.ConnectAsync, Selectors.RegisterAsync) is still one call.
    /// </summary>
    internal AsyncLocal<ApiZone?> ApiZone => Dispatcher.ApiZone;

    internal bool IsClosed => _closedError != null;

    internal void RegisterObjectFactories(Dictionary<string, ChannelOwnerFactory> factories)
    {
        foreach (var entry in factories)
        {
            _objectFactories[entry.Key] = entry.Value;
        }
    }

    internal void MarkAsRemote()
    {
        _isRemote = true;
    }

    internal bool IsRemote()
    {
        return _isRemote;
    }

    internal LocalUtils? LocalUtils()
    {
        return _localUtils;
    }

    internal async Task<Playwright> InitializePlaywrightAsync()
    {
        return await _rootObject.InitializeAsync().ConfigureAwait(false);
    }

    internal ChannelOwner? GetObjectWithKnownName(string guid)
    {
        return _objects.TryGetValue(guid, out var result) ? result : null;
    }

    internal void SetIsTracing(bool isTracing)
    {
        if (isTracing)
        {
            _tracingCount++;
        }
        else
        {
            _tracingCount--;
        }
    }

    internal async Task<object?> SendMessageToServerAsync(ChannelOwner @object, string method, object? @params, SendMessageOptions options)
    {
        // .NET: only the dispatcher completes the call, after the message that carries the reply
        // has been handled in full, and the caller continues inline on the dispatcher thread.
        Dispatcher.AssertCurrent();

        // Fire-and-forget: server intentionally never replies to __waitInfo__,
        // so silently drop it after the connection is closed or the object was collected.
        if (method == "__waitInfo__" && (_closedError != null || @object._wasCollected))
        {
            return null;
        }
        if (_closedError != null)
        {
            throw _closedError;
        }
        if (@object._wasCollected)
        {
            throw new PlaywrightException("The object has been collected to prevent unbounded heap growth.");
        }

        // .NET: no cancellation, so there is no "signal": no AbortError before the send and no
        // '__abort__' message after it. See "Promises and tasks" in docs/porting.md.

        string guid = @object._guid;
        string type = @object._type;
        string id = options.CallId ?? _nextCallId();
        var message = new Dictionary<string, object?> { ["id"] = id, ["guid"] = guid, ["method"] = method, ["params"] = @params };
        // .NET: the transport logs the raw message, with the metadata, as 'pw:channel:send'.
        var location = options.Frames?.Count > 0 ? new channels.MetadataLocation { File = options.Frames[0].File, Line = options.Frames[0].Line, Column = options.Frames[0].Column } : null;
        var metadata = new channels.Metadata { Title = options.Title, Location = location, Internal = options.Internal, Timeout = options.Timeout };
        if (_tracingCount > 0 && options.Frames != null && type != "LocalUtils")
        {
            _localUtils?.AddStackToTracingNoReplyAsync(new() { CallData = new() { Stack = options.Frames ?? new(), Id = id } }).IgnoreException();
        }
        // We need to exit zones before calling into the server, otherwise
        // when we receive events from the server, we would be in an API zone.
        // .NET: nothing to exit here. The message goes to another process, and an event from
        // the server is posted to the dispatcher without the context of this call.
        message["metadata"] = MetadataValidator(metadata, string.Empty, ValidatorToWireContext());
        var onmessage = OnMessage;
        var sendTask = _queue.EnqueueAsync(() => onmessage?.Invoke(message) ?? Task.CompletedTask);
        // Fire-and-forget: server intentionally never replies to __waitInfo__.
        if (method == "__waitInfo__")
        {
            sendTask.IgnoreException();
            return null;
        }
        var callback = new ConnectionCallback { Type = type, Method = method };
        _callbacks[id] = callback;
        _ = sendTask.ContinueWith(
            t => Dispatcher.RunOrPost(() =>
            {
                if (_callbacks.Remove(id))
                {
                    callback.Reject(Dispatcher, t.Exception!.InnerException ?? t.Exception);
                }
            }),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return await callback.Promise.Task.ConfigureAwait(false);
    }

    private static readonly Validator MetadataValidator = ValidatorPrimitives.CreateMetadataValidator();

    // .NET: a metadata object is an object literal upstream, which JSON.stringify writes.
    // Here it is a protocol object, and its validator turns it into a dictionary.
    private static ValidatorContext ValidatorToWireContext()
    {
        return new()
        {
            TChannelImpl = (names, arg, path, context) => throw new ValidationException($"{path}: unexpected channel"),
            Binary = "toBase64",
            IsUnderTest = DebugUtils.IsUnderTest,
        };
    }

    private ValidatorContext ValidatorFromWireContext()
    {
        return new()
        {
            TChannelImpl = TChannelImplFromWire,
            // .NET: the driver is another process, so there are no raw buffers.
            Binary = "fromBase64",
            IsUnderTest = DebugUtils.IsUnderTest,
        };
    }

    /// <summary>
    /// Queues a message from the driver. Messages are handled on the dispatcher thread, one at a
    /// time and in order; see <see cref="Impl.Dispatcher"/>.
    /// </summary>
    // .NET: the transport reads on another thread, so it does not call dispatch() itself. An
    // error that dispatch() throws, for example from an event handler, closes the connection.
    internal void PostMessage(JsonElement message)
        => Dispatcher.Post(() =>
        {
            try
            {
                Dispatch(message);
            }
            catch (Exception ex)
            {
                Close(ex);
            }
        });

    internal void Dispatch(JsonElement message)
    {
        Dispatcher.AssertCurrent();
        if (_closedError != null)
        {
            return;
        }

        string? id = message.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
        string guid = message.TryGetProperty("guid", out var guidElement) ? guidElement.GetString()! : string.Empty;
        string method = message.TryGetProperty("method", out var methodElement) ? methodElement.GetString()! : string.Empty;
        JsonElement? @params = message.TryGetProperty("params", out var paramsElement) ? paramsElement : null;
        JsonElement? result = message.TryGetProperty("result", out var resultElement) && resultElement.ValueKind != JsonValueKind.Null ? resultElement : null;
        JsonElement? error = message.TryGetProperty("error", out var errorElement) && errorElement.ValueKind != JsonValueKind.Null ? errorElement : null;
        JsonElement? errorDetails = message.TryGetProperty("errorDetails", out var errorDetailsElement) && errorDetailsElement.ValueKind != JsonValueKind.Null ? errorDetailsElement : null;
        JsonElement? log = message.TryGetProperty("log", out var logElement) && logElement.ValueKind == JsonValueKind.Array ? logElement : null;
        if (!string.IsNullOrEmpty(id))
        {
            // .NET: the transport logs the raw message as 'pw:channel:recv'.
            if (!_callbacks.TryGetValue(id!, out var callback))
            {
                throw new PlaywrightException($"Cannot find command to respond: {id}");
            }
            _callbacks.Remove(id!);
            try
            {
                if (error != null && result == null)
                {
                    // .NET: the error of a message is a SerializedError, which upstream reads as it is.
                    var serializedError = (channels.SerializedError)ValidatorPrimitives.Scheme["SerializedError"](error, string.Empty, ValidatorFromWireContext())!;
                    var logList = log?.EnumerateArray().Select(l => l.GetString()).ToList() ?? new();
                    // .NET: an exception gets its message when it is made, so the call log goes to
                    // parseError(), where upstream calls rewriteErrorMessage() on the parsed error.
                    var parsedError = Errors.ParseError(serializedError, FormatCallLog(logList));
                    parsedError.Data[LogDataKey] = logList.ToArray();
                    var detailsValidator = ValidatorPrimitives.MaybeFindValidator(callback.Type, callback.Method, "ErrorDetails");
                    if (detailsValidator != null)
                    {
                        // .NET: Exception.Data of .NET Framework takes only values that are serializable,
                        // so the details are kept as JSON, and ErrorDetails() validates them.
                        parsedError.Data[ErrorDetailsDataKey] = (errorDetails ?? EmptyObject).GetRawText();
                    }
                    callback.Reject(Dispatcher, parsedError);
                }
                else
                {
                    var validator = ValidatorPrimitives.FindValidator(callback.Type, callback.Method, "Result");
                    callback.Resolve(Dispatcher, validator(result, string.Empty, ValidatorFromWireContext()));
                }
            }
            catch (Exception e)
            {
                // .NET: the connection closes with this error, and closing fails only the calls
                // that still have a callback.
                callback.Reject(Dispatcher, e);
                throw;
            }
            return;
        }

        if (method == "__create__")
        {
            CreateRemoteObject(guid, @params!.Value.GetProperty("type").GetString()!, @params.Value.GetProperty("guid").GetString()!, @params.Value.GetProperty("initializer"));
            return;
        }

        if (!_objects.TryGetValue(guid, out var @object))
        {
            throw new PlaywrightException($"Cannot find object to \"{method}\": {guid}");
        }

        if (method == "__adopt__")
        {
            string childGuid = @params!.Value.GetProperty("guid").GetString()!;
            if (!_objects.TryGetValue(childGuid, out var child))
            {
                throw new PlaywrightException($"Unknown new child: {childGuid}");
            }
            @object.Adopt(child);
            return;
        }

        if (method == "__dispose__")
        {
            @object.Dispose(@params!.Value.TryGetProperty("reason", out var reason) ? reason.GetString() : null);
            return;
        }

        var eventValidator = ValidatorPrimitives.FindValidator(@object._type, method, "Event");
        @object._channel.Emit(method, eventValidator(@params, string.Empty, ValidatorFromWireContext()));
    }

    private static readonly JsonElement EmptyObject = JsonSerializer.Deserialize<JsonElement>("{}");

    // .NET: "error.details" upstream, see Dispatch().
    internal object? ErrorDetails(Exception error, string type, string method)
    {
        if (error.Data[ErrorDetailsDataKey] is not string json)
        {
            return null;
        }
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 1000 });
        return ValidatorPrimitives.FindValidator(type, method, "ErrorDetails")(document.RootElement.Clone(), string.Empty, ValidatorFromWireContext());
    }

    internal void Close(string? cause = null)
    {
        if (_closedError != null)
        {
            return;
        }
        Close(new TargetClosedException(cause));
    }

    // .NET: the transport reports its closing on the reader thread or on the thread that noticed
    // the driver exit, and a message that fails is an exception. The connection closes with the
    // message of that exception. Closing fails the pending calls: dispatcher work, so this hops.
    internal void Close(Exception cause)
        => Dispatcher.RunOrPost(() =>
        {
            if (_closedError != null)
            {
                return;
            }
            var closedError = cause as TargetClosedException ?? new TargetClosedException(cause.Message, cause);
            _closedError = closedError;
            foreach (var callback in _callbacks.Values)
            {
                callback.Reject(Dispatcher, closedError);
            }
            _callbacks.Clear();
            _queue.Dispose();
            // .NET: a call can close the connection, Browser.CloseAsync() of a remote browser does.
            // The handlers of the close run user code, which is not inside of the zone of that call.
            var savedZone = ApiZone.Value;
            ApiZone.Value = null;
            try
            {
                Closed?.Invoke(this, closedError);
            }
            finally
            {
                ApiZone.Value = savedZone;
                if (_ownsDispatcher)
                {
                    Dispatcher.Dispose();
                }
            }
        });

    // .NET: for IPlaywright.Dispose(), which is synchronous and returns when the connection has
    // closed and the driver has exited. On the dispatcher thread the close is immediate.
    internal void CloseAndWait()
    {
        using var closed = new ManualResetEventSlim();
        Close(new TargetClosedException());
        Dispatcher.RunOrPost(closed.Set);
        closed.Wait();
    }

    private object? TChannelImplFromWire(string[]? names, object? arg, string path, ValidatorContext context)
    {
        if (arg is JsonElement { ValueKind: JsonValueKind.Object } element && element.TryGetProperty("guid", out var guid) && guid.ValueKind == JsonValueKind.String)
        {
            if (!_objects.TryGetValue(guid.GetString()!, out var @object))
            {
                throw new PlaywrightException($"Object with guid {guid.GetString()} was not bound in the connection");
            }
            if (names != null && !names.Contains(@object._type))
            {
                throw new ValidationException($"{path}: expected channel {string.Join(",", names)}");
            }
            return @object._channel;
        }
        throw new ValidationException($"{path}: expected channel {(names == null ? "*" : string.Join(",", names))}");
    }

    private ChannelOwner CreateRemoteObject(string parentGuid, string type, string guid, JsonElement initializer)
    {
        if (!_objects.TryGetValue(parentGuid, out var parent))
        {
            throw new PlaywrightException($"Cannot find parent object {parentGuid} to create {guid}");
        }
        var validator = ValidatorPrimitives.FindValidator(type, string.Empty, "Initializer");
        object? validatedInitializer = validator(initializer, string.Empty, ValidatorFromWireContext());
        if (!_objectFactories.TryGetValue(type, out var factory))
        {
            throw new PlaywrightException("Missing type " + type);
        }
        return factory(parent, type, guid, validatedInitializer);
    }

    // Use a unique prefix for each client to avoid id clashes in a trace.
    // .NET: createCallIdGenerator() of packages/isomorphic/trace/traceUtils.ts.
    private static Func<string> CreateCallIdGenerator()
    {
        const string Alphabet = "abcdefghijklmnopqrstuvwxyz";
        byte[] bytes = Guid.NewGuid().ToByteArray();
        char[] prefix = new char[4];
        for (int i = 0; i < 4; i++)
        {
            prefix[i] = Alphabet[bytes[i] % Alphabet.Length];
        }
        string prefixString = new(prefix);
        return () => $"{prefixString}@{Interlocked.Increment(ref _lastIdOrdinal)}";
    }

    internal static string FormatCallLog(List<string?>? log)
    {
        if (log == null || !log.Any(l => !string.IsNullOrEmpty(l)))
        {
            return string.Empty;
        }
        // .NET: no colors and no line break at the end.
        return "\nCall log:\n" + string.Join("\n", log);
    }
}

// .NET: an entry of _callbacks, an inline type upstream. "resolve" and "reject" complete the
// call after the current message, as a promise does; see docs/threading.md.
internal class ConnectionCallback
{
    internal TaskCompletionSource<object?> Promise { get; } = new();

    internal required string Type { get; set; }

    internal required string Method { get; set; }

    internal void Resolve(Dispatcher dispatcher, object? result) => dispatcher.Complete(Promise, result);

    internal void Reject(Dispatcher dispatcher, Exception error)
    {
        // The call may have no caller left to see the error.
        Promise.Task.IgnoreException();
        dispatcher.Fail(Promise, error);
    }
}
