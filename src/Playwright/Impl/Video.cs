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

/// <summary>Port of packages/playwright-core/src/client/video.ts.</summary>
internal class Video : IVideo
{
    private readonly Artifact? _artifact;
    private readonly bool _isRemote;

    internal Video(Connection connection, Artifact? artifact)
    {
        _isRemote = connection.IsRemote();
        _artifact = artifact;
    }

    // .NET: the method awaits nothing, so it is not async and an error is a failed task.
    public Task<string> PathAsync()
    {
        if (_isRemote)
        {
            return Task.FromException<string>(new PlaywrightException("Path is not available when connecting remotely. Use SaveAsAsync() to save a local copy."));
        }
        if (_artifact == null)
        {
            return Task.FromException<string>(new PlaywrightException("Video recording has not been started."));
        }
        return Task.FromResult(_artifact._initializer.AbsolutePath);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SaveAsAsync(string path)
    {
        if (_artifact == null)
        {
            throw new PlaywrightException("Video recording has not been started.");
        }
        await _artifact.SaveAsAsync(path).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DeleteAsync()
    {
        if (_artifact != null)
        {
            await _artifact.DeleteAsync().ConfigureAwait(false);
        }
    }
}
