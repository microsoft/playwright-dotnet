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
