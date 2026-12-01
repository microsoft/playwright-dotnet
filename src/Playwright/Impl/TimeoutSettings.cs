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

using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/timeoutSettings.ts.</summary>
// .NET: TimeoutInput is "float? timeout", the Timeout property of an options class. There
// is no signal: .NET has no cancellation.
internal class TimeoutSettings
{
    // Sentinel for internal calls that intentionally opt out of a deadline.
    internal static readonly channels.TimeoutOptions NoTimeout = new() { Signal = null, Timeout = 0 };

    private readonly TimeoutSettings? _parent;
    // .NET: SetDefaultTimeout() runs on the thread of the caller, and a "double?" is not
    // written in one step. So the two values are boxed.
    private volatile object? _defaultTimeout;
    private volatile object? _defaultNavigationTimeout;

    internal TimeoutSettings(TimeoutSettings? parent = null)
    {
        _parent = parent;
    }

    internal void SetDefaultTimeout(float? timeout)
    {
        _defaultTimeout = timeout.ToDouble();
    }

    internal void SetDefaultNavigationTimeout(float? timeout)
    {
        _defaultNavigationTimeout = timeout.ToDouble();
    }

    internal double? DefaultNavigationTimeout()
    {
        return (double?)_defaultNavigationTimeout;
    }

    internal double? DefaultTimeout()
    {
        return (double?)_defaultTimeout;
    }

    internal channels.TimeoutOptions NavigationTimeout(float? timeout)
    {
        return new() { Signal = null, Timeout = NavigationTimeoutInternal(timeout.ToDouble()) };
    }

    internal channels.TimeoutOptions Timeout(float? timeout)
    {
        return new() { Signal = null, Timeout = TimeoutInternal(timeout.ToDouble()) };
    }

    internal channels.TimeoutOptions LaunchTimeout(float? timeout)
    {
        return new() { Signal = null, Timeout = LaunchTimeoutInternal(timeout.ToDouble()) };
    }

    private double NavigationTimeoutInternal(double? timeout)
    {
        if (timeout != null)
        {
            return timeout.Value;
        }
        if (DefaultNavigationTimeout() is double defaultNavigationTimeout)
        {
            return defaultNavigationTimeout;
        }
        if (DebugUtils.DebugMode() == "inspector")
        {
            return 0;
        }
        if (DefaultTimeout() is double defaultTimeout)
        {
            return defaultTimeout;
        }
        if (_parent != null)
        {
            return _parent.NavigationTimeoutInternal(timeout);
        }
        return Time.DefaultPlaywrightTimeout;
    }

    private double TimeoutInternal(double? timeout)
    {
        if (timeout != null)
        {
            return timeout.Value;
        }
        if (DebugUtils.DebugMode() == "inspector")
        {
            return 0;
        }
        if (DefaultTimeout() is double defaultTimeout)
        {
            return defaultTimeout;
        }
        if (_parent != null)
        {
            return _parent.TimeoutInternal(timeout);
        }
        return Time.DefaultPlaywrightTimeout;
    }

    private double LaunchTimeoutInternal(double? timeout)
    {
        if (timeout != null)
        {
            return timeout.Value;
        }
        if (DebugUtils.DebugMode() == "inspector")
        {
            return 0;
        }
        if (_parent != null)
        {
            return _parent.LaunchTimeoutInternal(timeout);
        }
        return Time.DefaultPlaywrightLaunchTimeout;
    }
}
