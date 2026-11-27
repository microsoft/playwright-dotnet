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
