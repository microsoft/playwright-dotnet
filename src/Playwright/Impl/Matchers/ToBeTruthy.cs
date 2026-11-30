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

// Port of packages/playwright/src/matchers/toBeTruthy.ts.

internal class ToBeTruthyOptions
{
    public double? Timeout { get; set; }
}

internal static class ToBeTruthy
{
    internal static async Task<MatcherResult> ToBeTruthyAsync(
        ExpectMatcherStateInternal @this,
        string matcherName,
        Locator locator,
        string receiverType,
        string expected,
        string arg,
        Func<bool, double, Task<ExpectResult>> query,
        ToBeTruthyOptions? options = null)
    {
        MatcherHint.ExpectTypes(locator, new[] { receiverType }, matcherName);

        double timeout = options?.Timeout ?? @this.Timeout;

        var result = await query(@this.IsNot, timeout).ConfigureAwait(false);
        bool pass = result.Matches;
        var log = result.Log;
        bool? timedOut = result.TimedOut;
        var received = result.Received;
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

        string? printedReceived;
        string? printedExpected;
        if (pass)
        {
            printedExpected = $"Expected: not {expected}";
            printedReceived = !string.IsNullOrEmpty(errorMessage) ? string.Empty : $"Received: {expected}";
        }
        else
        {
            printedExpected = $"Expected: {expected}";
            // .NET: the text of the value, as a template literal has it.
            printedReceived = !string.IsNullOrEmpty(errorMessage) ? string.Empty : $"Received: {ValueConverter.ToDisplayString(receivedValue)}";
        }
        Func<string> message = () =>
        {
            return MatcherHint.FormatMatcherMessage(new()
            {
                IsNot = @this.IsNot,
                MatcherName = matcherName,
                Expectation = arg,
                Locator = locator.ToString(),
                Timeout = timeout,
                TimedOut = timedOut,
                PrintedExpected = printedExpected,
                PrintedReceived = printedReceived,
                ErrorMessage = errorMessage,
                Log = log,
            });
        };

        return new()
        {
            Message = message,
            Pass = pass,
            Actual = receivedValue,
            Name = matcherName,
            Expected = expected,
            Log = log,
            Timeout = timedOut == true ? timeout : null,
            AriaSnapshot = received?.AriaSnapshot,
        };
    }
}
