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
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

// Port of toPass() in packages/playwright/src/matchers/matchers.ts.
// .NET: see LocatorAssertions for what a matcher is here. There is no "Not" for a function.
internal class FunctionAssertions : IFunctionAssertions
{
    // .NET: there is no expectConfig(). Assertions.SetDefaultExpectToPassTimeout() changes the
    // default timeout for the process, which is 30 seconds where upstream has none.
    private static float _defaultTimeout = 30_000;
    private static readonly int[] _defaultIntervals = { 100, 250, 500, 1000 };

    private readonly Func<Task> _callback;
    private readonly ExpectMetaInfo _info;

    internal FunctionAssertions(Func<Task> callback, string? message = null)
    {
        _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        _info = new() { Message = message, IsNot = false };
    }

    // .NET: a callback that is not async.
    internal FunctionAssertions(Action callback, string? message = null)
        : this(
            callback == null
                ? throw new ArgumentNullException(nameof(callback))
                : () =>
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
    internal static Func<Func<Task>, Task> AttemptRunner { get; set; } = callback => callback();

    internal static void SetDefaultTimeout(float timeout) => _defaultTimeout = timeout;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToPassAsync(FunctionAssertionsToPassOptions? options = default) => AssertionsBase.CallMatcherAsStepAsync("ToPassAsync", _info, async @this =>
    {
        // .NET: the retries never run on the dispatcher thread, also when a handler starts them
        // in its synchronous part. See docs/threading.md.
        await Dispatcher.ExitToThreadPool();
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
