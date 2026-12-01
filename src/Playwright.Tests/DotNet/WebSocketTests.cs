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

using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of a WebSocket of the page that upstream does not have.</summary>
public class WebSocketTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldHaveTheBytesOfATextFrame()
    {
        Server.SendOnWebSocketConnection("incoming");
        var frameReceivedTcs = new TaskCompletionSource<IWebSocketFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        Page.WebSocket += (_, ws) => ws.FrameReceived += (_, frame) => frameReceivedTcs.TrySetResult(frame);
        await Page.EvaluateAsync("port => { window.ws = new WebSocket('ws://localhost:' + port + '/ws'); }", Server.Port);
        var frame = await frameReceivedTcs.Task;
        Assert.That(frame.Text, Is.EqualTo("incoming"));
        Assert.That(frame.Binary, Is.EqualTo(System.Text.Encoding.UTF8.GetBytes("incoming")));
    }
}
