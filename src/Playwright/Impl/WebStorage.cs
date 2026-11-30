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
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/webStorage.ts.</summary>
internal class WebStorage : IWebStorage
{
    private readonly Page _page;
    // 'local' | 'session'
    private readonly string _kind;

    internal WebStorage(Page page, string kind)
    {
        _page = page;
        _kind = kind;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<WebStorageItem>> ItemsAsync()
    {
        var result = await _page._channel.WebStorageItemsAsync(new() { Kind = _kind }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Items.Select(item => new WebStorageItem { Name = item.Name, Value = item.Value }).ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> GetItemAsync(string name)
    {
        var result = await _page._channel.WebStorageGetItemAsync(new() { Kind = _kind, Name = name }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetItemAsync(string name, string value)
    {
        await _page._channel.WebStorageSetItemAsync(new() { Kind = _kind, Name = name, Value = value }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task RemoveItemAsync(string name)
    {
        await _page._channel.WebStorageRemoveItemAsync(new() { Kind = _kind, Name = name }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClearAsync()
    {
        await _page._channel.WebStorageClearAsync(new() { Kind = _kind }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }
}
