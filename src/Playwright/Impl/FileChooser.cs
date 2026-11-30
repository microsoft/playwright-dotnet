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
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/fileChooser.ts.</summary>
internal class FileChooser : IFileChooser
{
    private readonly Page _page;
    private readonly ElementHandle _elementHandle;
    private readonly bool _isMultiple;

    internal FileChooser(Page page, ElementHandle elementHandle, bool isMultiple)
    {
        _page = page;
        _elementHandle = elementHandle;
        _isMultiple = isMultiple;
    }

    public IElementHandle Element => _elementHandle;

    public bool IsMultiple => _isMultiple;

    public IPage Page => _page;

    // .NET: "files" is a union upstream, so there are four overloads.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetFilesAsync(string files, FileChooserSetFilesOptions? options = default)
    {
        await _elementHandle.SetInputFilesAsync(files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetFilesAsync(IEnumerable<string> files, FileChooserSetFilesOptions? options = default)
    {
        await _elementHandle.SetInputFilesAsync(files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetFilesAsync(FilePayload files, FileChooserSetFilesOptions? options = default)
    {
        await _elementHandle.SetInputFilesAsync(files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetFilesAsync(IEnumerable<FilePayload> files, FileChooserSetFilesOptions? options = default)
    {
        await _elementHandle.SetInputFilesAsync(files, SetInputFilesOptions(options)).ConfigureAwait(false);
    }

    // .NET: the options of setInputFiles() are a class of their own.
    private static ElementHandleSetInputFilesOptions SetInputFilesOptions(FileChooserSetFilesOptions? options)
    {
        return new()
        {
#pragma warning disable CS0612, CS0618
            NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            Timeout = options?.Timeout,
        };
    }
}
