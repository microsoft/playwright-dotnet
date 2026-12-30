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

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/events.ts.

// .NET: an event of upstream is a string, the name that EventEmitter takes. Here it is the
// name of the C# event, which Waiter finds by reflection, and the type of its argument.
// The name is what a message shows: 'while waiting for event "Request"'.
internal class PlaywrightEvent<T>
{
    internal PlaywrightEvent(string name)
    {
        Name = name;
    }

    internal string Name { get; }

    public override string ToString() => Name;
}

// .NET: without the events of Android and Electron, of BrowserServer, and without
// BrowserContext.ServiceWorker and Debugger.ApiCallsUpdated: they are not in the .NET API.
internal static class Events
{
    internal static class Browser
    {
        internal static readonly PlaywrightEvent<IBrowserContext> Context = new("Context");
        internal static readonly PlaywrightEvent<IBrowser> Disconnected = new("Disconnected");
    }

    internal static class Debugger
    {
        internal static readonly PlaywrightEvent<EventArgs> PausedStateChanged = new("PausedStateChanged");
    }

    internal static class BrowserContext
    {
        internal static readonly PlaywrightEvent<IConsoleMessage> Console = new("Console");
        internal static readonly PlaywrightEvent<IConsoleMessage> ConsoleWithoutArgs = new("ConsoleWithoutArgs");
        internal static readonly PlaywrightEvent<IBrowserContext> Close = new("Close");
        internal static readonly PlaywrightEvent<IDialog> Dialog = new("Dialog");
        internal static readonly PlaywrightEvent<IDialog> DialogClosed = new("DialogClosed");
        internal static readonly PlaywrightEvent<IDownload> Download = new("Download");
        internal static readonly PlaywrightEvent<IFrame> FrameAttached = new("FrameAttached");
        internal static readonly PlaywrightEvent<IFrame> FrameDetached = new("FrameDetached");
        internal static readonly PlaywrightEvent<IFrame> FrameNavigated = new("FrameNavigated");
        internal static readonly PlaywrightEvent<IPage> Page = new("Page");
        internal static readonly PlaywrightEvent<IPage> PageClose = new("PageClose");
        internal static readonly PlaywrightEvent<IPage> PageLoad = new("PageLoad");
        // Can't use just 'error' due to node.js special treatment of error events.
        // @see https://nodejs.org/api/events.html#events_error_events
        internal static readonly PlaywrightEvent<IWebError> WebError = new("WebError");
        internal static readonly PlaywrightEvent<IPage> BackgroundPage = new("BackgroundPage"); // Deprecated in v1.56, never emitted anymore.
        internal static readonly PlaywrightEvent<IRequest> Request = new("Request");
        internal static readonly PlaywrightEvent<IResponse> Response = new("Response");
        internal static readonly PlaywrightEvent<IRequest> RequestFailed = new("RequestFailed");
        internal static readonly PlaywrightEvent<IRequest> RequestFinished = new("RequestFinished");
    }

    internal static class Page
    {
        internal static readonly PlaywrightEvent<IPage> Close = new("Close");
        internal static readonly PlaywrightEvent<IPage> Crash = new("Crash");
        internal static readonly PlaywrightEvent<IConsoleMessage> Console = new("Console");
        internal static readonly PlaywrightEvent<IConsoleMessage> ConsoleWithoutArgs = new("ConsoleWithoutArgs");
        internal static readonly PlaywrightEvent<IDialog> Dialog = new("Dialog");
        internal static readonly PlaywrightEvent<IDialog> DialogClosed = new("DialogClosed");
        internal static readonly PlaywrightEvent<IDownload> Download = new("Download");
        internal static readonly PlaywrightEvent<IFileChooser> FileChooser = new("FileChooser");
        internal static readonly PlaywrightEvent<IPage> DOMContentLoaded = new("DOMContentLoaded");
        // Can't use just 'error' due to node.js special treatment of error events.
        // @see https://nodejs.org/api/events.html#events_error_events
        // .NET: the argument is a string, the stack of the error or "name: message".
        internal static readonly PlaywrightEvent<string> PageError = new("PageError");
        internal static readonly PlaywrightEvent<IRequest> Request = new("Request");
        internal static readonly PlaywrightEvent<IResponse> Response = new("Response");
        internal static readonly PlaywrightEvent<IRequest> RequestFailed = new("RequestFailed");
        internal static readonly PlaywrightEvent<IRequest> RequestFinished = new("RequestFinished");
        internal static readonly PlaywrightEvent<IFrame> FrameAttached = new("FrameAttached");
        internal static readonly PlaywrightEvent<IFrame> FrameDetached = new("FrameDetached");
        internal static readonly PlaywrightEvent<IFrame> FrameNavigated = new("FrameNavigated");
        internal static readonly PlaywrightEvent<IPage> Load = new("Load");
        internal static readonly PlaywrightEvent<IPage> Popup = new("Popup");
        internal static readonly PlaywrightEvent<IWebSocket> WebSocket = new("WebSocket");
        internal static readonly PlaywrightEvent<IWorker> Worker = new("Worker");
    }

    internal static class WebSocket
    {
        internal static readonly PlaywrightEvent<IWebSocket> Close = new("Close");
        internal static readonly PlaywrightEvent<string> Error = new("SocketError");
        internal static readonly PlaywrightEvent<IWebSocketFrame> FrameReceived = new("FrameReceived");
        internal static readonly PlaywrightEvent<IWebSocketFrame> FrameSent = new("FrameSent");
    }

    internal static class WebMCP
    {
        internal static readonly PlaywrightEvent<EventArgs> ToolsUpdated = new("ToolsUpdated");
    }

    internal static class Worker
    {
        internal static readonly PlaywrightEvent<IWorker> Close = new("Close");
        internal static readonly PlaywrightEvent<IConsoleMessage> Console = new("Console");
        internal static readonly PlaywrightEvent<IWebSocket> WebSocket = new("WebSocket");
    }
}
