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
