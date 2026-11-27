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
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

// Port of toPass() in packages/playwright/src/matchers/matchers.ts.
// .NET: see LocatorAssertions for what a matcher is here. There is no "Not" for a function.
// .NET: the class is public for the test framework packages, see AttemptRunner.
public class FunctionAssertions : IFunctionAssertions
{
    // .NET: there is no expectConfig(). Assertions.SetDefaultExpectToPassTimeout() changes the
    // default timeout for the process, which is 30 seconds where upstream has none.
    private static float _defaultTimeout = 30_000;
    private static readonly int[] _defaultIntervals = { 100, 250, 500, 1000 };

    private readonly Func<Task> _callback;
    private readonly ExpectMetaInfo _info;

    internal FunctionAssertions(Func<Task> callback, string? message = null)
    {
        _callback = callback;
        _info = new() { Message = message, IsNot = false };
    }

    // .NET: a callback that is not async.
    internal FunctionAssertions(Action callback, string? message = null)
        : this(
            () =>
            {
                callback();
                return Task.CompletedTask;
            },
            message)
    {
    }

    /// <summary>
    /// Runs one attempt of <see cref="ToPassAsync"/>. A test framework package replaces it to
    /// keep a failed assertion of an attempt that is retried from failing the test.
    /// </summary>
    public static Func<Func<Task>, Task> AttemptRunner { get; set; } = callback => callback();

    internal static void SetDefaultTimeout(float timeout) => _defaultTimeout = timeout;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToPassAsync(FunctionAssertionsToPassOptions? options = default) => AssertionsBase.CallMatcherAsStepAsync("ToPassAsync", _info, async @this =>
    {
        // .NET: the retries never run on the dispatcher thread, also when a handler starts them
        // in its synchronous part. See docs/threading.md.
        await Transport.Dispatcher.ExitToThreadPool();
        double timeout = (options?.Timeout ?? _defaultTimeout).ToDouble();
        var intervals = options?.Intervals ?? _defaultIntervals;

        var (deadline, timeoutMessage) = Matchers.DeadlineForMatcher(timeout);
        var result = await TimeoutRunner.PollAgainstDeadlineAsync<Exception?>(
            async () =>
            {
                try
                {
                    await RunCallbackAsync().ConfigureAwait(false);
                    return (@this.IsNot, null);
                }
                catch (Exception e)
                {
                    return (!@this.IsNot, e);
                }
            },
            deadline,
            intervals).ConfigureAwait(false);

        if (result.TimedOut)
        {
            string message = result.Result != null ? string.Join("\n", new[]
            {
                result.Result.Message,
                string.Empty,
                "Call Log:",
                $"- {timeoutMessage}",
            }) : timeoutMessage;
            return new MatcherResult { Message = () => message, Pass = @this.IsNot, Cause = result.Result };
        }
        return new MatcherResult { Pass = !@this.IsNot, Message = () => string.Empty };
    });

    // .NET: the callback is user code. Every attempt runs on the thread pool, where it may
    // block while the deadline goes on.
    private Task RunCallbackAsync()
    {
        var attemptRunner = AttemptRunner;
        return Task.Run(() => attemptRunner(_callback));
    }
}
