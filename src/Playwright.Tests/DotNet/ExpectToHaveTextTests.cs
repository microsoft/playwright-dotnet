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

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>Expect(locator).ToHaveTextAsync()</c> that upstream does not have.</summary>
public class ExpectToHaveTextTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldMatchAnEmptyRegex()
    {
        await Page.SetContentAsync("<div>Text</div>");
        await Expect(Page.Locator("div")).ToHaveTextAsync(new Regex(""));
    }

    [DotNetTest]
    public async Task ShouldSupportToHaveTextWithArray()
    {
        await Page.SetContentAsync("<div>Text    \n1</div><div>Text   2a</div>");
        var locator = Page.Locator("div");
        // Should normalize whitespace.
        await Expect(locator).ToHaveTextAsync(new string[] { "Text  1", "Text 2a" });
        // But not for Regex.
        await Expect(locator).ToHaveTextAsync(new Regex[] { new Regex("Text \\s+1"), new Regex("Text   \\d+a") });
    }

    [DotNetTest]
    public async Task ShouldSupportToContainTextWithArray()
    {
        await Page.SetContentAsync("<div>Text \n1</div><div>Text2</div><div>Text3</div>");
        var locator = Page.Locator("div");
        await Expect(locator).ToContainTextAsync(new string[] { "ext     1", "ext3" });
        await Expect(locator).ToContainTextAsync(new Regex[] { new Regex("ext \\s+1"), new Regex("ext3") });
    }
}
