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

using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>context.route()</c> that upstream does not have.</summary>
public class BrowsercontextRouteTests : UpstreamBrowserTest
{
    [DotNetTest]
    public async Task ShouldNotThrowOnConcurrentRequest()
    {
        // A handler that fails in the library leaves a task that nobody awaits.
        var unobserved = new List<Exception>();
        EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (_, e) =>
        {
            lock (unobserved)
            {
                unobserved.Add(e.Exception);
            }
        };
        TaskScheduler.UnobservedTaskException += onUnobserved;
        try
        {
            var context = await ContextFixture();

            // provide an html page which performs a high load of requests
            await context.RouteAsync("**/empty.html", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 200,
                    Body = "<script>document.addEventListener('DOMContentLoaded', async () => { while (true) { await fetch('test.json') }})</script>",
                });
            });

            // provide a simple json to fulfill the requests
            await context.RouteAsync("**/test.json", async route =>
            {
                await route.FulfillAsync(new()
                {
                    Status = 200,
                    Body = "[]",
                });
            });

            // open 10 pages to generate load on the RouteHandler
            foreach (int pageNr in Enumerable.Range(0, 10))
            {
                await (await context.NewPageAsync()).GotoAsync(Server.EmptyPage);
            }

            // let the test run for 5 second
            await Task.Delay(5000);
            await context.CloseAsync();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            Assert.That(unobserved, Is.Empty);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= onUnobserved;
        }
    }
}
