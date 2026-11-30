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
using System.Threading.Tasks;
using Microsoft.Playwright.Helpers;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/isomorphic/manualPromise.ts.</summary>
// .NET: a promise is a TaskCompletionSource that the dispatcher completes after the current
// item, which is the microtask of JavaScript. So a ManualPromise needs the dispatcher of its
// connection. "await promise" is "await promise.Task".
internal class ManualPromise<T>
{
    private readonly Dispatcher _dispatcher;
    private readonly TaskCompletionSource<T> _source = new();
    private bool _isDone;

    internal ManualPromise(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        // A promise that is rejected and that nobody awaits is not an error here.
        _source.Task.IgnoreException();
    }

    internal Task<T> Task => _source.Task;

    internal bool IsDone()
    {
        return _isDone;
    }

    internal void Resolve(T t)
    {
        _isDone = true;
        _dispatcher.Complete(_source, t);
    }

    internal void Reject(Exception e)
    {
        _isDone = true;
        _dispatcher.Fail(_source, e);
    }
}

internal class LongStandingScope
{
    private readonly Dispatcher _dispatcher;
    private Exception? _terminateError;
    private Exception? _closeError;
    private readonly List<ManualPromise<Exception>> _terminatePromises = new();
    private bool _isClosed;

    internal LongStandingScope(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    internal void Reject(Exception error)
    {
        _isClosed = true;
        _terminateError = error;
        foreach (var p in _terminatePromises.ToArray())
        {
            p.Resolve(error);
        }
    }

    internal void Close(Exception error)
    {
        _isClosed = true;
        _closeError = error;
        foreach (var p in _terminatePromises.ToArray())
        {
            p.Resolve(CloneError(error));
        }
    }

    internal bool IsClosed()
    {
        return _isClosed;
    }

    internal static async Task<T> RaceMultipleAsync<T>(IEnumerable<LongStandingScope> scopes, Task<T> promise)
    {
        // .NET: Promise.race() settles as its first promise does, Task.WhenAny() gives that task.
        var races = scopes.Select(s => s.RaceAsync(promise)).ToList();
        foreach (var race in races)
        {
            race.IgnoreException();
        }
        return await (await System.Threading.Tasks.Task.WhenAny(races).ConfigureAwait(false)).ConfigureAwait(false);
    }

    internal async Task<T> RaceAsync<T>(Task<T> promise)
    {
        return (await RaceInnerAsync(new Task[] { promise }, false, default(T)).ConfigureAwait(false))!;
    }

    // .NET: race(promises) of upstream, for tasks without a value.
    internal async Task RaceAsync(params Task[] promises)
    {
        await RaceInnerAsync<object?>(promises, false, null).ConfigureAwait(false);
    }

    internal async Task<T?> SafeRaceAsync<T>(Task<T> promise, T? defaultValue = default)
    {
        return await RaceInnerAsync(new Task[] { promise }, true, defaultValue).ConfigureAwait(false);
    }

    private async Task<T?> RaceInnerAsync<T>(Task[] promises, bool safe, T? defaultValue)
    {
        var terminatePromise = new ManualPromise<Exception>(_dispatcher);
        // .NET: upstream captures the stack of the caller here, for cloneError(). An exception
        // gets its stack where it is thrown.
        if (_terminateError != null)
        {
            terminatePromise.Resolve(_terminateError);
        }
        if (_closeError != null)
        {
            terminatePromise.Resolve(CloneError(_closeError));
        }
        // .NET: a call on a closed connection fails before it is awaited, where upstream it is
        // rejected later than the scope that is closed already. So that scope wins the race.
        bool terminated = terminatePromise.IsDone();
        _terminatePromises.Add(terminatePromise);
        try
        {
            var all = new List<Task> { terminatePromise.Task };
            all.AddRange(promises);
            var first = await System.Threading.Tasks.Task.WhenAny(all).ConfigureAwait(false);
            // .NET: a task that something else than the dispatcher completed ends on another thread.
            await _dispatcher.SwitchTo();
            if (first == terminatePromise.Task || terminated)
            {
                foreach (var promise in promises)
                {
                    promise.IgnoreException();
                }
                if (safe)
                {
                    return defaultValue;
                }
                throw await terminatePromise.Task.ConfigureAwait(false);
            }
            await first.ConfigureAwait(false);
            return first is Task<T> withValue ? await withValue.ConfigureAwait(false) : default;
        }
        finally
        {
            _terminatePromises.Remove(terminatePromise);
        }
    }

    // .NET: upstream copies the name and the message into a new Error that has the stack of
    // the caller of race(). Here the copy has the class of the error and the error as its cause.
    private static Exception CloneError(Exception error)
    {
        if (error is TargetClosedException)
        {
            return new TargetClosedException(error.Message, error);
        }
        if (error is TimeoutException)
        {
            return new TimeoutException(error.Message, error);
        }
        return new PlaywrightException(error.Message, error);
    }
}
