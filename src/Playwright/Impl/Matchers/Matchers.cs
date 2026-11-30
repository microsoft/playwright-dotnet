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

using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of what the matchers of packages/playwright/src/matchers/matchers.ts share.
// .NET: the matchers are the members of the assertions of the API: the ones of a locator are
// in LocatorAssertions.cs, toHaveTitle() and toHaveURL() in PageAssertions.cs, toBeOK() in
// APIResponseAssertions.cs and toPass() in FunctionAssertions.cs.

// .NET: "utils" is MatcherUtils, and there is no "promise".
internal class ExpectMatcherStateInternal
{
    public required bool IsNot { get; set; }

    public required double Timeout { get; set; }

    public required string Title { get; set; }
}

internal class SerializeExpectedTextValuesOptions
{
    public bool? MatchSubstring { get; set; }

    public bool? NormalizeWhiteSpace { get; set; }

    public bool? IgnoreCase { get; set; }
}

internal static class Matchers
{
    // .NET: an item is a string or a Regex.
    internal static List<channels.ExpectedTextValue> SerializeExpectedTextValues(IEnumerable items, SerializeExpectedTextValuesOptions? options = null)
    {
        var result = new List<channels.ExpectedTextValue>();
        foreach (object? i in items)
        {
            result.Add(new()
            {
                String = i is string @string ? @string : null,
                RegexSource = i is Regex regexSource ? regexSource.GetSourceAndFlags().Source : null,
                RegexFlags = i is Regex regexFlags ? regexFlags.GetSourceAndFlags().Flags : null,
                MatchSubstring = options?.MatchSubstring,
                IgnoreCase = options?.IgnoreCase,
                NormalizeWhiteSpace = options?.NormalizeWhiteSpace,
            });
        }
        return result;
    }

    // .NET: no computeMatcherTitleSuffix(), it is for the steps of the test runner.

    // .NET: no testInfo, so the deadline of the matcher is the only one.
    internal static (double Deadline, string TimeoutMessage) DeadlineForMatcher(double timeout)
    {
        double startTime = Time.MonotonicTime();
        double matcherDeadline = timeout != 0 ? startTime + timeout : 0;
        string matcherMessage = $"Timeout {timeout.ToJsString()}ms exceeded while waiting on the predicate";
        return (matcherDeadline, matcherMessage);
    }
}
