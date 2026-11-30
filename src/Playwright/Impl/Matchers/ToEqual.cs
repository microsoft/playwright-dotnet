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
