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

// .NET: the class is public for the test framework packages, which set the default timeout.
public class AssertionsBase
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
