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
using Microsoft.Playwright.Helpers;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/stream.ts.
// .NET: the Readable of upstream is a System.IO.Stream that can be read, and only with ReadAsync().

internal class Stream : ChannelOwner<channels.StreamChannel, channels.StreamInitializer>
{
    internal static Stream From(channels.StreamChannel stream)
    {
        return (Stream)stream._object!;
    }

    internal Stream(ChannelOwner parent, string type, string guid, channels.StreamInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    // .NET: "stream()". A member can not have the name of its class.
    internal System.IO.Stream StreamImpl()
    {
        return new ReadableStreamImpl(_channel);
    }
}

internal class ReadableStreamImpl : System.IO.Stream
{
    private readonly channels.StreamChannel _channel;
    // .NET: Readable keeps what _read() pushed until it is read. Here it is the rest of the last chunk.
    private byte[] _chunk = Array.Empty<byte>();
    private int _chunkOffset;

    internal ReadableStreamImpl(channels.StreamChannel channel)
    {
        _channel = channel;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    // .NET: "_read()". It returns 0 where upstream pushes null.
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        if (_chunkOffset == _chunk.Length)
        {
            var result = await _channel.ReadAsync(new() { Size = 1024 * 1024 }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            if (result.Binary.Length != 0)
            {
                _chunk = result.Binary;
                _chunkOffset = 0;
            }
            else
            {
                return 0;
            }
        }
        int length = Math.Min(count, _chunk.Length - _chunkOffset);
        Array.Copy(_chunk, _chunkOffset, buffer, offset, length);
        _chunkOffset += length;
        return length;
    }

    // .NET: "_destroy()".
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Stream might be destroyed after the connection was closed.
            _channel.CloseAsync(new(), TimeoutSettings.NoTimeout).IgnoreException();
        }
        base.Dispose(disposing);
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, System.IO.SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Flush()
    {
    }
}
