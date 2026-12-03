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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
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
            AnyEvent?.Invoke(this, new CDPEvent { Method = @event.Method, Params = @event.Params as JsonElement? });
        };

        _channel.Close += _ =>
        {
            Close?.Invoke(this, this);
        };

        // .NET: upstream restores the on()/off() of EventEmitter here, the ones of ChannelOwner
        // update the subscription. A C# event without accessors is that already.
    }

    public event EventHandler<ICDPSession>? Close;

    public event EventHandler<CDPEvent>? AnyEvent;

    // .NET: see _events.
    public ICDPSessionEvent Event(string eventName)
    {
        return _events.GetOrAdd(eventName, name => new CDPSessionEvent(name));
    }

    // .NET: a value of the params can be a .NET object. A property of it, "FirstName", is
    // "firstName" in JSON, it is left out when it is null, and an enum is the value of its
    // [EnumMember], as before.
    private static readonly JsonSerializerOptions _paramsOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new EnumMemberJsonConverter() },
    };

    // .NET: the result is the JsonElement of the message: it is "json" in the protocol, as the params.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<JsonElement?> SendAsync(string method, Dictionary<string, object>? args = default, CDPSessionSendOptions? options = default)
    {
        var result = await _channel.SendAsync(new() { Method = method, Params = args != null ? JsonSerializer.SerializeToElement(args, _paramsOptions) : null }, new() { Signal = null, Timeout = options?.Timeout.ToDouble() ?? 0 }).ConfigureAwait(false);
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
