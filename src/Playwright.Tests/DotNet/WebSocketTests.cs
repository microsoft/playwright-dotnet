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
using static Microsoft.Playwright.Tests.Fixtures.Utils;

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

    [DotNetTest]
    public async Task ShouldRunActionsAndFilterFrames()
    {
        var serverSocketTask = Server.WaitForWebSocket();
        var socket = await Page.RunAndWaitForWebSocketAsync(() => Page.EvaluateAsync(
            "port => { window.ws = new WebSocket('ws://localhost:' + port + '/ws'); }", Server.Port));
        var serverSocket = await serverSocketTask;
        var sent = await socket.RunAndWaitForFrameSentAsync(() => Page.EvaluateAsync(
            "() => { window.ws.send('skip'); window.ws.send('sent'); }"),
            new() { Predicate = frame => frame.Text == "sent" });
        Assert.That(sent.Text, Is.EqualTo("sent"));

        var received = await socket.RunAndWaitForFrameReceivedAsync(() =>
        {
            serverSocket.Send("skip");
            serverSocket.Send("received");
            return Task.CompletedTask;
        }, new() { Predicate = frame => frame.Text == "received" });
        Assert.That(received.Text, Is.EqualTo("received"));

        var nextSent = socket.WaitForFrameSentAsync();
        var nextReceived = socket.WaitForFrameReceivedAsync();
        await Page.EvaluateAsync("() => window.ws.send('next')");
        serverSocket.Send("next");
        Assert.That((await nextSent).Text, Is.EqualTo("next"));
        Assert.That((await nextReceived).Text, Is.EqualTo("next"));
    }

    [DotNetTest]
    public async Task ShouldRejectFrameWaitsOnTimeoutAndClose()
    {
        var socket = await Page.RunAndWaitForWebSocketAsync(() => Page.EvaluateAsync(
            "port => { window.ws = new WebSocket('ws://localhost:' + port + '/ws'); }", Server.Port));
        var timeout = await Catch(() => socket.WaitForFrameReceivedAsync(new() { Timeout = 1 }));
        Assert.That(timeout, Is.InstanceOf<TimeoutException>());
        var closed = Catch(() => socket.RunAndWaitForFrameSentAsync(() => Page.CloseAsync()));
        Assert.That((await closed).Message, Does.Contain(TargetClosedErrorMessage));
    }

    [DotNetTest]
    public async Task ShouldRunActionsAndFilterWorkerSockets()
    {
        var (worker, _) = await PromiseAll(
            Page.WaitForWorkerAsync(),
            Page.EvaluateAsync("() => { window.worker = new Worker(URL.createObjectURL(new Blob([''], { type: 'text/javascript' }))); }"));
        var timeout = await Catch(() => worker.WaitForWebSocketAsync(new() { Timeout = 1 }));
        Assert.That(timeout, Is.InstanceOf<TimeoutException>());

        var socket = await worker.RunAndWaitForWebSocketAsync(() => worker.EvaluateAsync(@"host => {
    new WebSocket(`ws://${host}/bogus-ws`);
    new WebSocket(`ws://${host}/ws`);
  }", Server.Host), new() { Predicate = socket => socket.Url == $"ws://{Server.Host}/ws" });
        Assert.That(socket.Url, Is.EqualTo($"ws://{Server.Host}/ws"));

        var closed = Catch(() => worker.RunAndWaitForWebSocketAsync(() => Page.EvaluateAsync("() => window.worker.terminate()")));
        Assert.That((await closed).Message, Does.Contain(TargetClosedErrorMessage));
    }
}
