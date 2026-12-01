/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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

namespace Microsoft.Playwright.Tests;

public class ScrollOptionsTests : PageTestEx
{
    public override BrowserNewContextOptions ContextOptions() => new() { HasTouch = true };

    [PlaywrightTest]
    public async Task ShouldNotScrollWithoutForce()
    {
        await Page.SetContentAsync("<button style='margin-top: 2000px' onclick='window.clicked = true'>Click</button>");
        var exception = await PlaywrightAssert.ThrowsAsync<TimeoutException>(() => Page.Locator("button").ClickAsync(new() { Scroll = ScrollMode.None, Timeout = 3000 }));
        StringAssert.Contains("outside of the viewport", exception.Message);
        Assert.AreEqual(0, await Page.EvaluateAsync<int>("window.scrollY"));
        Assert.False(await Page.EvaluateAsync<bool>("() => !!window.clicked"));

        await Page.Locator("button").ClickAsync();
        Assert.True(await Page.EvaluateAsync<bool>("() => !!window.clicked"));
        Assert.Greater(await Page.EvaluateAsync<int>("window.scrollY"), 0);
    }
}
