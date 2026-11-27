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

using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/webError.ts.</summary>
// .NET: the WebErrorLocation of upstream is channels.BrowserContextPageErrorEventLocation, and
// the one of the API is a class of its own.
internal class WebError : IWebError
{
    private readonly Page? _page;
    // .NET: an error is a string in the API, the stack of the error or "name: message".
    private readonly string _error;
    private readonly WebErrorLocation _location;

    internal WebError(Page? page, string error, channels.BrowserContextPageErrorEventLocation location)
    {
        _page = page;
        _error = error;
        _location = new() { Url = location.Url, Line = location.Line, Column = location.Column };
    }

    public IPage? Page => _page;

    public string Error => _error;

    public WebErrorLocation Location => _location;
}
