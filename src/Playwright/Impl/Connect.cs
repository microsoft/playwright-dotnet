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
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright.Helpers;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/connect.ts.

// .NET: ConnectOptions of types.ts, the params of connectToBrowser(). Without "launchOptions":
// BrowserTypeConnectOptions has none.
internal class ConnectOptions
{
    public required string Endpoint { get; set; }

    public string? BrowserName { get; set; }

    public IEnumerable<KeyValuePair<string, string>>? Headers { get; set; }

    public string? ExposeNetwork { get; set; }

    public float? SlowMo { get; set; }

    public float? Timeout { get; set; }
}

internal static class Connect
{
    internal static async Task<Browser> ConnectToBrowserAsync(Playwright playwright, ConnectOptions @params)
    {
        double timeout = @params.Timeout.ToDouble() ?? 0;
        double deadline = timeout != 0 ? Time.MonotonicTime() + timeout : 0;
        var headers = new Dictionary<string, string>();
        if (!string.IsNullOrEmpty(@params.BrowserName))
        {
            headers["x-playwright-browser"] = @params.BrowserName!;
        }
        foreach (var header in @params.Headers ?? [])
        {
            headers[header.Key] = header.Value;
        }
        var connectParams = new channels.LocalUtilsConnectParams
        {
            Endpoint = @params.Endpoint,
            Headers = headers,
            ExposeNetwork = @params.ExposeNetwork,
            SlowMo = @params.SlowMo.ToDouble(),
        };
        // .NET: no __testHookRedirectPortForwarding.
        var connection = await ConnectToEndpointAsync(playwright._connection, connectParams, new() { Signal = null, Timeout = timeout }).ConfigureAwait(false);
        Browser? browser = null;
        connection.Closed += (_, _) =>
        {
            // Emulate all pages, contexts and the browser closing upon disconnect.
            foreach (var context in browser?._contexts ?? [])
            {
                foreach (var page in context._pages)
                {
                    page.OnClose();
                }
                context.OnClose();
            }
            // .NET: "setTimeout(() => browser?._didClose(), 0)", an item of its own on the dispatcher thread.
            connection.Dispatcher.Post(() => browser?.DidClose());
        };

        var result = await RaceAgainstDeadlineAsync(
            connection.Dispatcher,
            async () =>
            {
                // .NET: no __testHookBeforeCreateBrowser. The local is "playwright" upstream, which
                // C# does not take next to a parameter of that name.
                var remotePlaywright = await connection.InitializePlaywrightAsync().ConfigureAwait(false);
                if (remotePlaywright._initializer.PreLaunchedBrowser == null)
                {
                    connection.Close();
                    throw new PlaywrightException("Malformed endpoint. Did you use BrowserType.launchServer method?");
                }
                // .NET: "playwright.selectors = playwright.selectors" upstream assigns the property to
                // itself, which C# does not compile. The browser gets its selectors from the browser
                // type that it is connected to, see Browser.ConnectToBrowserType().
                browser = Browser.From(remotePlaywright._initializer.PreLaunchedBrowser);
                browser._shouldCloseConnectionOnClose = true;
                browser.Disconnected += (_, _) => connection.Close();
                return browser;
            },
            deadline).ConfigureAwait(false);
        if (!result.TimedOut)
        {
            return result.Result!;
        }
        else
        {
            connection.Close();
            // .NET: a timeout is a TimeoutException, an Error upstream.
            throw new TimeoutException($"Timeout {timeout.ToJsString()}ms exceeded");
        }
    }

