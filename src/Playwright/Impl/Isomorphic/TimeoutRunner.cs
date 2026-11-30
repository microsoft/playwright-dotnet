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
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright.Helpers;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/isomorphic/timeoutRunner.ts.</summary>
internal static class TimeoutRunner
{
    private static readonly int[] _defaultPollIntervals = { 100, 250, 500, 1000 };

    // .NET: "{ result: T, timedOut: false } | { timedOut: true }" is a tuple whose Result is
    // the default value when the deadline came first.
    internal static async Task<(T? Result, bool TimedOut)> RaceAgainstDeadlineAsync<T>(Func<Task<T>> cb, double deadline)
    {
        // .NET: Promise.race() with a timer is Task.WhenAny() with Task.Delay(), and clearTimeout()
        // is the cancellation of the delay.
        using var timer = new CancellationTokenSource();
        var promise = cb();
        if (deadline == 0)
        {
            return (await promise.ConfigureAwait(false), false);
        }
        try
        {
            // .NET: Task.Delay() takes no more than int.MaxValue milliseconds.
            var timeout = Task.Delay(TimeSpan.FromMilliseconds(Math.Min(int.MaxValue, Math.Max(0, deadline - Time.MonotonicTime()))), timer.Token);
            if (await Task.WhenAny(promise, timeout).ConfigureAwait(false) == promise)
            {
                return (await promise.ConfigureAwait(false), false);
            }
            // A failure that lost the race has nobody to see it.
            promise.IgnoreException();
            return (default, true);
        }
        finally
        {
            timer.Cancel();
        }
    }

    internal static async Task<(T? Result, bool TimedOut)> PollAgainstDeadlineAsync<T>(Func<Task<(bool ContinuePolling, T Result)>> callback, double deadline, IEnumerable<int>? intervals = null)
    {
        var pollIntervals = (intervals ?? _defaultPollIntervals).ToList();
        int lastPollInterval = 1000;
        if (pollIntervals.Count > 0)
        {
            lastPollInterval = pollIntervals[pollIntervals.Count - 1];
            pollIntervals.RemoveAt(pollIntervals.Count - 1);
        }
        T? lastResult = default;
        // .NET: "Promise.resolve().then(callback)" makes a callback that throws a promise that
        // is rejected. There is no microtask to start it in.
        async Task<(bool ContinuePolling, T Result)> WrappedCallbackAsync() => await callback().ConfigureAwait(false);
        Func<Task<(bool ContinuePolling, T Result)>> wrappedCallback = WrappedCallbackAsync;
        while (true)
        {
            double time = Time.MonotonicTime();
            if (deadline != 0 && time >= deadline)
            {
                break;
            }
            var received = await RaceAgainstDeadlineAsync(wrappedCallback, deadline).ConfigureAwait(false);
            if (received.TimedOut)
            {
                break;
            }
            lastResult = received.Result.Result;
            if (!received.Result.ContinuePolling)
            {
                return (lastResult, false);
            }
            int interval = lastPollInterval;
            if (pollIntervals.Count > 0)
            {
                interval = pollIntervals[0];
                pollIntervals.RemoveAt(0);
            }
            if (deadline != 0 && deadline <= Time.MonotonicTime() + interval)
            {
                break;
            }
            await Task.Delay(Math.Max(0, interval)).ConfigureAwait(false);
        }
        return (lastResult, true);
    }
}
