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
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright.Protocol;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/waiter.ts.</summary>
internal class Waiter
{
    private readonly List<Action> _dispose;
    private readonly List<Task> _failures = new();
    private Exception? _immediateError;
    private readonly List<string> _logs = new();
    private readonly ChannelOwner _channelOwner;
    private readonly string _waitId;
    private string? _error;
    private Task? _actionTask;
    // .NET: no _savedZone. The zone without 'apiZone' is the empty AsyncLocal, see WaitForEvent().

    internal Waiter(ChannelOwner channelOwner, string @event)
    {
        _waitId = Crypto.CreateGuid();
        _channelOwner = channelOwner;

        string title = $"Wait for event \"{@event}\"";
        SendWaitInfo(new() { WaitId = _waitId, Phase = "before", Event = @event }, new() { Title = title });
        _dispose = new()
        {
            () => SendWaitInfo(new() { WaitId = _waitId, Phase = "after", Error = _error }, new() { Internal = true }),
        };
    }

    internal static Waiter CreateForEvent(ChannelOwner channelOwner, string @event)
    {
        return new Waiter(channelOwner, @event);
    }

    private void SendWaitInfo(channels.WaitInfo info, ApiCallOptions options)
    {
        // Fire-and-forget: server intentionally never replies, and we never throw to the caller.
        var owner = _channelOwner;
        owner.WrapApiCallAsync(
            apiZone =>
            {
                // .NET: upstream sends the object as it is. Here the params of a message are a
                // dictionary, which the validator of WaitInfo makes.
                object? @params = ValidatorPrimitives.CreateWaitInfoValidator()(info, string.Empty, owner.ValidatorToWireContext());
                if (apiZone.Internal == true || apiZone.Reported)
                {
                    owner._connection.SendMessageToServerAsync(owner, "__waitInfo__", @params, new() { Internal = true, Timeout = 0 }).IgnoreException();
                    return Task.CompletedTask;
                }
                apiZone.Reported = true;
                // An outer `_wrapApiCall` may have set its own title (e.g. "Wait for navigation");
                // fall back to ours only when the outer zone left it blank. The title is read both by
                // `onApiCallBegin` (drives the test runner step title) and by `sendMessageToServer`
                // (drives the trace viewer action title), so set it on the zone itself.
                if (string.IsNullOrEmpty(apiZone.Title))
                {
                    apiZone.Title = options.Title;
                }
                owner._instrumentation.OnApiCallBegin(apiZone, new() { Type = owner._type, Method = "__waitInfo__", Params = info });
                owner._connection.SendMessageToServerAsync(owner, "__waitInfo__", @params, new(apiZone) { Timeout = 0 }).IgnoreException();
                return Task.CompletedTask;
            },
            options).IgnoreException();
    }

    // .NET: "action" is the action of RunAndWaitForXxxAsync(action, options), see WaitForPromiseAsync().
    internal async Task<T> WaitForEventAsync<T>(object emitter, PlaywrightEvent<T> @event, Func<T, bool>? predicate = null, Func<Task>? action = null)
    {
        var (promise, dispose) = WaitForEvent(emitter, @event, predicate);
        return await WaitForPromiseAsync(promise, dispose, action).ConfigureAwait(false);
    }

    internal void RejectOnEvent<T>(object emitter, PlaywrightEvent<T> @event, Func<Exception> error, Func<T, bool>? predicate = null)
    {
        var (promise, dispose) = WaitForEvent(emitter, @event, predicate);
        async Task ThenAsync()
        {
            await promise.ConfigureAwait(false);
            throw error();
        }
        RejectOn(ThenAsync(), dispose);
    }

    internal void RejectOnEvent<T>(object emitter, PlaywrightEvent<T> @event, Exception error, Func<T, bool>? predicate = null)
        => RejectOnEvent(emitter, @event, () => error, predicate);

    internal void RejectOnTimeout(channels.TimeoutOptions options, string timeoutMessage)
    {
        // .NET: no signal, .NET has no cancellation.
        double timeout = options.Timeout;
        if (timeout != 0)
        {
            var (promise, dispose) = WaitForTimeout(timeout);
            async Task ThenAsync()
            {
                await promise.ConfigureAwait(false);
                throw new TimeoutException(timeoutMessage);
            }
            RejectOn(ThenAsync(), dispose);
        }
    }

    internal void RejectImmediately(Exception error)
    {
        _immediateError = error;
    }

    internal void ThrowIfImmediatelyRejected()
    {
        if (_immediateError != null)
        {
            throw _immediateError;
        }
    }

    internal void Dispose()
    {
        foreach (var dispose in _dispose)
        {
            dispose();
        }
    }

