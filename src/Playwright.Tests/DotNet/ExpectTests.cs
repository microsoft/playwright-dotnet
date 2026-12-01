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
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>
/// Tests of <c>Expect()</c> that the registry does not have: upstream has them in
/// tests/playwright-test/expect.spec.ts.
/// </summary>
public class ExpectTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldIncludeCustomExpectMessageWithWebFirstAssertions()
    {
        await Page.SetContentAsync("<div></div>");
        var locator = Page.Locator("input");
        var error = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(locator, "should be logged in").ToBeVisibleAsync(new() { Timeout = 1000 }));
        Assert.That(error.Message, Does.StartWith("should be logged in"));
        Assert.That(error.Message, Does.Contain("Expect(locator).ToBeVisibleAsync() failed"));

        // Custom message also propagates through Not.
        await Page.SetContentAsync("<input>");
        var present = Page.Locator("input");
        var notError = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(present, "should not be present").Not.ToBeVisibleAsync(new() { Timeout = 1000 }));
        Assert.That(notError.Message, Does.StartWith("should not be present"));
    }
}
