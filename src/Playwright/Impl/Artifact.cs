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
