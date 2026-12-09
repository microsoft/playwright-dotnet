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

using System.Diagnostics;
using System.Reflection;
using Microsoft.Playwright.Impl;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of the transport that talks to the driver process.</summary>
public class StdIOTransportTests
{
    // See https://github.com/microsoft/playwright-dotnet/issues/3432
    [DotNetTest]
    public async Task ShouldCloseWhenTheDriverExits()
    {
        var transport = new StdIOTransport();
        try
        {
            var closed = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
            var closedCount = 0;
            transport.TransportClosed += (_, reason) =>
            {
                Interlocked.Increment(ref closedCount);
                closed.TrySetResult(reason);
            };

            var process = (Process)typeof(StdIOTransport).GetField("_process", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(transport)!;
            process.Kill();

            var reason = await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(reason, Is.InstanceOf<TargetClosedException>());
            Assert.That(transport.IsClosed, Is.True);

            // A send after the close does nothing, and the transport closes once.
            await transport.SendAsync(new byte[] { 1 });
            Assert.That(closedCount, Is.EqualTo(1));
        }
        finally
        {
            transport.Close(new TargetClosedException());
            transport.Dispose();
        }
    }
}
