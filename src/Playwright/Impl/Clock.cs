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
