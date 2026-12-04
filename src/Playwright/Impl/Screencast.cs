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

    private Task WrapApiCallAsync(Func<Task> func, ApiCallOptions? options = null)
    {
        return _page.WrapApiCallAsync(func, options);
    }

    // .NET: the body touches state, so it runs on the dispatcher thread, see docs/threading.md.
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
        channels.PageScreencastStartResult result;
        try
        {
            result = await _page._channel.ScreencastStartAsync(
                new()
                {
                    Size = options?.Size != null ? new channels.PageScreencastStartParamsSize { Width = options.Size.Width, Height = options.Size.Height } : null,
                    Quality = options?.Quality,
                    Fps = options?.Fps,
                    SendFrames = options?.OnFrame != null,
                    Record = !string.IsNullOrEmpty(options?.Path),
                    Format = options?.Path?.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) == true ? "mp4" : null,
                },
                TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        catch
        {
            _started = false;
            _onFrame = null;
            throw;
        }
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
