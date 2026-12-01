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

using System.Text.Json;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>page.waitForURL()</c> that upstream does not have.</summary>
public class PageWaitForUrlTests : UpstreamPageTest
{
    // See https://github.com/microsoft/playwright-dotnet/issues/3364
    [DotNetTest]
    public async Task ShouldNotMissNavigationCommittedRightAfterTheCall()
    {
        // Page A navigates to B a few milliseconds after it loads. The wait must see that
        // navigation even when it commits right after WaitForURLAsync was called: the check of
        // the current URL and the subscription to the next navigation are one step.
        Server.SetRoute("/a.html", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End("<script>addEventListener('load', () => setTimeout(() => location.href = '/b.html', 5))</script>");
        });
        Server.SetRoute("/b.html", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End("<h1>b</h1>");
        });
        for (int i = 0; i < 10; i++)
        {
            await Page.GotoAsync(Server.Prefix + "/a.html");
            await Page.WaitForURLAsync("**/b.html", new() { Timeout = 5000 });
        }
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3399
    [DotNetTest]
    public async Task ShouldNotMissLoadThatFiresRightAfterTheCall()
    {
        // Each page links to the next one and loads a script. The response arrives first, and
        // `load` follows a few milliseconds later: right when WaitForURLAsync checks the load
        // state of a URL that already matches and subscribes to the next one.
        Server.SetRoute("/slow-script.js", async (req, res) =>
        {
            res.SetHeader("Content-Type", "application/javascript");
            await Task.Delay(5);
            res.End("window.resourceLoaded = true;");
        });
        for (int i = 0; i < 20; i++)
        {
            int next = i + 1;
            Server.SetRoute($"/p/{i}", (req, res) =>
            {
                res.SetHeader("Content-Type", "text/html");
                res.End($"<a href='/p/{next}'>next</a><script src='/slow-script.js'></script>");
            });
        }
        await Page.GotoAsync(Server.Prefix + "/p/0");
        for (int i = 1; i < 20; i++)
        {
            var response = await Page.RunAndWaitForResponseAsync(
                () => Page.Locator("a").ClickAsync(),
                r => r.Request.IsNavigationRequest && r.Status == 200);
            await Page.WaitForURLAsync(response.Url, new() { WaitUntil = WaitUntilState.Load, Timeout = 5000 });
            Assert.That(await Page.EvaluateAsync<bool>("window.resourceLoaded === true"), Is.True);
        }
    }

    [DotNetTest]
    public async Task ShouldNotBlockTheDispatcherWhileMatchingTheUrl()
    {
        // The predicate is user code and runs on the dispatcher thread, like an event handler.
        // Awaiting a call from there is fine; this test pins that the wait does not hold anything
        // that the reply to that call would need.
        await Page.GotoAsync(Server.EmptyPage);
        Task<JsonElement?> evaluate = null;
        await Page.WaitForURLAsync(url =>
        {
            evaluate ??= Page.EvaluateAsync("() => { document.body.appendChild(document.createElement('iframe')); }");
            return true;
        });
        await evaluate!;
        Assert.That(Page.Frames.Count, Is.EqualTo(2));
    }
}
