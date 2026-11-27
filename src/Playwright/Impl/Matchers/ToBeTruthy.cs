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
