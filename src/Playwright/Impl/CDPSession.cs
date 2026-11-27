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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/cdpSession.ts.</summary>
internal class CDPSession : ChannelOwner<channels.CDPSessionChannel, channels.CDPSessionInitializer>, ICDPSession
{
    // .NET: upstream emits a CDP event under its own name, "session.on('Network.requestWillBeSent', ...)".
    // A C# event has a fixed name, so Event(name) gives an object with the event of that name.
    // Event() is synchronous and runs on the thread of the caller, hence the concurrent dictionary.
    private readonly ConcurrentDictionary<string, CDPSessionEvent> _events = new();

    internal static CDPSession From(channels.CDPSessionChannel cdpSession)
    {
        return (CDPSession)cdpSession._object!;
    }

    internal CDPSession(ChannelOwner parent, string type, string guid, channels.CDPSessionInitializer initializer) : base(parent, type, guid, initializer)
    {
        _channel.Event += @event =>
        {
            if (_events.TryGetValue(@event.Method, out var cdpSessionEvent))
            {
                cdpSessionEvent.Emit(@event.Params as JsonElement?);
            }
            // .NET: no "this.emit('event', event)", the API has no event for all the CDP events.
        };

        _channel.Close += _ =>
        {
            Close?.Invoke(this, this);
        };

        // .NET: upstream restores the on()/off() of EventEmitter here, the ones of ChannelOwner
        // update the subscription. A C# event without accessors is that already.
    }

    public event EventHandler<ICDPSession>? Close;

    // .NET: see _events.
    public ICDPSessionEvent Event(string eventName)
    {
        return _events.GetOrAdd(eventName, name => new CDPSessionEvent(name));
    }

    // .NET: the result is the JsonElement of the message, and the params go as they are to
    // the JSON serializer: both are "json" in the protocol.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<JsonElement?> SendAsync(string method, Dictionary<string, object>? args = default, CDPSessionSendOptions? options = default)
    {
        var result = await _channel.SendAsync(new() { Method = method, Params = args }, new() { Signal = null, Timeout = options?.Timeout.ToDouble() ?? 0 }).ConfigureAwait(false);
        return result.Result as JsonElement?;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DetachAsync()
    {
        await _channel.DetachAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    // .NET: ICDPSession is IAsyncDisposable, and dispose is detach.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        await DetachAsync().ConfigureAwait(false);
    }
}

// .NET: the emitter of one CDP event, see CDPSession._events.
internal class CDPSessionEvent : ICDPSessionEvent
{
    internal CDPSessionEvent(string eventName)
    {
        EventName = eventName;
    }

    public event EventHandler<JsonElement?>? OnEvent;

    public string EventName { get; }

    internal void Emit(JsonElement? @params)
    {
        OnEvent?.Invoke(this, @params);
    }
}
