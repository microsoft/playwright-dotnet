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
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright/src/matchers/toEqual.ts.

internal class ToEqualOptions
{
    public double? Timeout { get; set; }

    public bool? Contains { get; set; }
}

internal static class ToEqual
{
    // Omit colon and one or more spaces, so can call getLabelPrinter.
    private const string ExpectedLabel = "Expected";
    private const string ReceivedLabel = "Received";

    internal static async Task<MatcherResult> ToEqualAsync(
        ExpectMatcherStateInternal @this,
        string matcherName,
        Locator locator,
        string receiverType,
        Func<bool, double, Task<ExpectResult>> query,
        object? expected,
        ToEqualOptions? options = null)
    {
        MatcherHint.ExpectTypes(locator, new[] { receiverType }, matcherName);

        double timeout = options?.Timeout ?? @this.Timeout;

        var result = await query(@this.IsNot, timeout).ConfigureAwait(false);
        bool pass = result.Matches;
        var received = result.Received;
        var log = result.Log;
        bool? timedOut = result.TimedOut;
        string? errorMessage = result.ErrorMessage;
        object? receivedValue = received?.Value;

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

        string? printedReceived = null;
        string? printedExpected = null;
        (string ExpectedLine, string ReceivedLine)? printedDiff = null;
        if (pass)
        {
            printedExpected = $"Expected: not {MatcherUtils.PrintExpected(expected)}";
            printedReceived = !string.IsNullOrEmpty(errorMessage) ? string.Empty : $"Received: {MatcherUtils.PrintReceived(receivedValue)}";
        }
        else if (!string.IsNullOrEmpty(errorMessage))
        {
            printedExpected = $"Expected: {MatcherUtils.PrintExpected(expected)}";
        }
        else if (expected is IList expectedList && receivedValue is IList receivedList)
        {
            var normalizedExpected = new List<object?>();
            for (int index = 0; index < expectedList.Count; index++)
            {
                object? exp = expectedList[index];
                object? rec = index < receivedList.Count ? receivedList[index] : null;
                if (exp is Regex regExp)
                {
                    // .NET: test() of a RegExp takes the text of a value, "undefined" for an item that
                    // is not there. The pattern is a JavaScript one, which .NET runs here.
                    normalizedExpected.Add(regExp.IsMatch(index < receivedList.Count ? ValueConverter.ToDisplayString(rec) : "undefined") ? rec : exp);
                }
                else
                {
                    normalizedExpected.Add(exp);
                }
            }
            printedDiff = MatcherUtils.PrintDiffOrStringify(
                normalizedExpected,
                receivedValue,
                ExpectedLabel,
                ReceivedLabel);
        }
        else
        {
            printedDiff = MatcherUtils.PrintDiffOrStringify(
                expected,
                receivedValue,
                ExpectedLabel,
                ReceivedLabel);
        }
        Func<string> message = () =>
        {
            return MatcherHint.FormatMatcherMessage(new()
            {
                IsNot = @this.IsNot,
                MatcherName = matcherName,
                Expectation = "expected",
                Locator = locator.ToString(),
                Timeout = timeout,
                TimedOut = timedOut,
                PrintedExpected = printedExpected,
                PrintedReceived = printedReceived,
                PrintedDiff = printedDiff,
                ErrorMessage = errorMessage,
                Log = log,
            });
        };

        // Passing the actual and expected objects so that a custom reporter
        // could access them, for example in order to display a custom visual diff,
        // or create a different error message
        return new()
        {
            Actual = receivedValue,
            Expected = expected,
            Message = message,
            Name = matcherName,
            Pass = pass,
            Log = log,
            Timeout = timedOut == true ? timeout : null,
            AriaSnapshot = received?.AriaSnapshot,
        };
    }
}
