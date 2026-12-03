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

using Microsoft.Playwright.Impl;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of the connection to the driver.</summary>
public class ConnectionTests : UpstreamBrowserTest
{
    // See https://github.com/microsoft/playwright-dotnet/issues/3422
    [DotNetTest]
    public async Task ShouldFailCallsQueuedBehindASendThatClosesTheConnection()
    {
        using var localPlaywright = await Microsoft.Playwright.Playwright.CreateAsync();
        var browser = await localPlaywright[BrowserName].LaunchAsync(LaunchOptions());
        var page = await browser.NewPageAsync();
        var connection = ((Microsoft.Playwright.Impl.Playwright)localPlaywright)._connection;

        var sendStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failSend = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += (_, _) => closed.TrySetResult(true);
        // A write that fails: the transport closes the connection, and only then the send returns.
        connection.OnMessage = async _ =>
        {
            sendStarted.TrySetResult(true);
            await failSend.Task;
            connection.Close(new IOException("write failed"));
            await closed.Task;
        };

        // The first call is in the send, and the other calls wait behind it in the send queue.
        var calls = Enumerable.Range(0, 20).Select(_ => page.EvaluateAsync("1")).ToArray();
        await sendStarted.Task;
        var queued = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Dispatcher.Post(() => queued.TrySetResult(true));
        await queued.Task;

        failSend.SetResult(true);
        foreach (var call in calls)
        {
            var exception = await ThrowsAsync<TargetClosedException>(() => call.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.That(exception.Message, Does.Contain("write failed"));
        }
        await ThrowsAsync<TargetClosedException>(() => page.EvaluateAsync("1"));
    }
}
