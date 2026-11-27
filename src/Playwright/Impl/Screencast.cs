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

/// <summary>Port of packages/playwright-core/src/client/screencast.ts.</summary>
internal class Screencast : IScreencast
{
    private readonly Page _page;
    private bool _started;
    private string? _savePath;
    private Func<ScreencastFrame, Task>? _onFrame;
    private Artifact? _artifact;

    internal Screencast(Page page)
    {
        _page = page;
        _page._channel.ScreencastFrame += @event => _ = OnScreencastFrameAsync(@event);
    }

    // .NET: the listener of 'screencastFrame', an async function that nobody awaits upstream.
    private async Task OnScreencastFrameAsync(channels.PageScreencastFrameEvent @event)
    {
        try
        {
            if (_onFrame != null)
            {
                await _onFrame(new() { Data = @event.Data, Timestamp = (float)@event.Timestamp, ViewportWidth = @event.ViewportWidth, ViewportHeight = @event.ViewportHeight }).ConfigureAwait(false);
            }
        }
        finally
        {
            // .NET: the callback is user code, it ends on any thread.
            await _page._connection.Dispatcher.SwitchTo();
            try
            {
                await _page._channel.ScreencastFrameAckAsync(new() { FrameId = @event.FrameId }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }
    }

    private Task<TResult> WrapApiCallAsync<TResult>(Func<Task<TResult>> func, ApiCallOptions? options = null)
    {
        return _page.WrapApiCallAsync<TResult>(func, options);
    }

    private Task WrapApiCallAsync(Func<Task> func, ApiCallOptions? options = null)
    {
        return _page.WrapApiCallAsync(func, options);
    }

    // .NET: the body touches state, so it is wrapped, see docs/threading.md.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> StartAsync(ScreencastStartOptions? options = default) => _page.RunOnDispatcherAsync<IAsyncDisposable>(async () =>
    {
        if (_started)
        {
            throw new PlaywrightException("Screencast is already started");
        }
        _started = true;
        if (options?.OnFrame != null)
        {
            _onFrame = options.OnFrame;
        }
        var result = await _page._channel.ScreencastStartAsync(
            new()
            {
                Size = options?.Size != null ? new channels.PageScreencastStartParamsSize { Width = options.Size.Width, Height = options.Size.Height } : null,
                Quality = options?.Quality,
                Fps = options?.Fps,
                SendFrames = options?.OnFrame != null,
                Record = !string.IsNullOrEmpty(options?.Path),
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
        if (result.Artifact != null)
        {
            _artifact = Artifact.From(result.Artifact);
            _savePath = options?.Path;
        }
        return new DisposableStub(() => StopAsync());
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task StopAsync() => WrapApiCallAsync(async () =>
    {
        _started = false;
        _onFrame = null;
        await _page._channel.ScreencastStopAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(_savePath))
        {
            if (_artifact != null)
            {
                await _artifact.SaveAsAsync(_savePath!).ConfigureAwait(false);
                // .NET: saving a file ends on any thread.
                await _page._connection.Dispatcher.SwitchTo();
            }
        }
        _artifact = null;
        _savePath = null;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IAsyncDisposable> ShowActionsAsync(ScreencastShowActionsOptions? options = default)
    {
        await _page._channel.ScreencastShowActionsAsync(
            new()
            {
                Duration = options?.Duration.ToDouble(),
                Position = options?.Position.ToValueString(),
#pragma warning disable CS0612, CS0618
                FontSize = options?.FontSize,
#pragma warning restore CS0612, CS0618
                Cursor = options?.Cursor.ToValueString(),
                Style = options?.Style != null ? new channels.ShowActionsOptionsStyle { Point = options.Style.Point, Highlight = options.Style.Highlight, Title = options.Style.Title } : null,
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return new DisposableStub(() => _page._channel.ScreencastHideActionsAsync(new(), TimeoutSettings.NoTimeout));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HideActionsAsync()
    {
        await _page._channel.ScreencastHideActionsAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IAsyncDisposable> ShowOverlayAsync(string html, ScreencastShowOverlayOptions? options = default)
    {
        string id = (await _page._channel.ScreencastShowOverlayAsync(new() { Html = html, Duration = options?.Duration.ToDouble() }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Id;
        return new DisposableStub(() => _page._channel.ScreencastRemoveOverlayAsync(new() { Id = id }, TimeoutSettings.NoTimeout));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ShowChapterAsync(string title, ScreencastShowChapterOptions? options = default)
    {
        await _page._channel.ScreencastChapterAsync(new() { Title = title, Description = options?.Description, Duration = options?.Duration.ToDouble() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ShowOverlaysAsync()
    {
        await _page._channel.ScreencastSetOverlayVisibleAsync(new() { Visible = true }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HideOverlaysAsync()
    {
        await _page._channel.ScreencastSetOverlayVisibleAsync(new() { Visible = false }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }
}
