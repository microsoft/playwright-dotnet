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
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright.Protocol;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/channelOwner.ts.</summary>
// .NET: upstream ChannelOwner extends EventEmitter. The .NET API has C# events, so there is
// no emitter: "this.emit(Events.Page.Close, this)" is "Close?.Invoke(this, this)", and the
// on()/off() overrides that update the subscription are UpdateEventHandler() below.
internal abstract class ChannelOwner
{
    internal readonly Connection _connection;
    private ChannelOwner? _parent;
    private readonly Dictionary<string, ChannelOwner> _objects = new();

    internal readonly string _type;
    internal readonly string _guid;
    internal readonly channels.Channel _channel;
    // .NET: no "logger" option, so there is no _logger.
    internal readonly IClientInstrumentation _instrumentation;
    private Dictionary<string, string> _eventToSubscriptionMapping = new();
    internal bool _wasCollected;

    // .NET: the number of handlers of an event with a subscription, changed by any thread
    // under the lock, and what the server was last told, touched by the dispatcher thread only.
    private readonly Dictionary<string, int> _listenerCount = new();
    private readonly Dictionary<string, bool> _subscriptions = new();

    protected ChannelOwner(ChannelOwner parent, string type, string guid)
        : this(parent._connection, parent, type, guid)
    {
    }

    protected ChannelOwner(Connection connection, string type, string guid)
        : this(connection, null, type, guid)
    {
    }

    private ChannelOwner(Connection connection, ChannelOwner? parent, string type, string guid)
    {
        _connection = connection;
        _type = type;
        _guid = guid;
        _parent = parent;
        _instrumentation = _connection._instrumentation;

        _connection._objects[guid] = this;
        if (_parent != null)
        {
            _parent._objects[guid] = this;
        }

        _channel = CreateChannel();
    }

    internal void SetEventToSubscriptionMapping(Dictionary<string, string> mapping)
    {
        _eventToSubscriptionMapping = mapping;
    }

    private void UpdateSubscription(string @event)
    {
        _connection.Dispatcher.AssertCurrent();
        // .NET: upstream takes "enabled" from the caller. Here the caller is another thread, so
        // the dispatcher thread reads the handlers as they are now and sends only a change.
        bool enabled;
        lock (_listenerCount)
        {
            enabled = _listenerCount.TryGetValue(@event, out int count) && count > 0;
        }
        UpdateSubscription(@event, enabled);
    }

    internal void UpdateSubscription(string @event, bool enabled)
    {
        _connection.Dispatcher.AssertCurrent();
        if (!_eventToSubscriptionMapping.TryGetValue(@event, out string? protocolEvent))
        {
            return;
        }
        _subscriptions.TryGetValue(@event, out bool wasEnabled);
        if (wasEnabled == enabled)
        {
            return;
        }
        _subscriptions[@event] = enabled;
        // .NET: "(this._channel as any).updateSubscription(...)". The params of every
        // updateSubscription have the same shape, and a validator takes a dictionary.
        _channel.CallAsync("updateSubscription", new Dictionary<string, object?> { ["event"] = protocolEvent, ["enabled"] = enabled }, TimeoutSettings.NoTimeout).IgnoreException();
    }

