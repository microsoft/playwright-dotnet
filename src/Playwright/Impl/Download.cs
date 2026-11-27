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

using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/download.ts.</summary>
internal class Download : IDownload
{
    private readonly Page _page;
    private readonly string _url;
    private readonly string _suggestedFilename;
    private readonly Artifact _artifact;

    internal Download(Page page, string url, string suggestedFilename, Artifact artifact)
    {
        _page = page;
        _url = url;
        _suggestedFilename = suggestedFilename;
        _artifact = artifact;
    }

    public IPage Page => _page;

    public string Url => _url;

    public string SuggestedFilename => _suggestedFilename;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> PathAsync()
    {
        return await _artifact.PathAfterFinishedAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SaveAsAsync(string path)
    {
        await _artifact.SaveAsAsync(path).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> FailureAsync()
    {
        return await _artifact.FailureAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<System.IO.Stream> CreateReadStreamAsync()
    {
        return await _artifact.CreateReadStreamAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task CancelAsync()
    {
        await _artifact.CancelAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DeleteAsync()
    {
        await _artifact.DeleteAsync().ConfigureAwait(false);
    }
}
