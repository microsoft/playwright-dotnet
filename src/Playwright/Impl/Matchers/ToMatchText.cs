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
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright/src/matchers/toMatchText.ts.

internal class ToMatchTextOptions
{
    public double? Timeout { get; set; }

    public bool? MatchSubstring { get; set; }
}

internal static class ToMatchText
{
    // .NET: "receiver" is a Locator or a Page, and "expected" is a string or a Regex.
    internal static async Task<MatcherResult> ToMatchTextAsync(
        ExpectMatcherStateInternal @this,
        string matcherName,
        object receiver,
        string receiverType,
        Func<bool, double, Task<ExpectResult>> query,
        object? expected,
        ToMatchTextOptions? options = null)
    {
        MatcherHint.ExpectTypes(receiver, new[] { receiverType }, matcherName);
        var locator = receiverType == "Locator" ? (Locator)receiver : null;

        if (
            expected is not string &&
            expected is not Regex)
        {
            string expectedErrorMessage = $"Error: expected value must be a string or regular expression\n{MatcherUtils.PrintWithType("Expected", expected, MatcherUtils.PrintExpected)}";
            // .NET: a wrong argument is an ArgumentException.
            throw new ArgumentException(MatcherHint.FormatMatcherMessage(new() { IsNot = @this.IsNot, Locator = locator?.ToString(), MatcherName = matcherName, Expectation = "expected", ErrorMessage = expectedErrorMessage }));
        }

        double timeout = options?.Timeout ?? @this.Timeout;

        var result = await query(@this.IsNot, timeout).ConfigureAwait(false);
        bool pass = result.Matches;
        var received = result.Received;
        var log = result.Log;
        bool? timedOut = result.TimedOut;
        string? errorMessage = result.ErrorMessage;

        if (pass == !@this.IsNot)
        {
            return new()
            {
                Name = matcherName,
                Message = () => string.Empty,
                Pass = pass,
                Expected = expected,
            };
        }

        string expectedSuffix = expected is string ? (options?.MatchSubstring == true ? " substring" : string.Empty) : " pattern";
        string receivedSuffix = expected is string ? (options?.MatchSubstring == true ? " string" : string.Empty) : " string";
        string? receivedValue = received?.Value as string;
        string receivedString = !string.IsNullOrEmpty(receivedValue) ? receivedValue! : string.Empty;
        string? printedReceived = null;
        string? printedExpected = null;
        (string ExpectedLine, string ReceivedLine)? printedDiff = null;
        if (pass)
        {
            if (expected is string expectedString)
            {
                printedExpected = $"Expected{expectedSuffix}: not {MatcherUtils.PrintExpected(expected)}";
                if (string.IsNullOrEmpty(errorMessage))
                {
                    string formattedReceived = MatcherHint.PrintReceivedStringContainExpectedSubstring(receivedString, receivedString.IndexOf(expectedString, StringComparison.Ordinal), expectedString.Length);
                    printedReceived = $"Received{receivedSuffix}: {formattedReceived}";
                }
            }
            else
            {
                printedExpected = $"Expected{expectedSuffix}: not {MatcherUtils.PrintExpected(expected)}";
                if (string.IsNullOrEmpty(errorMessage))
                {
                    // .NET: exec() of a RegExp. The pattern is a JavaScript one, which .NET runs here.
                    var match = ((Regex)expected!).Match(receivedString);
                    string formattedReceived = MatcherHint.PrintReceivedStringContainExpectedResult(receivedString, match.Success ? (match.Index, match.Length) : null);
                    printedReceived = $"Received{receivedSuffix}: {formattedReceived}";
                }
            }
        }
        else
        {
            if (!string.IsNullOrEmpty(errorMessage))
            {
                printedExpected = $"Expected{expectedSuffix}: {MatcherUtils.PrintExpected(expected)}";
            }
            else
            {
                printedDiff = MatcherUtils.PrintDiffOrStringify(expected, receivedString, $"Expected{expectedSuffix}", $"Received{receivedSuffix}");
            }
        }

        Func<string> message = () =>
        {
            return MatcherHint.FormatMatcherMessage(new()
            {
                IsNot = @this.IsNot,
                MatcherName = matcherName,
                Expectation = "expected",
                Locator = locator?.ToString(),
                Timeout = timeout,
                TimedOut = timedOut,
                PrintedExpected = printedExpected,
                PrintedReceived = printedReceived,
                PrintedDiff = printedDiff,
                Log = log,
                ErrorMessage = errorMessage,
            });
        };

        return new()
        {
            Name = matcherName,
            Expected = expected,
            Message = message,
            Pass = pass,
            Actual = receivedValue,
            Log = log,
            Timeout = timedOut == true ? timeout : null,
            AriaSnapshot = received?.AriaSnapshot,
        };
    }
}
