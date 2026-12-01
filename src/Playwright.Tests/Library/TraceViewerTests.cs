/**
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

// DO NOT TOUCH THIS LINE
// It is used in the tracing.group test.

using System.Text.RegularExpressions;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/trace-viewer.spec.ts.</summary>
public class TraceViewerTests : UpstreamBrowserTest
{
    // NOTE: set PWTEST_DEBUG_TRACE_VIEWER=1 to record/attach traces for these tests.
    // test.skip(({ trace }) => trace === 'on');
    [SetUp]
    public void Skip() => Info.Skip(Trace == "on");

    // test.skip(process.env.PW_CLOCK === 'frozen');
    [SetUp]
    public void Skip2() => Info.Skip(Environment.GetEnvironmentVariable("PW_CLOCK") == "frozen");

    // test.slow();
    [SetUp]
    public void Slow() => Info.Slow();

    [UpstreamTest("TV-004 should show tracing.group in the action list with location")]
    public async Task ShouldShowTracingGroupInTheActionListWithLocation()
    {
        var page = await PageFixture();
        var context = await ContextFixture();

        var sourceFile = Info.OutputPath("source.js");
        await File.WriteAllTextAsync(sourceFile, "buddy beaver");

        var traceViewer = await Info.Step("create trace with groups", async () =>
        {
            await page.Context.Tracing.GroupAsync("ignored group");
            return await RunAndTrace(async () =>
            {
                await context.Tracing.GroupAsync("outer group");
                await page.GotoAsync("data:text/html,<!DOCTYPE html><body><div>Hello world</div></body>");
                await context.Tracing.GroupAsync("inner group 1 {{ eager_beaver }}", new() { Location = new() { File = new System.Diagnostics.StackFrame(true).GetFileName(), Line = 17, Column = 1 } });
                await page.Locator("body").ClickAsync();
                await context.Tracing.GroupEndAsync();
                await context.Tracing.GroupAsync("inner group 2");
                await Expect(page.GetByText("Hello")).ToBeVisibleAsync();
                await context.Tracing.GroupEndAsync();
                await context.Tracing.GroupAsync("inner group 3", new() { Location = new() { File = sourceFile, Line = 1, Column = 1 } });
                await Expect(page.GetByText("Hello")).ToBeVisibleAsync();
                await context.Tracing.GroupEndAsync();
                await context.Tracing.GroupEndAsync();
            });
        });

        File.Delete(sourceFile);

        await Expect(traceViewer.ActionTitles).ToHaveTextAsync(new[]
        {
            new Regex("outer group"),
            new Regex("Navigate"),
            new Regex("inner group 1 {{ eager_beaver }}"),
            new Regex("inner group 2"),
            new Regex("inner group 3"),
            // .NET: /toBeVisible/ upstream: a matcher has its .NET name in a title of a trace.
            new Regex("ToBeVisible"),
        });

        await traceViewer.SelectAction("inner group 1");
        await traceViewer.ExpandAction("inner group 1");
        await Expect(traceViewer.ActionTitles).ToHaveTextAsync(new[]
        {
            new Regex("outer group"),
            new Regex("Navigate"),
            new Regex("inner group 1 {{ eager_beaver }}"),
            // .NET: /Click.*locator/ upstream: the trace viewer prints a locator in the language of the
            // client that made the trace.
            new Regex("Click.*Locator"),
            new Regex("inner group 2"),
            new Regex("inner group 3"),
        });
        await traceViewer.ShowSourceTab();
        await Expect(traceViewer.SourceCodeTab.Locator(".source-line-running")).ToHaveTextAsync(new Regex("DO NOT TOUCH THIS LINE"));

        await traceViewer.SelectAction("inner group 2");
        await Expect(traceViewer.SourceCodeTab.Locator(".source-line-running")).ToContainTextAsync("await context.Tracing.GroupAsync(\"inner group 2\");");

        await traceViewer.SelectAction("inner group 3");
        await Expect(traceViewer.SourceCodeTab.Locator(".source-line-running")).ToContainTextAsync("buddy beaver");
    }

    [UpstreamTest("TV-066 should display waitForLoadState even if did not wait for it")]
    public async Task ShouldDisplayWaitForLoadStateEvenIfDidNotWaitForIt()
    {
        var page = await PageFixture();
        var traceViewer = await RunAndTrace(async () =>
        {
            await page.GotoAsync(Server.EmptyPage);
            await page.WaitForLoadStateAsync(LoadState.Load);
            await page.WaitForLoadStateAsync(LoadState.Load);
        });
        await Expect(traceViewer.ActionTitles).ToHaveTextAsync(new[]
        {
            new Regex("Navigate"),
            new Regex("Wait for load state"),
            new Regex("Wait for load state"),
        });
    }
}
