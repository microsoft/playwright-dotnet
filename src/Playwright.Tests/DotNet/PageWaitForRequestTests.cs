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

/// <summary>Tests of <c>Page.RunAndWaitForRequestAsync()</c>, the .NET form of <c>page.waitForRequest()</c> with an action.</summary>
public class PageWaitForRequestTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldWork()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var request = await Page.RunAndWaitForRequestAsync(() => Page.EvaluateAsync(@"() => {
                  fetch('/digits/1.png');
                  fetch('/digits/2.png');
                  fetch('/digits/3.png');
                }"), Server.Prefix + "/digits/2.png");

        Assert.That(request.Url, Is.EqualTo(Server.Prefix + "/digits/2.png"));
    }

    [DotNetTest]
    public async Task ShouldWorkWithPredicate()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var request = await Page.RunAndWaitForRequestAsync(() => Page.EvaluateAsync<string>(@"() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }"), e => e.Url == Server.Prefix + "/digits/2.png");

        Assert.That(request.Url, Is.EqualTo(Server.Prefix + "/digits/2.png"));
    }

    [DotNetTest]
    public Task ShouldRespectTimeout()
    {
        return ThrowsAsync<TimeoutException>(
            () => Page.RunAndWaitForRequestAsync(() => Task.CompletedTask, _ => false, new() { Timeout = 1 }));
    }

    [DotNetTest]
    public async Task ShouldRespectDefaultTimeout()
    {
        Page.SetDefaultTimeout(1);
        var exception = await ThrowsAsync<TimeoutException>(
            () => Page.RunAndWaitForRequestAsync(() => Task.CompletedTask, _ => false));
        Assert.That(exception.Message, Does.Contain("Timeout 1ms exceeded while waiting for event \"Request\""));
    }

    [DotNetTest]
    public async Task ShouldWorkWithNoTimeout()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var request = await Page.RunAndWaitForRequestAsync(() => Page.EvaluateAsync(@"() => setTimeout(() => {
                    fetch('/digits/1.png');
                    fetch('/digits/2.png');
                    fetch('/digits/3.png');
                }, 50)"), Server.Prefix + "/digits/2.png", new() { Timeout = 0 });

        Assert.That(request.Url, Is.EqualTo(Server.Prefix + "/digits/2.png"));
    }

    [DotNetTest]
    public async Task ShouldWorkWithUrlMatch()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var request = await Page.RunAndWaitForRequestAsync(() => Page.EvaluateAsync<string>(@"() => {
                    fetch('/digits/1.png');
                }"), new Regex(@"/digits/\d.png"));

        Assert.That(request.Url, Is.EqualTo(Server.Prefix + "/digits/1.png"));
    }
}
