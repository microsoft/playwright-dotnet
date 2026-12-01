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

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of the matchers of a page in packages/playwright/src/matchers/matchers.ts.</summary>
// .NET: see LocatorAssertions for what a matcher is here.
internal class PageAssertions : AssertionsBase, IPageAssertions
{
    private readonly Page _page;

    public PageAssertions(IPage page, bool isNot, string? message = null) : base(isNot, message)
    {
        _page = (Page)page;
    }

    public IPageAssertions Not => new PageAssertions(_page, !_info.IsNot, _info.Message);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveTitleAsync(string titleOrRegExp, PageAssertionsToHaveTitleOptions? options = default)
        => ToHaveTitleInternalAsync(titleOrRegExp, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveTitleAsync(Regex titleOrRegExp, PageAssertionsToHaveTitleOptions? options = default)
        => ToHaveTitleInternalAsync(titleOrRegExp, options);

    private Task ToHaveTitleInternalAsync(object? expected, PageAssertionsToHaveTitleOptions? options) => CallMatcherAsStepAsync("ToHaveTitleAsync", _info, @this =>
    {
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveTitleAsync", _page, "Page", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { NormalizeWhiteSpace = true });
            return await ((Frame)_page.MainFrame).ExpectAsync("to.have.title", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveURLAsync(string urlOrRegExp, PageAssertionsToHaveURLOptions? options = default)
        => ToHaveURLInternalAsync(urlOrRegExp, options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToHaveURLAsync(Regex urlOrRegExp, PageAssertionsToHaveURLOptions? options = default)
        => ToHaveURLInternalAsync(urlOrRegExp, options);

    // .NET: no URLPattern and no predicate, so there is no toHaveURLWithPredicate().
    private Task ToHaveURLInternalAsync(object? expected, PageAssertionsToHaveURLOptions? options) => CallMatcherAsStepAsync("ToHaveURLAsync", _info, @this =>
    {
        string? baseURL = ((BrowserContext)_page.Context)._options.BaseURL;
        expected = expected is string expectedString ? UrlMatch.ConstructURLBasedOnBaseURL(baseURL, expectedString) : expected;
        return ToMatchText.ToMatchTextAsync(@this, "ToHaveURLAsync", _page, "Page", async (isNot, timeout) =>
        {
            var expectedText = Matchers.SerializeExpectedTextValues(new[] { expected }, new() { IgnoreCase = options?.IgnoreCase });
            return await ((Frame)_page.MainFrame).ExpectAsync("to.have.url", new() { ExpectedText = expectedText, IsNot = isNot, Timeout = timeout, Title = @this.Title }).ConfigureAwait(false);
        }, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });

    // packages/playwright/src/matchers/toMatchAriaSnapshot.ts
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToMatchAriaSnapshotAsync(string expected, PageAssertionsToMatchAriaSnapshotOptions? options = default) => CallMatcherAsStepAsync("ToMatchAriaSnapshotAsync", _info, @this =>
    {
        return ToMatchAriaSnapshot.ToMatchAriaSnapshotAsync(@this, _page, expected, new() { Timeout = options?.Timeout.ToDouble() });
    });
}
