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
