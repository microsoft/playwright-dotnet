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

using System.Collections.Generic;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/localUtils.ts.</summary>
internal class LocalUtils : ChannelOwner<channels.LocalUtilsChannel, channels.LocalUtilsInitializer>
{
    // .NET: a device descriptor is the BrowserNewContextOptions that IPlaywright.Devices hands
    // out, so there is no DeviceDescriptor type. "defaultBrowserType" has no place in it.
    internal Dictionary<string, BrowserNewContextOptions> Devices { get; }

    internal LocalUtils(ChannelOwner parent, string type, string guid, channels.LocalUtilsInitializer initializer) : base(parent, type, guid, initializer)
    {
        Devices = new();
        foreach (var deviceDescriptor in initializer.DeviceDescriptors)
        {
            var descriptor = deviceDescriptor.Descriptor;
            Devices[deviceDescriptor.Name] = new()
            {
                UserAgent = descriptor.UserAgent,
                ViewportSize = new() { Width = descriptor.Viewport.Width, Height = descriptor.Viewport.Height },
                ScreenSize = descriptor.Screen != null ? new ScreenSize { Width = descriptor.Screen.Width, Height = descriptor.Screen.Height } : null,
                DeviceScaleFactor = (float)descriptor.DeviceScaleFactor,
                IsMobile = descriptor.IsMobile,
                HasTouch = descriptor.HasTouch,
            };
        }
    }

    internal async Task ZipAsync(channels.LocalUtilsZipParams @params)
    {
        await _channel.ZipAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task<channels.LocalUtilsHarOpenResult> HarOpenAsync(channels.LocalUtilsHarOpenParams @params)
    {
        return await _channel.HarOpenAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task<channels.LocalUtilsHarLookupResult> HarLookupAsync(channels.LocalUtilsHarLookupParams @params)
    {
        return await _channel.HarLookupAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task HarCloseAsync(channels.LocalUtilsHarCloseParams @params)
    {
        await _channel.HarCloseAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task HarUnzipAsync(channels.LocalUtilsHarUnzipParams @params)
    {
        await _channel.HarUnzipAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task<channels.LocalUtilsTracingStartedResult> TracingStartedAsync(channels.LocalUtilsTracingStartedParams @params)
    {
        return await _channel.TracingStartedAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task TraceDiscardedAsync(channels.LocalUtilsTraceDiscardedParams @params)
    {
        await _channel.TraceDiscardedAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task AddStackToTracingNoReplyAsync(channels.LocalUtilsAddStackToTracingNoReplyParams @params)
    {
        await _channel.AddStackToTracingNoReplyAsync(@params, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }
}
