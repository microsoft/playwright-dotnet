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

/// <summary>Tests of <c>IPlaywright.Dispose()</c>.</summary>
public class PlaywrightDisposeTests : UpstreamBrowserTest
{
    [DotNetTest]
    public async Task ShouldThrowTargetClosedExceptionAfterPlaywrightIsDisposed()
    {
        var localPlaywright = await Microsoft.Playwright.Playwright.CreateAsync();
        var disposed = false;

        try
        {
            var browser = await localPlaywright[BrowserName].LaunchAsync(LaunchOptions());
            var page = await browser.NewPageAsync();

            localPlaywright.Dispose();
            disposed = true;

            await ThrowsAsync<TargetClosedException>(() => page.TitleAsync());
        }
        finally
        {
            if (!disposed)
            {
                localPlaywright.Dispose();
            }
        }
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3419
    [DotNetTest]
    public async Task ShouldDisposeWhileDriverIsSendingEvents()
    {
        var localPlaywright = await Microsoft.Playwright.Playwright.CreateAsync();
        var browser = await localPlaywright[BrowserName].LaunchAsync(LaunchOptions());
        var page = await browser.NewPageAsync();
        var sendingEvents = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Console += (_, _) => sendingEvents.TrySetResult(true);
        await page.EvaluateAsync(ConsoleFlood);
        await sendingEvents.Task;

        // Used to hang on Windows, where the driver blocks on writing events that nobody reads.
        await Task.Run(() => localPlaywright.Dispose());
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3419
    [DotNetTest]
    public async Task ShouldDisposeFromEventHandlerWhileDriverIsSendingEvents()
    {
        var localPlaywright = await Microsoft.Playwright.Playwright.CreateAsync();
        var browser = await localPlaywright[BrowserName].LaunchAsync(LaunchOptions());
        var page = await browser.NewPageAsync();
        var disposed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var events = 0;
        page.Console += (_, _) =>
        {
            if (Interlocked.Increment(ref events) != 10)
            {
                return;
            }
            try
            {
                // The handler runs on the thread that reads the driver output.
                localPlaywright.Dispose();
                disposed.TrySetResult(true);
            }
            catch (Exception e)
            {
                disposed.TrySetException(e);
            }
        };
        await page.EvaluateAsync(ConsoleFlood);
        await disposed.Task;
    }

    // Many times more than a pipe holds, and it never stops.
    private const string ConsoleFlood = "() => { setInterval(() => { for (let i = 0; i < 200; i++) console.log('x'.repeat(20000)); }, 0); }";

    // See https://github.com/microsoft/playwright-dotnet/issues/3446
    [DotNetTest]
    public async Task ShouldFailCallsInFlightWhenPlaywrightIsDisposed()
    {
        var localPlaywright = await Microsoft.Playwright.Playwright.CreateAsync();
        var browser = await localPlaywright[BrowserName].LaunchAsync(LaunchOptions());
        var page = await browser.NewPageAsync();

        // Calls that never get a reply. They are sent in order, before the call that follows.
        var calls = Enumerable.Range(0, 20).Select(_ => page.EvaluateAsync("() => new Promise(() => {})")).ToArray();
        await page.EvaluateAsync("1");

        await Task.Run(() => localPlaywright.Dispose());
        foreach (var call in calls)
        {
            await ThrowsAsync<TargetClosedException>(() => call.WaitAsync(TimeSpan.FromSeconds(10)));
        }
    }
}
