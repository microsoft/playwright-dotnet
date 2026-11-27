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
        return new() { Signal = null, Timeout = NavigationTimeoutInner(timeout.ToDouble()) };
    }

    internal channels.TimeoutOptions Timeout(float? timeout)
    {
        return new() { Signal = null, Timeout = TimeoutInner(timeout.ToDouble()) };
    }

    internal channels.TimeoutOptions LaunchTimeout(float? timeout)
    {
        return new() { Signal = null, Timeout = LaunchTimeoutInner(timeout.ToDouble()) };
    }

    private double NavigationTimeoutInner(double? timeout)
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
            return _parent.NavigationTimeoutInner(timeout);
        }
        return Time.DefaultPlaywrightTimeout;
    }

    private double TimeoutInner(double? timeout)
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
            return _parent.TimeoutInner(timeout);
        }
        return Time.DefaultPlaywrightTimeout;
    }

    private double LaunchTimeoutInner(double? timeout)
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
            return _parent.LaunchTimeoutInner(timeout);
        }
        return Time.DefaultPlaywrightLaunchTimeout;
    }
}
