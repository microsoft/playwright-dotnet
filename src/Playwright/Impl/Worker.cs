/*
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Playwright.Helpers;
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
        });
        _channel.Console += @event =>
        {
            _consoleImpl?.Invoke(this, new ConsoleMessage(@event, null, this));
        };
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
    public async Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null)
    {
        var result = await _channel.EvaluateExpressionHandleAsync(new() { Expression = expression, Arg = JSHandle.SerializeArgument(arg) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return JSHandle.From(result.Handle);
    }

    // .NET: no waitForEvent(), IWorker has no method that waits for an event.
}
