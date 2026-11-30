/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright/src/matchers/matcherHint.ts.

// .NET: no "diff", "suggestedRebaseline", "attachments", "softError" and "shouldNotRetryTest":
// they are for the test runner.
internal class MatcherResult
{
    public string? Name { get; set; }

    public object? Expected { get; set; }

    public required Func<string> Message { get; set; }

    public required bool Pass { get; set; }

    public object? Actual { get; set; }

    public IReadOnlyList<string>? Log { get; set; }

    public double? Timeout { get; set; }

    public string? AriaSnapshot { get; set; }

    // .NET: the error of the last attempt of ToPassAsync(), which is the cause of the exception.
    public Exception? Cause { get; set; }
}

internal class MatcherMessageDetails
{
    // .NET: no "promise", there is no "resolves" and no "rejects".
    public bool? IsNot { get; set; }

    public string? Receiver { get; set; } // Assuming 'locator' when locator is provided, 'page' otherwise.

    public required string MatcherName { get; set; }

    public required string Expectation { get; set; }

    public string? Locator { get; set; }

    public string? PrintedExpected { get; set; }

    public string? PrintedReceived { get; set; }

    public (string ExpectedLine, string ReceivedLine)? PrintedDiff { get; set; }

    public bool? TimedOut { get; set; }

    public double? Timeout { get; set; }

    public string? ErrorMessage { get; set; }

    public IReadOnlyList<string>? Log { get; set; }
}

internal static class MatcherHint
{
    private static readonly Regex _quoteOrBackslash = new("\"|\\\\");

    // .NET: ExpectError of upstream is PlaywrightAssertionException, an exception of the API,
    // so this is the function that makes one. An exception has no "matcherResult", and its
    // stack is the one of the throw.
    internal static PlaywrightAssertionException ExpectError(MatcherResult matcherResult, string customMessage)
    {
        string message = matcherResult.Message();
        if (!string.IsNullOrEmpty(customMessage))
        {
            message = customMessage + "\n\n" + message;
        }
        // .NET: upstream gives the aria snapshot of a failure to the test runner, which makes it
        // the context of the error (worker/util.ts). There is no test runner here, so it is the
        // end of the message.
        if (!string.IsNullOrEmpty(matcherResult.AriaSnapshot))
        {
            message += "\nAria snapshot:\n" + matcherResult.AriaSnapshot + "\n";
        }
        return matcherResult.Cause != null ? new PlaywrightAssertionException(message, matcherResult.Cause) : new PlaywrightAssertionException(message);
    }

    // .NET: the compiler checks the type of the receiver. What is left of the check is a
    // receiver that is null, which is an ArgumentNullException.
    internal static void ExpectTypes(object? receiver, string[] types, string matcherName)
    {
        if (receiver == null)
        {
            var commaSeparated = types.ToList();
            string lastType = commaSeparated[commaSeparated.Count - 1];
            commaSeparated.RemoveAt(commaSeparated.Count - 1);
            string typesString = commaSeparated.Count > 0 ? string.Join(", ", commaSeparated) + " or " + lastType : lastType;
            throw new ArgumentNullException($"{matcherName} can be only used with {typesString} object{(types.Length > 1 ? "s" : string.Empty)}, was called with null", (Exception?)null);
        }
    }

    // #region
    // Mirrored from https://github.com/facebook/jest/blob/f13abff8df9a0e1148baf3584bcde6d1b479edc7/packages/expect/src/print.ts with minor modifications.
    /*
     * Copyright (c) Facebook, Inc. and its affiliates. All Rights Reserved.
     *
     * This source code is licensed under the MIT license found here
     * https://github.com/facebook/jest/blob/1547740bbc26400d69f4576bf35645163e942829/LICENSE
     */

    // Format substring but do not enclose in double quote marks.
    // The replacement is compatible with pretty-format package.
    private static string PrintSubstring(string val) => _quoteOrBackslash.Replace(val, "\\$&");

    // length: not end
    internal static string PrintReceivedStringContainExpectedSubstring(string received, int start, int length)
    {
        return "\"" +
            PrintSubstring(Slice(received, 0, start)) +
            PrintSubstring(Slice(received, start, start + length)) +
            PrintSubstring(Slice(received, start + length)) +
            "\"";
    }

    // .NET: "result" is the place of the match, the "index" and the length of "result[0]" of
    // a RegExpExecArray.
    internal static string PrintReceivedStringContainExpectedResult(string received, (int Index, int Length)? result)
    {
        return result == null
            ? MatcherUtils.PrintReceived(received)
            : PrintReceivedStringContainExpectedSubstring(received, result.Value.Index, result.Value.Length);
    }

    // #endregion

    // .NET: String.prototype.slice(), which counts a negative index from the end.
    private static string Slice(string @string, int start, int? end = null)
    {
        int length = @string.Length;
        int from = start < 0 ? Math.Max(length + start, 0) : Math.Min(start, length);
        int to = end == null ? length : end.Value < 0 ? Math.Max(length + end.Value, 0) : Math.Min(end.Value, length);
        return to > from ? @string.Substring(from, to - from) : string.Empty;
    }

    internal static string FormatMatcherMessage(MatcherMessageDetails details)
    {
        string receiver = details.Receiver ?? (!string.IsNullOrEmpty(details.Locator) ? "locator" : "page");
        // .NET: the first line names the .NET call: "Expect(locator).Not.ToHaveTextAsync(expected) failed".
        string message = "Expect(" + receiver
            + ")" + (details.IsNot == true ? ".Not" : string.Empty) + "."
            + details.MatcherName
            + "(" + details.Expectation + ")"
            + " failed\n\n";

        // Sometimes diff is actually expected + received. Turn it into two lines to
        // simplify alignment logic.
        // .NET: it always is, see MatcherUtils.PrintDiffOrStringify().
        if (details.PrintedDiff != null)
        {
            details.PrintedExpected = details.PrintedDiff.Value.ExpectedLine;
            details.PrintedReceived = details.PrintedDiff.Value.ReceivedLine;
            details.PrintedDiff = null;
        }

        bool align = string.IsNullOrEmpty(details.ErrorMessage) && details.PrintedExpected?.StartsWith("Expected:", StringComparison.Ordinal) == true
            && (string.IsNullOrEmpty(details.PrintedReceived) || details.PrintedReceived!.StartsWith("Received:", StringComparison.Ordinal));
        if (!string.IsNullOrEmpty(details.Locator))
        {
            message += $"Locator: {(align ? " " : string.Empty)}{details.Locator}\n";
        }
        if (!string.IsNullOrEmpty(details.PrintedExpected))
        {
            message += details.PrintedExpected + "\n";
        }
        if (!string.IsNullOrEmpty(details.PrintedReceived))
        {
            message += details.PrintedReceived + "\n";
        }
        if (details.TimedOut == true && details.Timeout != null && details.Timeout.Value != 0)
        {
            message += $"Timeout: {(align ? " " : string.Empty)}{details.Timeout.Value.ToJsString()}ms\n";
        }
        if (!string.IsNullOrEmpty(details.ErrorMessage))
        {
            message += details.ErrorMessage;
            if (!details.ErrorMessage!.EndsWith("\n", StringComparison.Ordinal))
            {
                message += "\n";
            }
        }
        message += CallLogText(details.Log);
        return message;
    }

    internal static string CallLogText(IReadOnlyList<string>? log)
    {
        if (log == null || !log.Any(l => !string.IsNullOrEmpty(l)))
        {
            return string.Empty;
        }
        return "\nCall log:\n" + string.Join("\n", log) + "\n";
    }
}
