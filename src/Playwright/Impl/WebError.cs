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
