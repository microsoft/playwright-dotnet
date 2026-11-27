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

using System;
using System.Threading;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/writableStream.ts.
// .NET: the Writable of upstream is a System.IO.Stream that can be written, and only with WriteAsync().

internal class WritableStream : ChannelOwner<channels.WritableStreamChannel, channels.WritableStreamInitializer>
{
    internal static WritableStream From(channels.WritableStreamChannel stream)
    {
        return (WritableStream)stream._object!;
    }

    internal WritableStream(ChannelOwner parent, string type, string guid, channels.WritableStreamInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    internal WritableStreamImpl Stream()
    {
        return new WritableStreamImpl(_channel);
    }
}

internal class WritableStreamImpl : System.IO.Stream
{
    private readonly channels.WritableStreamChannel _channel;

    internal WritableStreamImpl(channels.WritableStreamChannel channel)
    {
        _channel = channel;
    }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    // .NET: "_write()". An error fails the task where upstream passes it to the callback.
    public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        byte[] chunk = new byte[count];
        Array.Copy(buffer, offset, chunk, 0, count);
        await _channel.WriteAsync(new() { Binary = chunk }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    // .NET: "_final()", which Writable calls when the stream ends. A System.IO.Stream has no
    // asynchronous end on netstandard2.0, so the code that writes the last chunk calls it.
    internal async Task FinalAsync()
    {
        // Stream might be destroyed after the connection was closed.
        await _channel.CloseAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, System.IO.SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Flush()
    {
    }
}
