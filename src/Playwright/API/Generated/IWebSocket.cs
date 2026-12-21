/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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
using System.Threading.Tasks;

namespace Microsoft.Playwright;

/// <summary>
/// <para>
/// The <see cref="IWebSocket"/> class represents WebSocket connections within a page
/// or worker. It provides the ability to inspect the data being transmitted and received.
/// </para>
/// <para>
/// Use <see cref="IPage.WebSocket"/> or <see cref="IWorker.WebSocket"/> to observe
/// new connections.
/// </para>
/// <para>If you want to intercept or modify WebSocket frames, consider using <see cref="IWebSocketRoute"/>.</para>
/// </summary>
public partial interface IWebSocket
{
    /// <summary><para>Fired when the websocket closes.</para></summary>
    event EventHandler<IWebSocket> Close;

    /// <summary><para>Fired when the websocket receives a frame.</para></summary>
    event EventHandler<IWebSocketFrame> FrameReceived;

    /// <summary><para>Fired when the websocket sends a frame.</para></summary>
    event EventHandler<IWebSocketFrame> FrameSent;

    /// <summary><para>Fired when the websocket has an error.</para></summary>
    event EventHandler<string> SocketError;

    /// <summary><para>Indicates that the web socket has been closed.</para></summary>
    bool IsClosed { get; }

    /// <summary><para>Contains the URL of the WebSocket.</para></summary>
    string Url { get; }

    /// <summary>
    /// <para>
    /// Performs action and waits for a frame to be received. If predicate is provided,
    /// it passes <see cref="IWebSocketFrame"/> value into the <c>predicate</c> function
    /// and waits for <c>predicate(webSocketFrame)</c> to return a truthy value. Will throw
    /// an error if the WebSocket or Page is closed before the frame is received.
    /// </para>
    /// </summary>
    /// <param name="options">Call options</param>
    Task<IWebSocketFrame> WaitForFrameReceivedAsync(WebSocketWaitForFrameReceivedOptions? options = default);

    /// <summary>
    /// <para>
    /// Performs action and waits for a frame to be received. If predicate is provided,
    /// it passes <see cref="IWebSocketFrame"/> value into the <c>predicate</c> function
    /// and waits for <c>predicate(webSocketFrame)</c> to return a truthy value. Will throw
    /// an error if the WebSocket or Page is closed before the frame is received.
    /// </para>
    /// </summary>
    /// <param name="action">Action that triggers the event.</param>
    /// <param name="options">Call options</param>
    Task<IWebSocketFrame> RunAndWaitForFrameReceivedAsync(Func<Task> action, WebSocketRunAndWaitForFrameReceivedOptions? options = default);

    /// <summary>
    /// <para>
    /// Performs action and waits for a frame to be sent. If predicate is provided, it passes
    /// <see cref="IWebSocketFrame"/> value into the <c>predicate</c> function and waits
    /// for <c>predicate(webSocketFrame)</c> to return a truthy value. Will throw an error
    /// if the WebSocket or Page is closed before the frame is sent.
    /// </para>
    /// </summary>
    /// <param name="options">Call options</param>
    Task<IWebSocketFrame> WaitForFrameSentAsync(WebSocketWaitForFrameSentOptions? options = default);

    /// <summary>
    /// <para>
    /// Performs action and waits for a frame to be sent. If predicate is provided, it passes
    /// <see cref="IWebSocketFrame"/> value into the <c>predicate</c> function and waits
    /// for <c>predicate(webSocketFrame)</c> to return a truthy value. Will throw an error
    /// if the WebSocket or Page is closed before the frame is sent.
    /// </para>
    /// </summary>
    /// <param name="action">Action that triggers the event.</param>
    /// <param name="options">Call options</param>
    Task<IWebSocketFrame> RunAndWaitForFrameSentAsync(Func<Task> action, WebSocketRunAndWaitForFrameSentOptions? options = default);
}
