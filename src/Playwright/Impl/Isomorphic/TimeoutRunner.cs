/*
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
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
