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
