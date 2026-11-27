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