    // .NET: "action" is the action of RunAndWaitForXxxAsync(action, options), which upstream
    // does not have. It starts when the waiter listens, and runs on the thread pool, outside
    // of the API zone. This wait and every later one of the waiter fail when the action fails.
    // The caller awaits WaitForActionAsync() when its waits are done.
    internal async Task<T> WaitForPromiseAsync<T>(Task<T> promise, Action? dispose = null, Func<Task>? action = null)
    {
        var dispatcher = _channelOwner._connection.Dispatcher;
        try
        {
            if (_immediateError != null)
            {
                throw _immediateError;
            }
            if (action != null)
            {
                var actionTask = RunActionAsync(action);
                actionTask.IgnoreException();
                _actionTask = actionTask;
                // The action races only when it fails.
                async Task ActionFailedAsync()
                {
                    await actionTask.ConfigureAwait(false);
                    await new TaskCompletionSource<bool>().Task.ConfigureAwait(false);
                }
                RejectOn(ActionFailedAsync());
            }
            var race = new List<Task> { promise };
            race.AddRange(_failures);
            var first = await Task.WhenAny(race).ConfigureAwait(false);
            // .NET: the timer and the action end on another thread.
            await dispatcher.SwitchTo();
            await first.ConfigureAwait(false);
            var result = await promise.ConfigureAwait(false);
            dispose?.Invoke();
            return result;
        }
        catch (Exception e)
        {
            await dispatcher.SwitchTo();
            promise.IgnoreException();
            dispose?.Invoke();
            _error = e.Message;
            Dispose();
            string logRecording = FormatLogRecording(_logs);
            // .NET: the message of an exception can not be changed, so the log goes into a new
            // exception. An exception of the action or of a predicate is thrown as it is.
            bool actionFailed = _actionTask is { IsFaulted: true } && ReferenceEquals(_actionTask.Exception!.InnerException, e);
            if (logRecording.Length == 0 || actionFailed || !(e is PlaywrightException or TimeoutException))
            {
                throw;
            }
            throw Errors.RewriteErrorMessage(e, e.Message + logRecording);
        }
    }

    // .NET: the call ends when its waits and the action are done. Once the waits are done, the
    // timeout does not end the action.
    internal async Task WaitForActionAsync()
    {
        if (_actionTask == null)
        {
            return;
        }
        var dispatcher = _channelOwner._connection.Dispatcher;
        try
        {
            await _actionTask.ConfigureAwait(false);
        }
        catch (Exception e)
        {
            await dispatcher.SwitchTo();
            _error = e.Message;
            Dispose();
            throw;
        }
        await dispatcher.SwitchTo();
    }

    // .NET: user code must not inherit the API zone of the wait: its calls are calls of their own.
    private Task RunActionAsync(Func<Task> action)
    {
        var apiZone = _channelOwner._connection.ApiZone;
        return Task.Run(() =>
        {
            apiZone.Value = null;
            return action();
        });
    }

    internal void Log(string s)
    {
        _logs.Add(s);
        SendWaitInfo(new() { WaitId = _waitId, Phase = "log", Message = s }, new() { Internal = true });
    }

    private void RejectOn(Task promise, Action? dispose = null)
    {
        // A failure that lost the race has nobody to see it.
        promise.IgnoreException();
        _failures.Add(promise);
        if (dispose != null)
        {
            _dispose.Add(dispose);
        }
    }

    // .NET: upstream takes an EventEmitter and the name of the event. Here the emitter is an
    // object with a C# event of that name, public or not, of the type EventHandler<T>.
    private (Task<T> Promise, Action Dispose) WaitForEvent<T>(object emitter, PlaywrightEvent<T> @event, Func<T, bool>? predicate)
    {
        var connection = _channelOwner._connection;
        var eventInfo = emitter.GetType().GetEvent(@event.Name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new PlaywrightException($"Event \"{@event.Name}\" is not found on {emitter.GetType().Name}");
        var addMethod = eventInfo.GetAddMethod(true)!;
        var removeMethod = eventInfo.GetRemoveMethod(true)!;
        var promise = new TaskCompletionSource<T>();
        EventHandler<T>? listener = null;
        void RemoveListener() => removeMethod.Invoke(emitter, new object?[] { listener });
        listener = (_, eventArg) =>
        {
            // .NET: "savedZone.run(...)", the zone without 'apiZone': an event that an API call
            // raises runs the predicate, which is user code, inside the zone of that call.
            var savedZone = connection.ApiZone.Value;
            connection.ApiZone.Value = null;
            try
            {
                if (predicate != null && !predicate(eventArg))
                {
                    return;
                }
                RemoveListener();
                connection.Dispatcher.Complete(promise, eventArg);
            }
            catch (Exception e)
            {
                RemoveListener();
                connection.Dispatcher.Fail(promise, e);
            }
            finally
            {
                connection.ApiZone.Value = savedZone;
            }
        };
        addMethod.Invoke(emitter, new object?[] { listener });
        return (promise.Task, RemoveListener);
    }

    private (Task Promise, Action Dispose) WaitForTimeout(double timeout)
    {
        // .NET: setTimeout() upstream. The timer fires on a thread pool thread, and the promise
        // resolves on the dispatcher thread, as every promise that library code awaits.
        var dispatcher = _channelOwner._connection.Dispatcher;
        var promise = new TaskCompletionSource<bool>();
        var timer = new Timer(_ => dispatcher.Complete(promise, true), null, (long)Math.Min(Math.Max(timeout, 0), TimeoutRunner.MaxTimeout), Timeout.Infinite);
        return (promise.Task, timer.Dispose);
    }

    private static string FormatLogRecording(List<string> log)
    {
        if (log.Count == 0)
        {
            return string.Empty;
        }
        const string Header = " logs ";
        const int HeaderLength = 60;
        int leftLength = (HeaderLength - Header.Length) / 2;
        int rightLength = HeaderLength - Header.Length - leftLength;
        return $"\n{new string('=', leftLength)}{Header}{new string('=', rightLength)}\n{string.Join("\n", log)}\n{new string('=', HeaderLength)}";
    }
}
