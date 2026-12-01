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

/// <summary>Tests of <c>page.exposeFunction()</c> that upstream does not have.</summary>
public class PageExposeFunctionTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldReturnNullForTask()
    {
        await Page.ExposeFunctionAsync("compute", () => Task.CompletedTask);
        await Page.GotoAsync(Server.EmptyPage);
        var result = await Page.EvaluateAsync(@"async function() {
                return await compute();
            }");
        Assert.That(result, Is.Null);
    }

    [DotNetTest]
    public async Task ShouldReturnNullForTaskDelay()
    {
        await Page.ExposeFunctionAsync("compute", () => Task.Delay(100));
        await Page.GotoAsync(Server.EmptyPage);
        var result = await Page.EvaluateAsync(@"async function() {
                return await compute();
            }");
        Assert.That(result, Is.Null);
    }
}
