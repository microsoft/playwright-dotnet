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

using System.Collections.Generic;
using System.Linq;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/consoleMessage.ts.</summary>
internal class ConsoleMessage : IConsoleMessage
{
    private readonly Page? _page;
    private readonly Worker? _worker;
    // .NET: channels.BrowserContextConsoleEvent | channels.WorkerConsoleEvent upstream, and a
    // message of channels.PageConsoleMessagesResult. They share the mixin.
    private readonly channels.IConsoleMessageMixin _event;

    internal ConsoleMessage(channels.IConsoleMessageMixin @event, Page? page, Worker? worker)
    {
        _page = page;
        _worker = worker;
        _event = @event;
        // .NET: no inspect.custom and no _inspect(), they are for util.inspect() of Node.js.
    }

    public IWorker? Worker => _worker;

    public IPage? Page => _page;

    public string Type => _event.Type;

    public string Text => _event.Text;

    public IReadOnlyList<IJSHandle> Args => _event.Args.Select(JSHandle.From).ToList();

    // .NET: the location is a string, "URL:line:column", not an object.
    public string Location
    {
        get
        {
            string url = _event.Location.Url;
            int lineNumber = _event.Location.LineNumber;
            int columnNumber = _event.Location.ColumnNumber;
            return $"{url}:{lineNumber.ToJsString()}:{columnNumber.ToJsString()}";
        }
    }

    public float Timestamp => (float)_event.Timestamp;
}
