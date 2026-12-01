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

/// <summary>Tests of the matchers of tests/page/expect-misc.spec.ts that upstream does not have.</summary>
public class ExpectMiscTests : UpstreamPageTest
{
    // EX-205 with the two arrays of the .NET API in place of the mixed one.
    [DotNetTest]
    public async Task ToHaveClassPassWithArray()
    {
        await Page.SetContentAsync("<div class=\"foo\"></div><div class=\"bar\"></div><div class=\"baz\"></div>");
        var locator = Page.Locator("div");
        await Expect(locator).ToHaveClassAsync(new[] { "foo", "bar", "baz" });
        await Expect(locator).ToHaveClassAsync(new Regex[] { new("^f.o$"), new("^b.r$"), new("^[a-z]az$") });
    }

    [DotNetTest]
    public async Task ShouldBeAbleToSetDefaultTimeout()
    {
        try
        {
            SetDefaultExpectTimeout(1111);
            var exception = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(Page.Locator("input")).Not.ToBeCheckedAsync());
            Assert.That(exception.Message, Does.Contain("Expect(locator).Not.ToBeCheckedAsync() failed"));
            Assert.That(exception.Message, Does.Contain("Expect \"Not.ToBeCheckedAsync\" Locator(\"input\") with timeout 1111ms"));
        }
        finally
        {
            SetDefaultExpectTimeout(5000);
        }
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/2940
    [DotNetTest]
    public async Task ShouldThrowAssertionExceptionWhenPageIsClosed()
    {
        await Page.CloseAsync();
        var exception = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(Page.Locator("div")).ToBeVisibleAsync());
        Assert.That(exception.Message, Does.Contain("Expect(locator).ToBeVisibleAsync() failed"));
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3342
    [DotNetTest]
    public async Task ShouldKeepTheDataOfAFailedExpectSerializable()
    {
        await Page.SetContentAsync("<div>hello</div>");
        var frame = (Microsoft.Playwright.Impl.Frame)Page.MainFrame;
        var exception = await ThrowsAsync<Exception>(() => frame._channel.ExpectAsync(
            new() { Selector = "div", Expression = "to.be.hidden", IsNot = false },
            new() { Signal = null, Timeout = 300 }));
        Assert.That(exception.Data[Microsoft.Playwright.Impl.Connection.ErrorDetailsDataKey], Is.Not.Null);
        // .NET Framework throws when a value that is not serializable is put into Exception.Data.
        foreach (System.Collections.DictionaryEntry entry in exception.Data)
        {
#pragma warning disable SYSLIB0050
            Assert.That(entry.Value == null || entry.Value.GetType().IsSerializable, Is.True, $"{entry.Key} is a {entry.Value?.GetType()}");
#pragma warning restore SYSLIB0050
        }
    }
}
