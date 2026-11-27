/*
 * Copyright Microsoft Corporation. All rights reserved.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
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
