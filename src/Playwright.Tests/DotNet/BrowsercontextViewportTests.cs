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

/// <summary>Tests of the viewport of a context that upstream does not have.</summary>
public class BrowsercontextViewportTests : UpstreamBrowserTest
{
    // See https://github.com/microsoft/playwright-dotnet/pull/1543
    [DotNetTest]
    public async Task ShouldIgnoreScreensizeWhenViewportIsNull()
    {
        var context = await ContextFactory(new()
        {
            ScreenSize = new() { Width = 750, Height = 1334 },
            ViewportSize = ViewportSize.NoViewport,
        });
        var page = await context.NewPageAsync();
        Assert.That(await page.EvaluateAsync<bool>("() => matchMedia('(device-height: 1334px)').matches"), Is.False);
        Assert.That(await page.EvaluateAsync<bool>("() => matchMedia('(device-width: 750px)').matches"), Is.False);
        Assert.That(page.ViewportSize, Is.Null);
    }
}
