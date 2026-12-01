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

using System.Text.RegularExpressions;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>page.route()</c> that upstream does not have.</summary>
public class PageRouteTests : UpstreamBrowserTest
{
    // See https://github.com/microsoft/playwright-dotnet/pull/1935
    [DotNetTest]
    public async Task ShouldUnroutePageWithBaseURL()
    {
        var context = await ContextFactory(new() { BaseURL = Server.Prefix });
        var page = await context.NewPageAsync();
        var intercepted = new List<int>();

        await page.RouteAsync("/empty.html", route =>
        {
            intercepted.Add(1);
            route.ContinueAsync();
        });

        void handler2(IRoute route)
        {
            intercepted.Add(2);
            route.ContinueAsync();
        }
        await page.RouteAsync("/empty.html", handler2);

        await page.GotoAsync(Server.EmptyPage);
        Assert.That(intercepted, Is.EqualTo(new[] { 2 }));

        intercepted.Clear();
        await page.UnrouteAsync("/empty.html", handler2);
        await page.GotoAsync(Server.EmptyPage);
        Assert.That(intercepted, Is.EqualTo(new[] { 1 }));
    }

    [DotNetTest]
    public async Task ShouldHonourLeadingInlineRegexFlags()
    {
        var page = await PageFixture();
        await page.RouteAsync(new Regex(@"(?i).+\.CSS$"), (route) => route.AbortAsync());

        int failedRequests = 0;
        page.RequestFailed += (_, _) => ++failedRequests;
        var response = await page.GotoAsync(Server.Prefix + "/one-style.html");
        Assert.That(response.Ok, Is.True);
        Assert.That(failedRequests, Is.EqualTo(1));
    }

    [DotNetTest]
    public async Task ShouldThrowInvalidOperationExceptionWhenARouteIsHandledTwice()
    {
        var page = await PageFixture();
        var tcs = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        await page.RouteAsync("**/*", async route =>
        {
            await route.ContinueAsync();
            try
            {
                await route.ContinueAsync();
                tcs.TrySetResult(null);
            }
            catch (Exception e)
            {
                tcs.TrySetResult(e);
            }
        });
        await page.GotoAsync(Server.EmptyPage);
        var exception = await tcs.Task;
        Assert.That(exception, Is.InstanceOf<InvalidOperationException>());
        Assert.That(exception.Message, Is.EqualTo("Route is already handled!"));
    }
}
