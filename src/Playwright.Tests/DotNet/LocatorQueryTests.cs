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
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>page.locator()</c> and its options that upstream does not have.</summary>
public class LocatorQueryTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldNotEncodeUnicode()
    {
        await Page.GotoAsync(Server.EmptyPage);
        ILocator[] locators = new ILocator[] {
                Page.Locator("button", new() { HasText = "Драматург" }),
                Page.Locator("button", new() { HasTextRegex = new Regex("Драматург") }),
                Page.Locator("button", new() { Has = Page.Locator("text=Драматург") }),
            };
        foreach (var locator in locators)
        {
            var exception = await ThrowsAsync<TimeoutException>(() => locator.ClickAsync(new() { Timeout = 1_000 }));
            Assert.That(exception.Message, Does.Contain("Драматург"));
        }
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3408
    [DotNetTest]
    public async Task PageLocatorShouldSupportHasNotAndHasNotText()
    {
        await Page.SetContentAsync("<section><div><span>hello</span></div><div><span>world</span></div></section>");
        await Expect(Page.Locator("div", new() { HasNot = Page.Locator("span", new() { HasText = "world" }) })).ToHaveCountAsync(1);
        await Expect(Page.Locator("div", new() { HasNot = Page.Locator("section") })).ToHaveCountAsync(2);
        await Expect(Page.Locator("div", new() { HasNot = Page.Locator("span") })).ToHaveCountAsync(0);

        await Expect(Page.Locator("div", new() { HasNotText = "hello" })).ToHaveCountAsync(1);
        await Expect(Page.Locator("div", new() { HasNotTextString = "hello" })).ToHaveCountAsync(1);
        await Expect(Page.Locator("div", new() { HasNotTextRegex = new Regex("HELLO", RegexOptions.IgnoreCase) })).ToHaveCountAsync(1);
        await Expect(Page.Locator("div", new() { HasNotTextString = "foo" })).ToHaveCountAsync(2);
    }
}