    // .NET: the on()/addListener()/prependListener()/off()/removeListener() overrides of
    // upstream. A C# event that the server sends only on request has add and remove accessors
    // that call this method with its backing field:
    //
    //   private EventHandler<IRequest>? _requestImpl;
    //   public event EventHandler<IRequest> Request
    //   {
    //       add => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, true);
    //       remove => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, false);
    //   }
    //
    // The accessor runs on the thread of the caller and replaces the handlers atomically. The
    // dispatcher thread tells the server; see docs/threading.md.
    protected void UpdateEventHandler<T>(PlaywrightEvent<T> @event, ref EventHandler<T>? handlers, EventHandler<T> handler, bool add)
    {
        while (true)
        {
            var current = Volatile.Read(ref handlers);
            var next = (EventHandler<T>?)(add ? Delegate.Combine(current, handler) : Delegate.Remove(current, handler));
            if (!ReferenceEquals(Interlocked.CompareExchange(ref handlers, next, current), current))
            {
                continue;
            }
            int delta = (next?.GetInvocationList().Length ?? 0) - (current?.GetInvocationList().Length ?? 0);
            if (delta == 0)
            {
                return;
            }
            lock (_listenerCount)
            {
                _listenerCount.TryGetValue(@event.Name, out int count);
                _listenerCount[@event.Name] = count + delta;
            }
            break;
        }
        _connection.Dispatcher.RunOrPost(() => UpdateSubscription(@event.Name));
    }

    internal void Adopt(ChannelOwner child)
    {
        child._parent!._objects.Remove(child._guid);
        _objects[child._guid] = child;
        child._parent = this;
    }

    internal ChannelOwner? ParentOfType(string type)
    {
        var parent = _parent;
        while (parent != null)
        {
            if (parent._type == type)
            {
                return parent;
            }
            parent = parent._parent;
        }
        return null;
    }

    // 'gc' | undefined
    internal void Dispose(string? reason)
    {
        // Clean up from parent and connection.
        _parent?._objects.Remove(_guid);
        _connection._objects.Remove(_guid);
        _wasCollected = reason == "gc";

        // Dispose all children.
        foreach (var @object in _objects.Values.ToArray())
        {
            @object.Dispose(reason);
        }
        _objects.Clear();
    }

    internal object DebugScopeState()
    {
        return new Dictionary<string, object?>
        {
            ["_guid"] = _guid,
            ["objects"] = _objects.Values.Select(o => o.DebugScopeState()).ToList(),
        };
    }

    internal ValidatorContext ValidatorToWireContext()
    {
        return new()
        {
            TChannelImpl = TChannelImplToWire,
            // .NET: the driver is another process, so there are no raw buffers.
            Binary = "toBase64",
            IsUnderTest = DebugUtils.IsUnderTest,
        };
    }

    private channels.Channel CreateChannel()
    {
        // .NET: upstream makes a Proxy that sends every method with a validator. Here the
        // generated channel has the methods, and they all end in Channel._call.
        var channel = channels.Channel.Create(_type);
        channel._call = async (prop, @params, options) =>
        {
            var validator = ValidatorPrimitives.FindValidator(_type, prop, "Params");
            bool? @internal = ProtocolMetainfo.GetMetainfo(_type, prop)?.Internal;
            return await WrapApiCallAsync(
                async apiZone =>
                {
                    object? validatedParams = validator(@params, string.Empty, ValidatorToWireContext());
                    double timeout = options.Timeout;
                    if (apiZone.Internal != true && !apiZone.Reported)
                    {
                        // Reporting/tracing/logging this api call for the first time.
                        apiZone.Reported = true;
                        _instrumentation.OnApiCallBegin(apiZone, new() { Type = _type, Method = prop, Params = @params });
                        LogApiCall($"=> {apiZone.ApiName} started");
                        return await _connection.SendMessageToServerAsync(this, prop, validatedParams, new(apiZone) { Timeout = timeout }).ConfigureAwait(false);
                    }
                    // Since this api call is either internal, or has already been reported/traced once,
                    // passing as internal.
                    return await _connection.SendMessageToServerAsync(this, prop, validatedParams, new() { Internal = true, Timeout = timeout }).ConfigureAwait(false);
                },
                new() { Internal = @internal }).ConfigureAwait(false);
        };
        channel._object = this;
        return channel;
    }

