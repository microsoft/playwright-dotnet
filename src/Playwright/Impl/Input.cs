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

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/input.ts.

internal class Keyboard : IKeyboard
{
    private readonly Page _page;

    internal Keyboard(Page page)
    {
        _page = page;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DownAsync(string key)
    {
        await _page._channel.KeyboardDownAsync(new() { Key = key }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task UpAsync(string key)
    {
        await _page._channel.KeyboardUpAsync(new() { Key = key }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task InsertTextAsync(string text)
    {
        await _page._channel.KeyboardInsertTextAsync(new() { Text = text }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TypeAsync(string text, KeyboardTypeOptions? options = default)
    {
        await _page._channel.KeyboardTypeAsync(new() { Text = text, Delay = options?.Delay.ToDouble() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PressAsync(string key, KeyboardPressOptions? options = default)
    {
        await _page._channel.KeyboardPressAsync(new() { Key = key, Delay = options?.Delay.ToDouble() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }
}

internal class Mouse : IMouse
{
    private readonly Page _page;

    internal Mouse(Page page)
    {
        _page = page;
    }

    private Task WrapApiCallAsync(Func<Task> func, ApiCallOptions? options = null)
    {
        return _page.WrapApiCallAsync(func, options);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task MoveAsync(float x, float y, MouseMoveOptions? options = default)
    {
        await _page._channel.MouseMoveAsync(new() { X = x.ToDouble(), Y = y.ToDouble(), Steps = options?.Steps }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DownAsync(MouseDownOptions? options = default)
    {
        await _page._channel.MouseDownAsync(new() { Button = options?.Button.ToValueString(), ClickCount = options?.ClickCount }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task UpAsync(MouseUpOptions? options = default)
    {
        await _page._channel.MouseUpAsync(new() { Button = options?.Button.ToValueString(), ClickCount = options?.ClickCount }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClickAsync(float x, float y, MouseClickOptions? options = default)
    {
        await _page._channel.MouseClickAsync(new() { X = x.ToDouble(), Y = y.ToDouble(), Delay = options?.Delay.ToDouble(), Button = options?.Button.ToValueString(), ClickCount = options?.ClickCount }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task DblClickAsync(float x, float y, MouseDblClickOptions? options = default)
        => WrapApiCallAsync(
            async () =>
            {
                await ClickAsync(x, y, new() { Button = options?.Button, Delay = options?.Delay, ClickCount = 2 }).ConfigureAwait(false);
            },
            new() { Title = "Double click" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WheelAsync(float deltaX, float deltaY)
    {
        await _page._channel.MouseWheelAsync(new() { DeltaX = deltaX.ToDouble(), DeltaY = deltaY.ToDouble() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }
}

internal class Touchscreen : ITouchscreen
{
    private readonly Page _page;

    internal Touchscreen(Page page)
    {
        _page = page;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TapAsync(float x, float y)
    {
        await _page._channel.TouchscreenTapAsync(new() { X = x.ToDouble(), Y = y.ToDouble() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }
}
