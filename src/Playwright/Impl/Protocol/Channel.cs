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
using System.Threading.Tasks;

namespace Microsoft.Playwright.Protocol;

/// <summary>
/// Sends a method of a channel to the server: validates <paramref name="params"/> with the
/// scheme of the method and resolves to the validated result.
/// </summary>
internal delegate Task<object?> ChannelCall(string method, object? @params, TimeoutOptions options);

/// <summary>
/// The base of the generated channels, <c>interface Channel</c> in upstream structs.d.ts.
/// <para>
/// Upstream a channel is a Proxy that <c>ChannelOwner._createChannel()</c> makes around an
/// EventEmitter: a property with a validator in the scheme is a method that sends, and
/// <c>Connection.dispatch()</c> emits the events. Here a channel is a generated class
/// (Generated/Channels.cs) with one method per command and one C# event per protocol event.
/// Its owner makes it with <see cref="Create"/> and sets <see cref="_object"/> and <see cref="_call"/>.
/// </para>
/// </summary>
internal partial class Channel
{
    /// <summary>
    /// The ChannelOwner of this channel, <c>(channel as any)._object</c> upstream.
    /// </summary>
    internal object? _object;

    /// <summary>
    /// What the owner does to call a method: the function that the Proxy returns upstream.
    /// </summary>
    internal ChannelCall? _call;

    /// <summary>
    /// Calls a method by its name on the wire. The methods of the generated channels end here.
    /// </summary>
    internal Task<object?> CallAsync(string method, object? @params, TimeoutOptions options)
    {
        var call = _call ?? throw new InvalidOperationException($"Cannot call \"{method}\": the channel has no owner");
        return call(method, @params, options);
    }

    internal async Task<T> CallAsync<T>(string method, object? @params, TimeoutOptions options)
        => (T)(await CallAsync(method, @params, options).ConfigureAwait(false))!;

    /// <summary>
    /// Raises the event that the server sent, with its validated params.
    /// </summary>
    internal virtual void Emit(string @event, object? @params)
    {
    }
}