    // .NET: raceAgainstDeadline() of packages/isomorphic/timeoutRunner.ts. The timer ends on
    // a thread of the pool, so this switches back to the dispatcher thread.
    private static async Task<(T? Result, bool TimedOut)> RaceAgainstDeadlineAsync<T>(Dispatcher dispatcher, Func<Task<T>> cb, double deadline)
    {
        var promise = cb();
        if (deadline == 0)
        {
            return (await promise.ConfigureAwait(false), false);
        }
        using var timer = new CancellationTokenSource();
        var first = await Task.WhenAny(promise, Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, deadline - Time.MonotonicTime())), timer.Token)).ConfigureAwait(false);
        timer.Cancel();
        await dispatcher.SwitchTo();
        if (first != promise)
        {
            promise.IgnoreException();
            return (default, true);
        }
        return (await promise.ConfigureAwait(false), false);
    }

    internal static async Task<Connection> ConnectToEndpointAsync(Connection parentConnection, channels.LocalUtilsConnectParams @params, channels.TimeoutOptions timeout)
    {
        var localUtils = parentConnection.LocalUtils();
        // .NET: no WebSocketTransport, it is for a client that runs in a browser.
        var transport = new JsonPipeTransport(localUtils!);
        // .NET: a connection has no "headers", so the headers of the response are not kept.
        await transport.ConnectAsync(@params, timeout).ConfigureAwait(false);
        // .NET: the connection shares the dispatcher of the connection that owns its pipe.
        var connection = new Connection(localUtils, parentConnection._instrumentation, parentConnection.Dispatcher);
        connection.MarkAsRemote();
        connection.Closed += (_, _) => transport.CloseAsync().IgnoreException();
        // .NET: the driver is another process, and the connection to it can close while the pipe
        // is open. No message of the pipe comes after that, so this connection closes with it.
        EventHandler<Exception> onParentClosed = (_, error) => connection.Close(error);
        parentConnection.Closed += onParentClosed;
        connection.Closed += (_, _) => parentConnection.Closed -= onParentClosed;

        string? closeError = null;
        void OnTransportClosed(string? reason = null)
        {
            connection.Close(!string.IsNullOrEmpty(reason) ? reason : closeError);
        }
        transport.OnClose(reason => OnTransportClosed(reason));
        async Task SendAsync(object message)
        {
            try
            {
                await transport.SendAsync(message).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // .NET: ".catch()" runs after the code that sent the message. A send that fails at
                // once would close the connection before the call is there to be failed.
                connection.Dispatcher.RunAfterCurrentItem(() => OnTransportClosed());
            }
        }
        connection.OnMessage = message =>
        {
            // .NET: the connection does not wait until the pipe has taken the message, as upstream.
            SendAsync(message).IgnoreException();
            return Task.CompletedTask;
        };
        transport.OnMessage(message =>
        {
            try
            {
                // .NET: the event of the pipe is on the dispatcher thread, which the two connections share.
                connection.Dispatch((JsonElement)message!);
            }
            catch (Exception e)
            {
                closeError = e.ToString();
                transport.CloseAsync().IgnoreException();
            }
        });
        return connection;
    }
}

// .NET: no Transport interface, JsonPipeTransport is the only transport.
internal class JsonPipeTransport
{
    private channels.JsonPipeChannel? _pipe;
    private readonly ChannelOwner<channels.LocalUtilsChannel, channels.LocalUtilsInitializer> _owner;

    internal JsonPipeTransport(ChannelOwner<channels.LocalUtilsChannel, channels.LocalUtilsInitializer> owner)
    {
        _owner = owner;
    }

    internal async Task<List<channels.NameValue>> ConnectAsync(channels.LocalUtilsConnectParams @params, channels.TimeoutOptions timeout)
    {
        var result = await _owner._channel.ConnectAsync(@params, timeout).ConfigureAwait(false);
        _pipe = result.Pipe;
        return result.Headers;
    }

    internal async Task SendAsync(object message)
    {
        await _pipe!.SendAsync(new() { Message = message }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal void OnMessage(Action<object?> callback)
    {
        _pipe!.Message += e => callback(e.Message);
    }

    internal void OnClose(Action<string?> callback)
    {
        _pipe!.Closed += e => callback(e.Reason);
    }

    internal async Task CloseAsync()
    {
        try
        {
            await _pipe!.CloseAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }
}
