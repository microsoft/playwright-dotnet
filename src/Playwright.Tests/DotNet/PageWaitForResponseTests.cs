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
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>page.waitForResponse()</c> with an action that upstream does not have.</summary>
public class PageWaitForResponseTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldImmediateExceptionPreemptTimeout()
    {
        await ThrowsAsync<InvalidOperationException>(
            () => Page.RunAndWaitForResponseAsync(() => throw new InvalidOperationException("Custom exception"),
                _ => false, new() { Timeout = 1000 }));
    }

    [DotNetTest]
    public async Task ShouldDelayedExceptionPreemptTimeout()
    {
        await ThrowsAsync<InvalidOperationException>(
            () => Page.RunAndWaitForResponseAsync(
                () => Task.Delay(100).ContinueWith(t => throw new InvalidOperationException("Custom exception")),
                _ => false, new() { Timeout = 2000 }));
    }

    // See https://github.com/microsoft/playwright-dotnet/pull/3256
    [DotNetTest]
    public async Task ShouldNotDeadlockWhenBlockingAfterTheWait()
    {
        // The code after the wait used to run inside the handler of the `response` event, on the
        // thread that delivers messages, so a synchronous wait there never got its reply.
        await Page.GotoAsync(Server.EmptyPage);
        var response = await Page.RunAndWaitForResponseAsync(() => Page.EvaluateAsync<string>(@"() => {
                    fetch('/digits/1.png');
                }"), Server.Prefix + "/digits/1.png");
        Assert.That(response.Url, Is.EqualTo(Server.Prefix + "/digits/1.png"));
        Assert.That(Task.Run(() => Page.GotoAsync(Server.EmptyPage)).Wait(10_000), Is.True);
    }

    [DotNetTest]
    public async Task ShouldWork()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var response = await Page.RunAndWaitForResponseAsync(() => Page.EvaluateAsync<string>(@"() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }"), Server.Prefix + "/digits/2.png");

        Assert.That(response.Url, Is.EqualTo(Server.Prefix + "/digits/2.png"));
    }

    [DotNetTest]
    public Task ShouldRespectTimeout()
    {
        return ThrowsAsync<TimeoutException>(
            () => Page.RunAndWaitForResponseAsync(() => Task.CompletedTask, _ => false, new() { Timeout = 1, }));
    }

    [DotNetTest]
    public Task ShouldRespectDefaultTimeout()
    {
        Page.SetDefaultTimeout(1);
        return ThrowsAsync<TimeoutException>(
            () => Page.RunAndWaitForResponseAsync(() => Task.CompletedTask, _ => false));
    }

    [DotNetTest]
    public async Task ShouldWorkWithPredicate()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var response = await Page.RunAndWaitForResponseAsync(() => Page.EvaluateAsync<string>(@"() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }"), e => e.Url == Server.Prefix + "/digits/2.png");

        Assert.That(response.Url, Is.EqualTo(Server.Prefix + "/digits/2.png"));
    }

    [DotNetTest]
    public async Task ShouldWorkWithNoTimeout()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var response = await Page.RunAndWaitForResponseAsync(() => Page.EvaluateAsync(@"() => setTimeout(() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }, 50)"), Server.Prefix + "/digits/2.png", new() { Timeout = 0 });

        Assert.That(response.Url, Is.EqualTo(Server.Prefix + "/digits/2.png"));
    }

    [DotNetTest]
    public async Task ShouldWorkWithUrlMatch()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var response = await Page.RunAndWaitForResponseAsync(() => Page.EvaluateAsync<string>(@"() => {
                    fetch('/digits/1.png');
                }"), new Regex(@"/digits/\d.png"));

        Assert.That(response.Url, Is.EqualTo(Server.Prefix + "/digits/1.png"));
    }
}
