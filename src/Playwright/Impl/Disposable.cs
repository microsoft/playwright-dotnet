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
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/disposable.ts.
// .NET: the Disposable interface of upstream is IAsyncDisposable, and dispose() is DisposeAsync().

internal class DisposableObject : ChannelOwner<channels.DisposableChannel, channels.DisposableInitializer>, IAsyncDisposable
{
    internal static DisposableObject From(channels.DisposableChannel channel)
    {
        return (DisposableObject)channel._object!;
    }

    internal DisposableObject(ChannelOwner parent, string type, string guid, channels.DisposableInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _channel.DisposeAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            if (Errors.IsTargetClosedError(e))
            {
                return;
            }
            throw;
        }
    }
}

internal class DisposableStub : IAsyncDisposable
{
    private Func<Task>? _dispose;

    internal DisposableStub(Func<Task> dispose)
    {
        _dispose = dispose;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        // .NET: any thread calls this method, so the check and the reset are one step.
        var dispose = Interlocked.Exchange(ref _dispose, null);
        if (dispose == null)
        {
            return;
        }
        try
        {
            await dispose().ConfigureAwait(false);
        }
        catch (Exception e)
        {
            if (Errors.IsTargetClosedError(e))
            {
                return;
            }
            throw;
        }
    }
}

internal static class Disposables
{
    internal static async Task DisposeAllAsync(List<IAsyncDisposable> disposables)
    {
        var copy = disposables.ToArray();
        disposables.Clear();
        await Task.WhenAll(copy.Select(d => d.DisposeAsync().AsTask())).ConfigureAwait(false);
    }
}
