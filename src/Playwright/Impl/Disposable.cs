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
