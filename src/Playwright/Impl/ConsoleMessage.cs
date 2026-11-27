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
