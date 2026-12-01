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
