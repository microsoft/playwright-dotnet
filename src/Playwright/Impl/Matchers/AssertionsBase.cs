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

using System;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

// Port of the call of a matcher in packages/playwright/src/matchers/expect.ts.
// .NET: Assertions.Expect() is createExpect(), and an assertions class of the API is what
// createMatchers() returns: it has the receiver and the ExpectMetaInfo, and "Not" has the
// same with "isNot" turned around. There is no "soft", no "poll", no "configure", no
// "resolves" and "rejects", and there are no matchers of the user.

internal class ExpectMetaInfo
{
    public string? Message { get; set; }

    public bool IsNot { get; set; }
}

internal class AssertionsBase
{
    // .NET: there is no expectConfig(). Assertions.SetDefaultExpectTimeout() changes the
    // default timeout for the process.
    private static float _defaultExpectTimeout = 5000;

    private protected readonly ExpectMetaInfo _info;

    private protected AssertionsBase(bool isNot, string? message)
    {
        _info = new() { Message = message, IsNot = isNot };
    }

    public static void SetDefaultTimeout(float timeout) => _defaultExpectTimeout = timeout;

    // .NET: the matcher is a function of its state, the "this" of a matcher upstream, which
    // has the receiver and the arguments in its closure.
    internal static async Task CallMatcherAsStepAsync(string matcherName, ExpectMetaInfo info, Func<ExpectMatcherStateInternal, Task<MatcherResult>> matcher)
    {
        string customMessage = info.Message ?? string.Empty;
        // .NET: the title has the name of the .NET call, 'Expect "Not.ToHaveTextAsync"' where
        // upstream has 'Expect "not toHaveText"'.
        string defaultTitle = $"{(info.IsNot ? "Not." : string.Empty)}{matcherName}";
        string title = !string.IsNullOrEmpty(customMessage) ? customMessage : "Expect " + StringUtils.EscapeWithQuotes(defaultTitle, '"');

        // .NET: no test runner, so there is no step, and an error of the matcher is thrown as it is.
        var result = await InvokeMatcherAsync(info, matcher, title).ConfigureAwait(false);
        if (result.Pass == info.IsNot)
        {
            throw MatcherHint.ExpectError(result, customMessage);
        }
    }

    private static Task<MatcherResult> InvokeMatcherAsync(
        ExpectMetaInfo info,
        Func<ExpectMatcherStateInternal, Task<MatcherResult>> matcher,
        string title)
    {
        bool isNot = info.IsNot;
        double timeout = _defaultExpectTimeout.ToDouble();
        var matcherContext = new ExpectMatcherStateInternal
        {
            IsNot = isNot,
            Timeout = timeout,
            Title = title,
        };

        return matcher(matcherContext);
    }
}
