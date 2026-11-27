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
