/**
 * Copyright 2018 Google Inc. All rights reserved.
 * Modifications copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/web-socket.spec.ts.</summary>
public class WebSocketTests : UpstreamPageTest
{
    [UpstreamTest("WS-001 should work @smoke")]
    public async Task ShouldWork()
    {
        Server.SendOnWebSocketConnection("incoming");
        var value = await Page.EvaluateAsync<string>(@"host => {
    let cb;
    const result = new Promise(f => cb = f);
    const ws = new WebSocket('ws://' + host + '/ws');
    ws.addEventListener('message', data => { ws.close(); cb(data.data); });
    return result;
  }", Server.Host);
        Assert.That(value, Is.EqualTo("incoming"));
    }

    [UpstreamTest("WS-002 should emit close events")]
    public async Task ShouldEmitCloseEvents()
    {
        var socketClosePromise = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new List<string>();
        IWebSocket webSocket = null;
        Page.WebSocket += (_, ws) =>
        {
            log.Add($"open<{ws.Url}>");
            webSocket = ws;
            ws.Close += (_, _) => { log.Add("close"); socketClosePromise.SetResult(); };
        };
        await Page.EvaluateAsync(@"host => {
    const ws = new WebSocket('ws://' + host + '/ws');
    ws.addEventListener('open', () => ws.close());
  }", Server.Host);
        await socketClosePromise.Task;
        Assert.That(string.Join(":", log), Is.EqualTo($"open<ws://{Server.Host}/ws>:close"));
        Assert.That(webSocket.IsClosed, Is.True);
    }

    [UpstreamTest("WS-003 should emit frame events")]
    public async Task ShouldEmitFrameEvents()
    {
        Server.OnceWebSocketConnection(ws =>
        {
            ws.OnMessage(_ => ws.Send("incoming"));
        });
        var socketClosePromise = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new List<string>();
        Page.WebSocket += (_, ws) =>
        {
            log.Add("open");
            ws.FrameSent += (_, d) => log.Add("sent<" + d.Text + ">");
            ws.FrameReceived += (_, d) => log.Add("received<" + d.Text + ">");
            ws.Close += (_, _) => { log.Add("close"); socketClosePromise.SetResult(); };
        };
        await Page.EvaluateAsync(@"host => {
    const ws = new WebSocket('ws://' + host + '/ws');
    ws.addEventListener('open', () => ws.send('outgoing'));
    ws.addEventListener('message', () => { ws.close(); });
    window.ws = ws;
  }", Server.Host);
        await socketClosePromise.Task;
        Assert.That(log, Is.EqualTo(new[] { "open", "sent<outgoing>", "received<incoming>", "close" }));
    }

    [UpstreamTest("WS-004 should filter out the close events when the server closes with a message")]
    public async Task ShouldFilterOutTheCloseEventsWhenTheServerClosesWithAMessage()
    {
        Server.OnceWebSocketConnection(ws =>
        {
            ws.Send("incoming");
            ws.OnMessage(_ => ws.Close(1003, "closed by Playwright test-server"));
        });
        var socketClosePromise = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new List<string>();
        Page.WebSocket += (_, ws) =>
        {
            log.Add("open");
            ws.FrameSent += (_, d) => log.Add("sent<" + d.Text + ">");
            ws.FrameReceived += (_, d) => log.Add("received<" + d.Text + ">");
            ws.Close += (_, _) => { log.Add("close"); socketClosePromise.SetResult(); };
        };
        await Page.EvaluateAsync(@"host => {
    const ws = new WebSocket('ws://' + host + '/ws');
    ws.addEventListener('message', () => ws.send('outgoing'));
    window.ws = ws;
  }", Server.Host);
        await socketClosePromise.Task;
        Assert.That(log, Is.EqualTo(new[] { "open", "received<incoming>", "sent<outgoing>", "close" }));
    }

    [UpstreamTest("WS-005 should pass self as argument to close event")]
    public async Task ShouldPassSelfAsArgumentToCloseEvent()
    {
        var socketClosePromise = new TaskCompletionSource<IWebSocket>(TaskCreationOptions.RunContinuationsAsynchronously);
        IWebSocket webSocket = null;
        Page.WebSocket += (_, ws) =>
        {
            webSocket = ws;
            ws.Close += (_, arg) => socketClosePromise.SetResult(arg);
        };
        await Page.EvaluateAsync(@"host => {
    const ws = new WebSocket('ws://' + host + '/ws');
    ws.addEventListener('open', () => ws.close());
  }", Server.Host);
        var eventArg = await socketClosePromise.Task;
        Assert.That(eventArg, Is.SameAs(webSocket));
    }

    [UpstreamTest("WS-006 should emit binary frame events")]
    public async Task ShouldEmitBinaryFrameEvents()
    {
        var donePromise = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // .NET: payload is the Text of a text frame and the Binary of a binary frame.
        var sent = new List<IWebSocketFrame>();
        Page.WebSocket += (_, ws) =>
        {
            ws.Close += (_, _) => donePromise.SetResult();
            ws.FrameSent += (_, d) => sent.Add(d);
        };
        await Page.EvaluateAsync(@"host => {
    const ws = new WebSocket('ws://' + host + '/ws');
    ws.addEventListener('open', () => {
      const binary = new Uint8Array(5);
      for (let i = 0; i < 5; ++i)
        binary[i] = i;
      ws.send('text');
      ws.send(binary);
      ws.close();
    });
  }", Server.Host);
        await donePromise.Task;
        Assert.That(sent[0].Text, Is.EqualTo("text"));
        for (var i = 0; i < 5; ++i)
        {
            Assert.That(sent[1].Binary[i], Is.EqualTo(i));
        }
    }

    [UpstreamTest("WS-007 should emit error")]
    public async Task ShouldEmitError()
    {
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        // .NET: the second call of the callback of a promise does nothing: TrySetResult.
        Page.WebSocket += (_, ws) => ws.SocketError += (_, e) => result.TrySetResult(e);
        await Page.EvaluateAsync(@"host => {
    new WebSocket('ws://' + host + '/bogus-ws');
  }", Server.Host);
        var message = await result.Task;
        Assert.That(message, Does.Contain(Channel?.Contains("msedge") == true ? "" : ": 400"));
    }

    [UpstreamTest("WS-008 should not have stray error events")]
    public async Task ShouldNotHaveStrayErrorEvents()
    {
        Server.SendOnWebSocketConnection("incoming");
        string error = null;
        Page.WebSocket += (_, ws) => ws.SocketError += (_, e) => error = e;
        Task<IWebSocketFrame> frameReceived = null;
        async Task Then()
        {
            await OnceThen<IWebSocket>(h => Page.WebSocket += h, h => Page.WebSocket -= h, ws => frameReceived = Once<IWebSocketFrame>(h => ws.FrameReceived += h, h => ws.FrameReceived -= h));
            await frameReceived;
        }
        await PromiseAll(
            Then(),
            Page.EvaluateAsync(@"host => {
      window.ws = new WebSocket('ws://' + host + '/ws');
    }", Server.Host));
        await Page.EvaluateAsync("window.ws.close()");
        Assert.That(error, Is.Null.Or.Empty);
    }

    [UpstreamTest("WS-011 should not tear down the page when a WebSocket is opened inside a worker")]
    public async Task ShouldNotTearDownThePageWhenAWebSocketIsOpenedInsideAWorker()
    {
        Server.SendOnWebSocketConnection("incoming");
        await Page.GotoAsync(Server.EmptyPage);
        var received = await Page.EvaluateAsync<string>(@"host => {
    const code = `
      const ws = new WebSocket(${JSON.stringify('ws://' + host + '/ws')});
      ws.addEventListener('message', event => self.postMessage(event.data));
    `;
    const worker = new Worker(URL.createObjectURL(new Blob([code], { type: 'text/javascript' })));
    return new Promise(resolve => worker.addEventListener('message', event => resolve(event.data)));
  }", Server.Host);
        Assert.That(received, Is.EqualTo("incoming"));
        // Opening a `WebSocket` inside a worker must not tear down the page session.
        Assert.That(await Page.EvaluateAsync<int>("() => 1 + 1"), Is.EqualTo(2));
    }

    [UpstreamTest("WS-013 should send extra HTTP headers on WebSocket handshake")]
    public async Task ShouldSendExtraHTTPHeadersOnWebSocketHandshake()
    {
        Info.Fixme(BrowserName == "chromium" && BrowserMajorVersion < 151, "Chromium before 151 does not send extra HTTP headers on WebSocket handshake");

        await Page.SetExtraHTTPHeadersAsync(new Dictionary<string, string> { ["foo"] = "bar" });
        await Page.GotoAsync(Server.EmptyPage);
        var reqPromise = Server.WaitForWebSocketConnectionRequest();
        await Page.EvaluateAsync("host => { new WebSocket(`ws://${host}/ws`); }", Server.Host);
        var req = await reqPromise;
        Assert.That(req.Headers["foo"], Is.EqualTo("bar"));
    }

    [UpstreamTest("WS-014 should send extra HTTP headers on WebSocket handshake from a worker")]
    public async Task ShouldSendExtraHTTPHeadersOnWebSocketHandshakeFromAWorker()
    {
        Info.Fixme(BrowserName == "chromium" && BrowserMajorVersion < 151, "Chromium before 151 does not send extra HTTP headers on WebSocket handshake");

        await Page.SetExtraHTTPHeadersAsync(new Dictionary<string, string> { ["foo"] = "bar" });
        await Page.GotoAsync(Server.EmptyPage);
        var reqPromise = Server.WaitForWebSocketConnectionRequest();
        await Page.EvaluateAsync(@"host => {
    const code = `new WebSocket(${JSON.stringify('ws://' + host + '/ws')});`;
    new Worker(URL.createObjectURL(new Blob([code], { type: 'text/javascript' })));
  }", Server.Host);
        var req = await reqPromise;
        Assert.That(req.Headers["foo"], Is.EqualTo("bar"));
    }

    [UpstreamTest("WS-041 should navigate while an iframe opens WebSockets")]
    public async Task ShouldNavigateWhileAnIframeOpensWebSockets()
    {
        Server.SetRoute("/parent", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End("<iframe src=\"/child\"></iframe>");
        });
        Server.SetRoute("/child", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End("<script>setInterval(() => new WebSocket('ws://' + location.host + '/ws'), 5)</script>");
        });
        for (var i = 0; i < 20; ++i)
        {
            await Page.GotoAsync(Server.Prefix + "/parent");
        }
        Assert.That(Page.Frames, Has.Count.EqualTo(2));
        Assert.That(await Page.EvaluateAsync<int>("() => 1 + 1"), Is.EqualTo(2));
    }

    // .NET: the service worker copy needs the context's 'serviceworker' event, which the API does not expose.
    [TestFixture("dedicated")]
    public class WorkerWebSockets : UpstreamPageTest
    {
        private readonly string workerType;
        private IWorker _socketWorker;

        public WorkerWebSockets(string workerType)
        {
            this.workerType = workerType;
        }

        private async Task<IWorker> SocketWorker()
        {
            if (_socketWorker != null)
            {
                return _socketWorker;
            }
            await Page.GotoAsync(Server.EmptyPage);
            Server.SetRoute("/socket-worker.js", (req, res) =>
            {
                res.WriteHead(200, new() { ["Content-Type"] = "text/javascript" });
                res.End("");
            });
            // .NET: only the dedicated worker fixture can be expressed by the public API.
            var (worker, _) = await PromiseAll(
                Page.WaitForWorkerAsync(),
                Page.EvaluateAsync(@"async workerType => {
          if (workerType === 'dedicated')
            window['socketWorker'] = new Worker('/socket-worker.js');
          else
            await navigator.serviceWorker.register('/socket-worker.js');
        }", workerType));
            _socketWorker = worker;
            return worker;
        }

        [SetUp]
        public void Skip()
        {
            Info.Skip(workerType == "service" && BrowserName != "chromium", "Service workers are only supported in Chromium");
            Info.Skip(IsFrozenWebkit);
        }

        [UpstreamTest("WS-042 should inspect text and binary frames and closure")]
        public async Task ShouldInspectTextAndBinaryFramesAndClosure()
        {
            var socketWorker = await SocketWorker();
            Server.OnceWebSocketConnection(ws => ws.OnMessage(message =>
            {
                if (message.IsBinary)
                {
                    ws.Send(message.Data);
                }
                else
                {
                    ws.Send(message.Text);
                }
            }));
            var pageSockets = new List<IWebSocket>();
            Page.WebSocket += (_, ws) => pageSockets.Add(ws);
            var sent = new List<object>();
            var received = new List<object>();
            Task<IWebSocket> closed = null;
            var opened = OnceThen<IWebSocket>(h => socketWorker.WebSocket += h, h => socketWorker.WebSocket -= h, ws =>
            {
                ws.FrameSent += (_, frame) => sent.Add(frame.Text is string text ? text : frame.Binary);
                ws.FrameReceived += (_, frame) => received.Add(frame.Text is string text ? text : frame.Binary);
                closed = Once<IWebSocket>(h => ws.Close += h, h => ws.Close -= h);
            });
            await socketWorker.EvaluateAsync(@"url => {
        const ws = new WebSocket(url);
        ws.onopen = () => {
          ws.send('text');
          ws.send(new Uint8Array([0, 1, 255]));
        };
        let messages = 0;
        ws.onmessage = () => {
          if (++messages === 2)
            ws.close();
        };
      }", $"ws://{Server.Host}/ws");
            await opened;
            var ws = await closed;
            Assert.That(ws.Url, Is.EqualTo($"ws://{Server.Host}/ws"));
            Assert.That(ws.IsClosed, Is.True);
            ExpectToEqual(sent, new object[] { "text", new byte[] { 0, 1, 255 } });
            ExpectToEqual(received, sent);
            Assert.That(pageSockets, Is.EqualTo(workerType == "dedicated" ? new[] { ws } : Array.Empty<IWebSocket>()));
        }

        [UpstreamTest("WS-043 should inspect connection errors")]
        public async Task ShouldInspectConnectionErrors()
        {
            var socketWorker = await SocketWorker();
            Task<string> error = null;
            var opened = OnceThen<IWebSocket>(h => socketWorker.WebSocket += h, h => socketWorker.WebSocket -= h, ws =>
            {
                error = Once<string>(h => ws.SocketError += h, h => ws.SocketError -= h);
            });
            await socketWorker.EvaluateAsync("url => { new WebSocket(url); }", $"ws://{Server.Host}/bogus-ws");
            await opened;
            Assert.That(await error, Does.Contain(BrowserName == "firefox" ? "CLOSE_ABNORMAL" : ": 400"));
        }

        [UpstreamTest("WS-044 should wait for frames and reject waits when the owner closes")]
        public async Task ShouldWaitForFramesAndRejectWaitsWhenTheOwnerCloses()
        {
            var socketWorker = await SocketWorker();
            Server.SendOnWebSocketConnection("incoming");
            IWebSocket ws = null;
            Task<IWebSocketFrame> frame = null;
            var socketPromise = OnceThen<IWebSocket>(h => socketWorker.WebSocket += h, h => socketWorker.WebSocket -= h, socket =>
            {
                ws = socket;
                frame = ws.WaitForFrameReceivedAsync();
            });
            await socketWorker.EvaluateAsync("url => { new WebSocket(url); }", $"ws://{Server.Host}/ws");
            await socketPromise;
            Assert.That((await frame).Text, Is.EqualTo("incoming"));
            Context.SetDefaultTimeout(100);
            var timeout = await Catch(() => ws.WaitForFrameSentAsync());
            Assert.That(timeout.Message, Does.Contain("Timeout 100ms exceeded"));
            var error = Catch(() => ws.WaitForFrameSentAsync(new() { Timeout = 0 }));
            if (workerType == "dedicated")
            {
                await Page.EvaluateAsync("() => window['socketWorker'].terminate()");
            }
            else
            {
                await Context.CloseAsync();
            }
            Assert.That((await error).Message, Does.Match("Socket closed|Target page, context or browser has been closed"));
        }
    }

    [UpstreamTest("WS-045 should close dedicated worker WebSocket on ${action}")]
    [TestCase("terminate")]
    [TestCase("navigation")]
    public async Task ShouldCloseDedicatedWorkerWebSocketOn(string action)
    {
        Info.Skip(IsFrozenWebkit);
        await Page.GotoAsync(Server.EmptyPage);
        var (worker, _) = await PromiseAll(
            Page.WaitForWorkerAsync(),
            Page.EvaluateAsync("() => { window['socketWorker'] = new Worker(URL.createObjectURL(new Blob([''], { type: 'text/javascript' }))); }"));
        var pageSocketPromise = Page.WaitForWebSocketAsync();
        var (webSocket, _, _) = await PromiseAll(
            worker.WaitForWebSocketAsync(),
            Server.WaitForWebSocket(),
            worker.EvaluateAsync("url => { globalThis['socket'] = new WebSocket(url); }", $"ws://{Server.Host}/ws"));
        Assert.That(await pageSocketPromise, Is.SameAs(webSocket));
        Assert.That(webSocket.IsClosed, Is.False);
        var closePromise = Once<IWebSocket>(h => webSocket.Close += h, h => webSocket.Close -= h);
        if (action == "terminate")
        {
            await Page.EvaluateAsync("() => window['socketWorker'].terminate()");
        }
        else
        {
            await Page.GotoAsync(Server.Prefix + "/title.html");
        }
        await closePromise;
        Assert.That(webSocket.IsClosed, Is.True);
    }
}
