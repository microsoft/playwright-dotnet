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
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/worker.ts.</summary>
internal class Worker : ChannelOwner<channels.WorkerChannel, channels.WorkerInitializer>, IWorker
{
    internal Page? _page;  // Set for web workers.
    internal BrowserContext? _context;  // Set for service workers.
    internal readonly LongStandingScope _closedScope;
    // .NET: upstream never assigns it either.
#pragma warning disable CS0649
    private readonly string? _closeReason;
#pragma warning restore CS0649

    internal static Worker? FromNullable(channels.WorkerChannel? worker)
    {
        return worker != null ? From(worker) : null;
    }

    internal static Worker From(channels.WorkerChannel worker)
    {
        return (Worker)worker._object!;
    }

    internal Worker(ChannelOwner parent, string type, string guid, channels.WorkerInitializer initializer) : base(parent, type, guid, initializer)
    {
        _closedScope = new LongStandingScope(_connection.Dispatcher);
        SetEventToSubscriptionMapping(new()
        {
            [Events.Worker.Console.Name] = "console",
            [Events.Worker.WebSocket.Name] = "webSocket",
        });
        _channel.Console += @event =>
        {
            _consoleImpl?.Invoke(this, new ConsoleMessage(@event, null, this));
        };
        _channel.WebSocket += @event => _webSocketImpl?.Invoke(this, Impl.WebSocket.From(@event.WebSocket));
        _channel.Close += _ =>
        {
            if (_page != null)
            {
                CopyOnWrite.Remove(ref _page._workers, this);
            }
            if (_context != null)
            {
                CopyOnWrite.Remove(ref _context._serviceWorkers, this);
            }
            Close?.Invoke(this, this);
        };
        // .NET: "this.once(...)". The event is raised once, so the handler stays.
        Close += (_, _) => _closedScope.Close(CloseErrorWithReason());
    }

    public event EventHandler<IWorker>? Close;

    private EventHandler<IConsoleMessage>? _consoleImpl;

    public event EventHandler<IConsoleMessage> Console
    {
        add => UpdateEventHandler(Events.Worker.Console, ref _consoleImpl, value, true);
        remove => UpdateEventHandler(Events.Worker.Console, ref _consoleImpl, value, false);
    }

    private EventHandler<IWebSocket>? _webSocketImpl;

    public event EventHandler<IWebSocket> WebSocket
    {
        add => UpdateEventHandler(Events.Worker.WebSocket, ref _webSocketImpl, value, true);
        remove => UpdateEventHandler(Events.Worker.WebSocket, ref _webSocketImpl, value, false);
    }

    // .NET: "worker.emit(Events.Worker.Console, consoleMessage)" in browserContext.ts.
    internal void EmitConsole(IConsoleMessage consoleMessage) => _consoleImpl?.Invoke(this, consoleMessage);

    internal Exception CloseErrorWithReason()
    {
        if (!string.IsNullOrEmpty(_closeReason))
        {
            return new TargetClosedException(_closeReason);
        }
        return _page?.CloseErrorWithReason() ?? new TargetClosedException();
    }

    public string Url => _initializer.Url;

    // .NET: no assertMaxArguments(), the method takes one argument.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvaluateAsync<T>(string expression, object? arg = null)
    {
        var result = await _channel.EvaluateExpressionAsync(new() { Expression = expression, Arg = JSHandle.SerializeArgument(arg) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return JSHandle.ParseResult<T>(result.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvaluateAsync(string expression, object? arg = null)
        => EvaluateAsync<JsonElement?>(expression, arg);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null)
    {
        var result = await _channel.EvaluateExpressionHandleAsync(new() { Expression = expression, Arg = JSHandle.SerializeArgument(arg) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return JSHandle.From(result.Handle);
    }

    // .NET: waitForEvent() is a pair of methods per event.
    private Task<T> WaitForEventAsync<T>(PlaywrightEvent<T> @event, Func<T, bool>? predicate, float? timeout, Func<Task>? action = null) => WrapApiCallAsync(async () =>
    {
        var timeoutSettings = _page?._timeoutSettings ?? _context?._timeoutSettings ?? new TimeoutSettings();
        var timeoutOptions = timeoutSettings.Timeout(timeout);
        var waiter = Waiter.CreateForEvent(this, @event.Name);
        waiter.RejectOnTimeout(timeoutOptions, $"Timeout {timeoutOptions.Timeout.ToJsString()}ms exceeded while waiting for event \"{@event.Name}\"");
        waiter.RejectOnEvent(this, Events.Worker.Close, () => CloseErrorWithReason());
        var result = await waiter.WaitForEventAsync(this, @event, predicate, action).ConfigureAwait(false);
        await waiter.WaitForActionAsync().ConfigureAwait(false);
        waiter.Dispose();
        return result;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocket> WaitForWebSocketAsync(WorkerWaitForWebSocketOptions? options = default)
        => WaitForEventAsync(Events.Worker.WebSocket, options?.Predicate, options?.Timeout);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IWebSocket> RunAndWaitForWebSocketAsync(Func<Task> action, WorkerRunAndWaitForWebSocketOptions? options = default)
        => WaitForEventAsync(Events.Worker.WebSocket, options?.Predicate, options?.Timeout, action);
}
