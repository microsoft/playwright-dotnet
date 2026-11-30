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
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Playwright.Impl;

namespace Microsoft.Playwright;

[SuppressMessage("Microsoft.Design", "CA1724", Justification = "Playwright is the entrypoint for all languages.")]
public static class Playwright
{
    // A message is as deep as the value that an evaluate takes or returns.
    private static readonly JsonSerializerOptions _jsonSerializerOptions = new() { MaxDepth = 1000 };

    /// <summary>
    /// Launches Playwright.
    /// </summary>
    /// <returns>A <see cref="Task"/> that completes when the playwright driver is ready to be used.</returns>
    public static async Task<IPlaywright> CreateAsync()
    {
        var transport = new StdIOTransport();
        var connection = new Connection();

        EventHandler<byte[]> onMessageReceived = (_, message) =>
        {
            TraceMessage("channel:recv", message);
            connection.PostMessage(JsonSerializer.Deserialize<JsonElement>(message, _jsonSerializerOptions));
        };
        EventHandler<string> onLogReceived = (_, log) =>
        {
            // workaround for https://github.com/nunit/nunit/issues/4144
            var writer = Environment.GetEnvironmentVariable("PWAPI_TO_STDOUT") != null ? Console.Out : Console.Error;
            writer.WriteLine(log);
        };
        EventHandler<Exception> onTransportClosed = (_, reason) => connection.Close(reason);

        transport.MessageReceived += onMessageReceived;
        transport.LogReceived += onLogReceived;
        transport.TransportClosed += onTransportClosed;
        connection.OnMessage = message =>
        {
            var rawMessage = JsonSerializer.SerializeToUtf8Bytes(message, _jsonSerializerOptions);
            TraceMessage("channel:send", rawMessage);
            return transport.SendAsync(rawMessage);
        };
        connection.Closed += (_, reason) =>
        {
            // Break Connection<->Transport closure cycles and release the underlying
            // process / token / reader task, so that callers who call `Dispose` on a
            // short-lived Playwright don't accumulate orphaned graphs.
            transport.MessageReceived -= onMessageReceived;
            transport.LogReceived -= onLogReceived;
            transport.TransportClosed -= onTransportClosed;
            connection.OnMessage = null;
            transport.Close(reason);
            transport.Dispose();
        };
        try
        {
            return await connection.InitializePlaywrightAsync().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            connection.Close(e);
            throw;
        }
    }

    private static void TraceMessage(string name, byte[] rawMessage)
    {
        if (DebugLogger.IsEnabled(name))
        {
            DebugLogger.Log(name, Encoding.UTF8.GetString(rawMessage));
        }
    }
}
