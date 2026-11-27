/*
 * Copyright (c) Microsoft Corporation.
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

/// <summary>Port of packages/playwright-core/src/client/clock.ts.</summary>
// .NET: "time" is a string or a DateTime and "ticks" is a long or a string, with an overload
// for each. A time is never a number.
internal class Clock : IClock
{
    private readonly BrowserContext _browserContext;

    internal Clock(BrowserContext browserContext)
    {
        _browserContext = browserContext;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task InstallAsync(ClockInstallOptions? options = default)
    {
        // .NET: "options.time" is three properties. Time and TimeString are both the string.
        (double? TimeNumber, string? TimeString) time = default;
        if (options?.Time != null)
        {
            time = ParseTime(options.Time);
        }
        else if (options?.TimeString != null)
        {
            time = ParseTime(options.TimeString);
        }
        else if (options?.TimeDate != null)
        {
            time = ParseTime(options.TimeDate.Value);
        }
        await _browserContext._channel.ClockInstallAsync(new() { TimeNumber = time.TimeNumber, TimeString = time.TimeString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FastForwardAsync(long ticks)
    {
        var parsed = ParseTicks(ticks);
        await _browserContext._channel.ClockFastForwardAsync(new() { TicksNumber = parsed.TicksNumber, TicksString = parsed.TicksString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FastForwardAsync(string ticks)
    {
        var parsed = ParseTicks(ticks);
        await _browserContext._channel.ClockFastForwardAsync(new() { TicksNumber = parsed.TicksNumber, TicksString = parsed.TicksString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PauseAtAsync(DateTime time)
    {
        var parsed = ParseTime(time);
        await _browserContext._channel.ClockPauseAtAsync(new() { TimeNumber = parsed.TimeNumber, TimeString = parsed.TimeString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PauseAtAsync(string time)
    {
        var parsed = ParseTime(time);
        await _browserContext._channel.ClockPauseAtAsync(new() { TimeNumber = parsed.TimeNumber, TimeString = parsed.TimeString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ResumeAsync()
    {
        await _browserContext._channel.ClockResumeAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task RunForAsync(long ticks)
    {
        var parsed = ParseTicks(ticks);
        await _browserContext._channel.ClockRunForAsync(new() { TicksNumber = parsed.TicksNumber, TicksString = parsed.TicksString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task RunForAsync(string ticks)
    {
        var parsed = ParseTicks(ticks);
        await _browserContext._channel.ClockRunForAsync(new() { TicksNumber = parsed.TicksNumber, TicksString = parsed.TicksString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetFixedTimeAsync(string time)
    {
        var parsed = ParseTime(time);
        await _browserContext._channel.ClockSetFixedTimeAsync(new() { TimeNumber = parsed.TimeNumber, TimeString = parsed.TimeString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetFixedTimeAsync(DateTime time)
    {
        var parsed = ParseTime(time);
        await _browserContext._channel.ClockSetFixedTimeAsync(new() { TimeNumber = parsed.TimeNumber, TimeString = parsed.TimeString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetSystemTimeAsync(string time)
    {
        var parsed = ParseTime(time);
        await _browserContext._channel.ClockSetSystemTimeAsync(new() { TimeNumber = parsed.TimeNumber, TimeString = parsed.TimeString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetSystemTimeAsync(DateTime time)
    {
        var parsed = ParseTime(time);
        await _browserContext._channel.ClockSetSystemTimeAsync(new() { TimeNumber = parsed.TimeNumber, TimeString = parsed.TimeString }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    private static (double? TimeNumber, string? TimeString) ParseTime(string time)
    {
        return (null, time);
    }

    private static (double? TimeNumber, string? TimeString) ParseTime(DateTime time)
    {
        // .NET: a DateTime is never an invalid date. "time.getTime()" is the milliseconds since
        // 1970 in UTC, and a DateTime that is not UTC is a local time.
        return (new DateTimeOffset(time.ToUniversalTime()).ToUnixTimeMilliseconds(), null);
    }

    private static (double? TicksNumber, string? TicksString) ParseTicks(long ticks)
    {
        return (ticks, null);
    }

    private static (double? TicksNumber, string? TicksString) ParseTicks(string ticks)
    {
        return (null, ticks);
    }
}
