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

using System.Diagnostics;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>context.tracing</c> that upstream does not have.</summary>
public class TracingTests : UpstreamBrowserTest
{
    // See https://github.com/microsoft/playwright-dotnet/pull/1965
    [DotNetTest]
    public async Task ShouldNotThrowWhenStoppingWithoutPassingATraceFile()
    {
        var context = await ContextFixture();
        await context.Tracing.StartAsync(new() { Snapshots = true });
        await context.Tracing.StopAsync();
    }

    [DotNetTest]
    public async Task ShouldThrowOnDuplicateStartHar()
    {
        var context = await ContextFixture();
        var harPath = Info.OutputPath("test.har");
        await context.Tracing.StartHarAsync(harPath);
        var error = await ThrowsAsync<PlaywrightException>(() => context.Tracing.StartHarAsync(harPath));
        Assert.That(error.Message, Does.Contain("HAR recording has already been started"));
        await context.Tracing.StopHarAsync();
    }

    [DotNetTest]
    public async Task ShouldCollectSources()
    {
        var context = await ContextFixture();
        await context.Tracing.StartAsync(new() { Sources = true });

        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.Prefix + "/empty.html");
        await page.SetContentAsync("<button>Click</button>");
        async Task MyMethodOuter()
        {
            async Task MyMethodInner()
            {
                await page.GetByText("Click").ClickAsync();
            }
            await MyMethodInner();
        }
        await MyMethodOuter();
        await page.CloseAsync();
        await context.Tracing.StopAsync(new() { Path = Info.OutputPath("trace.zip") });

        var trace = await ParseTraceRaw(Info.OutputPath("trace.zip"));
        Assert.That(trace.Actions, Is.EqualTo(new[]
        {
            "Create page",
            $"Navigate {Server.Host}/empty.html",
            "Set content",
            "Click getByText('Click')",
            "Close page",
        }));
        var thisFile = new StackFrame(true).GetFileName();
        var lines = await File.ReadAllLinesAsync(thisFile);
        // The click has a frame for each of the two local functions and one for the test.
        var click = trace.Stacks[trace.ActionObjects[3]["callId"].GetString()];
        Assert.That(click.Select(frame => frame.File), Is.EqualTo(new[] { thisFile, thisFile, thisFile }));
        Assert.That(click.Select(frame => lines[frame.Line - 1].Trim()), Is.EqualTo(new[]
        {
            "await page.GetByText(\"Click\").ClickAsync();",
            "await MyMethodInner();",
            "await MyMethodOuter();",
        }));
        var setContent = trace.Stacks[trace.ActionObjects[2]["callId"].GetString()];
        Assert.That(lines[setContent[0].Line - 1].Trim(), Is.EqualTo("await page.SetContentAsync(\"<button>Click</button>\");"));
    }

    [DotNetTest]
    public async Task ShouldSendDotNetTitles()
    {
        var context = await ContextFixture();
        await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });

        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        await page.SetContentAsync("<a target=_blank rel=noopener href=\"/one-style.html\">yo</a>");
        var page1 = await context.RunAndWaitForPageAsync(() => page.ClickAsync("a"));
        Assert.That(await page1.EvaluateAsync<int>("1 + 41"), Is.EqualTo(42));
        // There should be a Route.ContinueAsync() entry for it in the trace.
        await page1.RouteAsync("**/empty.html", route => route.ContinueAsync());
        await page1.GotoAsync(Server.EmptyPage, new() { Timeout = 0 });
        // For internal routes, which are not handled there should be no Route.ContinueAsync() entry.
        await page1.GotoAsync(Server.Prefix + "/one-style.html", new() { Timeout = 0 });
        await context.Tracing.StopAsync(new() { Path = Info.OutputPath("trace.zip") });

        var (_, _, actions, _, _) = await ParseTraceRaw(Info.OutputPath("trace.zip"));
        Assert.That(actions, Is.EqualTo(new[]
        {
            "Create page",
            $"Navigate {Server.Host}/empty.html",
            "Set content",
            "Wait for event \"Page\"",
            "Click locator('a')",
            "Evaluate",
            "Route requests",
            $"Navigate {Server.Host}/empty.html",
            "Continue request",
            $"Navigate {Server.Host}/one-style.html",
        }));
    }
}
