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
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/debugger.ts.</summary>
// .NET: the PausedDetails of upstream is the DebuggerPausedDetails of the API, without "stack".
internal class Debugger : ChannelOwner<channels.DebuggerChannel, channels.DebuggerInitializer>, IDebugger
{
    private DebuggerPausedDetails? _pausedDetails;

    internal static Debugger From(channels.DebuggerChannel channel)
    {
        return (Debugger)channel._object!;
    }

    internal Debugger(ChannelOwner parent, string type, string guid, channels.DebuggerInitializer initializer) : base(parent, type, guid, initializer)
    {
        _channel.PausedStateChanged += e =>
        {
            var pausedDetails = e.PausedDetails;
            _pausedDetails = pausedDetails != null ? new DebuggerPausedDetails { Location = new() { File = pausedDetails.Location.File, Line = pausedDetails.Location.Line, Column = pausedDetails.Location.Column }, Title = pausedDetails.Title } : null;
            PausedStateChanged?.Invoke(this, EventArgs.Empty);
        };
        // .NET: no 'apiCallsUpdated', the API has no event for it.
    }

    public event EventHandler? PausedStateChanged;

    // .NET: no _enable(), only the dashboard of upstream calls it.

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task RequestPauseAsync()
    {
        await _channel.RequestPauseAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ResumeAsync()
    {
        await _channel.ResumeAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task NextAsync()
    {
        await _channel.NextAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task RunToAsync(Location location)
    {
        await _channel.RunToAsync(new() { Location = new() { File = location.File, Line = location.Line, Column = location.Column } }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    public DebuggerPausedDetails? PausedDetails => _pausedDetails;
}
