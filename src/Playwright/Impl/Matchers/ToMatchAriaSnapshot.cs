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
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright/src/matchers/toMatchAriaSnapshot.ts.

internal class ToMatchAriaSnapshotOptions
{
    public double? Timeout { get; set; }
}

internal static class ToMatchAriaSnapshot
{
    private static readonly string[] _receiverTypes = { "Page", "Locator" };
    private static readonly Regex _whitespacePrefix = new("^(\\s*)");

    // .NET: "receiver" is a Locator or a Page. The expected snapshot is always a string: a
    // snapshot in a file, the "updateSnapshots" and "ignoreSnapshots" options, the baseline
    // that a run generates and the "children" option of the config are for the test runner.
    internal static async Task<MatcherResult> ToMatchAriaSnapshotAsync(
        ExpectMatcherStateInternal @this,
        object receiver,
        string expectedParam,
        ToMatchAriaSnapshotOptions? options = null)
    {
        const string matcherName = "ToMatchAriaSnapshotAsync";
        MatcherHint.ExpectTypes(receiver, _receiverTypes, matcherName);
        var locator = receiver is Page ? null : (Locator)receiver;

        string expected = expectedParam;
        double timeout = options?.Timeout ?? @this.Timeout;

        expected = Unshift(expected);

        var expectParams = new FrameExpectOptions { ExpectedValue = expected, IsNot = @this.IsNot, Timeout = timeout, Title = @this.Title };
        var result = locator != null ?
            await locator.ExpectAsync("to.match.aria", expectParams).ConfigureAwait(false) :
            await ((Frame)((Page)receiver).MainFrame).ExpectAsync("to.match.aria", expectParams).ConfigureAwait(false);
        bool pass = result.Matches;
        var received = result.Received;
        var log = result.Log;
        bool? timedOut = result.TimedOut;
        string? errorMessage = result.ErrorMessage;
        // .NET: "typedReceived.raw": the value is an object with "raw" and "regex".
        string? typedReceivedRaw = received?.Value is IDictionary<string, object?> typedReceived && typedReceived.TryGetValue("raw", out object? raw) ? raw as string : null;

        Func<string> message = () =>
        {
            string? printedExpected = null;
            string? printedReceived = null;
            (string ExpectedLine, string ReceivedLine)? printedDiff = null;
            if (!string.IsNullOrEmpty(errorMessage))
            {
                printedExpected = $"Expected: {(@this.IsNot ? "not " : string.Empty)}{MatcherUtils.PrintExpected(expected)}";
            }
            else if (pass)
            {
                string receivedString = MatcherHint.PrintReceivedStringContainExpectedSubstring(typedReceivedRaw ?? string.Empty, (typedReceivedRaw ?? string.Empty).IndexOf(expected, StringComparison.Ordinal), expected.Length);
                printedExpected = $"Expected: not {MatcherUtils.PrintExpected(expected)}";
                printedReceived = $"Received: {receivedString}";
            }
            else
            {
                printedDiff = MatcherUtils.PrintDiffOrStringify(expected, typedReceivedRaw, "Expected", "Received");
            }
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
                ErrorMessage = errorMessage,
                Log = log,
            });
        };

        if (!string.IsNullOrEmpty(errorMessage))
        {
            return new() { Pass = @this.IsNot, Message = message, Name = "ToMatchAriaSnapshotAsync", Expected = expected };
        }

        return new()
        {
            Name = matcherName,
            Expected = expected,
            Message = message,
            Pass = pass,
            Actual = typedReceivedRaw,
            Log = log,
            Timeout = timedOut == true ? timeout : null,
        };
    }

    private static string Unshift(string snapshot)
    {
        string[] lines = snapshot.Split('\n');
        int whitespacePrefixLength = 100;
        foreach (string line in lines)
        {
            if (string.IsNullOrEmpty(line.Trim()))
            {
                continue;
            }
            var match = _whitespacePrefix.Match(line);
            if (match.Success && match.Groups[1].Length < whitespacePrefixLength)
            {
                whitespacePrefixLength = match.Groups[1].Length;
            }
        }
        return string.Join("\n", lines.Where(t => !string.IsNullOrEmpty(t.Trim())).Select(line => line.Substring(whitespacePrefixLength)));
    }
}
