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

using System.IO;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/artifact.ts.</summary>
internal class Artifact : ChannelOwner<channels.ArtifactChannel, channels.ArtifactInitializer>
{
    internal static Artifact From(channels.ArtifactChannel channel)
    {
        return (Artifact)channel._object!;
    }

    internal Artifact(ChannelOwner parent, string type, string guid, channels.ArtifactInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    internal async Task<string> PathAfterFinishedAsync()
    {
        if (_connection.IsRemote())
        {
            throw new PlaywrightException("Path is not available when connecting remotely. Use SaveAsAsync() to save a local copy.");
        }
        return (await _channel.PathAfterFinishedAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    internal Task SaveAsAsync(string path) => RunOnDispatcherAsync(async () =>
    {
        if (!_connection.IsRemote())
        {
            await _channel.SaveAsAsync(new() { Path = path }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            return;
        }

        var result = await _channel.SaveAsStreamAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        var stream = Stream.From(result.Stream);
        await FileUtils.MkdirIfNeededAsync(path).ConfigureAwait(false);
        // .NET: "pipe()" with its 'finish' and 'error' events is a copy that completes or fails.
        using (var readable = stream.StreamImpl())
        using (var file = File.Create(path))
        {
            await readable.CopyToAsync(file).ConfigureAwait(false);
        }
        await _connection.Dispatcher.SwitchTo();
    });

    internal async Task<string?> FailureAsync()
    {
        string? error = (await _channel.FailureAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Error;
        return string.IsNullOrEmpty(error) ? null : error;
    }

    internal async Task<System.IO.Stream> CreateReadStreamAsync()
    {
        var result = await _channel.StreamAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        var stream = Stream.From(result.Stream);
        return stream.StreamImpl();
    }

    internal Task<byte[]> ReadIntoBufferAsync() => RunOnDispatcherAsync(async () =>
    {
        var stream = await CreateReadStreamAsync().ConfigureAwait(false);
        // .NET: the 'data', 'end' and 'error' events of the stream are a copy that completes or
        // fails. Nothing destroys a System.IO.Stream at its end, so it is disposed here.
        using (stream)
        using (var chunks = new MemoryStream())
        {
            await stream.CopyToAsync(chunks).ConfigureAwait(false);
            return chunks.ToArray();
        }
    });

    internal async Task CancelAsync()
    {
        await _channel.CancelAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    internal async Task DeleteAsync()
    {
        await _channel.DeleteAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }
}