    // .NET: besides the API zone of upstream, the wrap is the hop onto the dispatcher thread
    // before the body runs, and the hop off it before the caller continues. A call inside
    // another call, on the dispatcher thread, runs inline. See docs/threading.md.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal async Task<TResult> WrapApiCallAsync<TResult>(Func<ApiZone, Task<TResult>> func, ApiCallOptions? options = null)
    {
        var dispatcher = _connection.Dispatcher;
        var existingApiZone = _connection.ApiZone.Value;
        var scope = existingApiZone as DispatcherScope;
        if (existingApiZone != null && scope == null)
        {
            if (dispatcher.IsCurrent)
            {
                return await func(existingApiZone).ConfigureAwait(false);
            }
            // .NET: library code that awaited something else and did not switch back.
            return await HopAsync(() => func(existingApiZone)).ConfigureAwait(false);
        }

        // .NET: captured before the hop, the frames of interest are the ones of the caller. Inside
        // of RunOnDispatcherAsync() the hop is made already, and the scope has the frames.
        var stackTrace = scope?.StackTrace ?? ClientStackTrace.CaptureLibraryStackTrace();
        string apiName = stackTrace.ApiName;
        // .NET: upstream marks an internal method with an underscore; here it is not public.
        if (!stackTrace.IsPublicApi)
        {
            apiName = options?.Title ?? apiName;
        }
        var apiZone = new ApiZone { Title = options?.Title, ApiName = apiName, Frames = stackTrace.Frames, Internal = options?.Internal ?? false, Reported = false, UserData = null, CallId = null };

        // .NET: "currentZone().with('apiZone', apiZone).run(...)". An async method restores
        // the value of an AsyncLocal when it returns, so the zone ends with this method.
        _connection.ApiZone.Value = apiZone;
        async Task<TResult> RunAsync()
        {
            try
            {
                var result = await func(apiZone).ConfigureAwait(false);
                if (options?.Internal != true)
                {
                    LogApiCall($"<= {apiZone.ApiName} succeeded");
                    _instrumentation.OnApiCallEnd(apiZone);
                }
                return result;
            }
            catch (Exception e)
            {
                // .NET: "e.message = apiZone.apiName + ': ' + e.message" is a new exception with
                // "e" as its cause, and only for an error of Playwright: an exception of another
                // class keeps its class and its message. No "<anonymous>", the name is the one of
                // a method of the library. The stack is not rewritten. See "Errors" in docs/porting.md.
                var error = e;
                if (!string.IsNullOrEmpty(apiZone.ApiName) && Errors.IsPlaywrightError(e))
                {
                    error = Errors.RewriteErrorMessage(e, apiZone.ApiName + ": " + e.Message);
                }
                if (options?.Internal != true)
                {
                    apiZone.Error = error;
                    LogApiCall($"<= {apiZone.ApiName} failed");
                    _instrumentation.OnApiCallEnd(apiZone);
                }
                if (ReferenceEquals(error, e))
                {
                    throw;
                }
                throw error;
            }
        }
        if (scope != null && dispatcher.IsCurrent)
        {
            return await RunAsync().ConfigureAwait(false);
        }
        return await HopAsync(RunAsync).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal Task<TResult> WrapApiCallAsync<TResult>(Func<Task<TResult>> func, ApiCallOptions? options = null)
        => WrapApiCallAsync(_ => func(), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal Task WrapApiCallAsync(Func<ApiZone, Task> func, ApiCallOptions? options = null)
        => WrapApiCallAsync(
            async apiZone =>
            {
                await func(apiZone).ConfigureAwait(false);
                return true;
            },
            options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal Task WrapApiCallAsync(Func<Task> func, ApiCallOptions? options = null)
        => WrapApiCallAsync(
            async _ =>
            {
                await func().ConfigureAwait(false);
                return true;
            },
            options);

    // .NET: for a public method that upstream does not wrap, and whose body touches state or
    // makes more than one call: the hop onto the dispatcher thread and off it, without an API
    // zone. Every call and every WrapApiCallAsync() in the body is a call of its own, as it
    // is upstream, with the frames of the caller of this method. See docs/threading.md.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal async Task<TResult> RunOnDispatcherAsync<TResult>(Func<Task<TResult>> func)
    {
        var existingApiZone = _connection.ApiZone.Value;
        if (existingApiZone != null)
        {
            if (_connection.Dispatcher.IsCurrent)
            {
                return await func().ConfigureAwait(false);
            }
            return await HopAsync(func).ConfigureAwait(false);
        }
        var stackTrace = ClientStackTrace.CaptureLibraryStackTrace();
        _connection.ApiZone.Value = new DispatcherScope { StackTrace = stackTrace, ApiName = stackTrace.ApiName, Frames = stackTrace.Frames, Reported = false };
        return await HopAsync(func).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal Task RunOnDispatcherAsync(Func<Task> func)
        => RunOnDispatcherAsync(async () =>
        {
            await func().ConfigureAwait(false);
            return true;
        });

    // .NET: runs the body on the dispatcher thread and returns on the thread pool, so that the
    // code of the caller never continues on the dispatcher thread.
    private async Task<TResult> HopAsync<TResult>(Func<Task<TResult>> func)
    {
        var dispatcher = _connection.Dispatcher;
        // No-op on the dispatcher thread: an outermost call from an event handler starts inline,
        // so that what it sends stays ordered with the synchronous code of the handler.
        await dispatcher.SwitchTo();
        TResult result = default!;
        ExceptionDispatchInfo? error = null;
        try
        {
            result = await func().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            error = ExceptionDispatchInfo.Capture(e);
        }
        await Dispatcher.ExitToThreadPool();
        error?.Throw();
        return result;
    }

    private static void LogApiCall(string message)
    {
        // .NET: no "logger" option, only the debug log.
        DebugLogger.Log("api", message);
    }

    private static object? TChannelImplToWire(string[]? names, object? arg, string path, ValidatorContext context)
    {
        if (arg is channels.Channel { _object: ChannelOwner @object } && (names == null || names.Contains(@object._type)))
        {
            return new Dictionary<string, object?> { ["guid"] = @object._guid };
        }
        throw new ValidationException($"{path}: expected channel {(names == null ? "*" : string.Join(",", names))}");
    }
}

// .NET: upstream ChannelOwner<T> gets the type of the initializer from the type of the
// channel with a conditional type. C# has none, so there are two type parameters.
internal abstract class ChannelOwner<TChannel, TInitializer> : ChannelOwner
    where TChannel : channels.Channel
{
    internal new readonly TChannel _channel;
    internal readonly TInitializer _initializer;

    protected ChannelOwner(ChannelOwner parent, string type, string guid, TInitializer initializer) : base(parent, type, guid)
    {
        _channel = (TChannel)base._channel;
        _initializer = initializer;
    }

    protected ChannelOwner(Connection connection, string type, string guid, TInitializer initializer) : base(connection, type, guid)
    {
        _channel = (TChannel)base._channel;
        _initializer = initializer;
    }
}

// .NET: upstream has the @apiCall({ title }) and @internal decorators for a method whose
// whole body is in _wrapApiCall(). C# has no decorators: such a method is
// "=> WrapApiCallAsync(async () => { ... }, new() { Title = ... })".
internal class ApiCallOptions
{
    public string? Title { get; set; }

    public bool? Internal { get; set; }
}

// .NET: what the AsyncLocal has inside of RunOnDispatcherAsync() until a call makes its zone:
// not a call, only the frames of the caller for the calls of the body.
internal sealed class DispatcherScope : ApiZone
{
    public required (List<channels.StackFrame> Frames, string ApiName, bool IsPublicApi) StackTrace { get; set; }
}

internal class ApiZone : IApiCallData
{
    public required string ApiName { get; set; }

    public required List<channels.StackFrame> Frames { get; set; }

    public string? Title { get; set; }

    public bool? Internal { get; set; }

    public required bool Reported { get; set; }

    public object? UserData { get; set; }

    public string? CallId { get; set; }

    public Exception? Error { get; set; }
}
