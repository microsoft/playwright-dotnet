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
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/webmcp.ts.</summary>
// .NET: WebMCPTool of upstream is the type of the protocol. Here it is the class of the API,
// made property by property.
internal class WebMCP : IWebMCP
{
    private readonly Frame _frame;
    private readonly object _listenerLock = new();
    private EventHandler? _toolsUpdated;

    internal WebMCP(Frame frame)
    {
        _frame = frame;
    }

    public event EventHandler ToolsUpdated
    {
        add => UpdateListener(value, true);
        remove => UpdateListener(value, false);
    }

    internal void EmitToolsUpdated() => Volatile.Read(ref _toolsUpdated)?.Invoke(this, EventArgs.Empty);

    // .NET: event accessors run on the caller's thread; the page subscription runs on its dispatcher.
    private void UpdateListener(EventHandler handler, bool add)
    {
        lock (_listenerLock)
        {
            _toolsUpdated = (EventHandler?)(add ? Delegate.Combine(_toolsUpdated, handler) : Delegate.Remove(_toolsUpdated, handler));
        }
        _frame._connection.Dispatcher.RunOrPost(() =>
        {
            // All frames share the subscription of the page.
            var page = _frame._page!;
            page.UpdateSubscription(Events.WebMCP.ToolsUpdated.Name, page.Frames.Cast<Frame>().Any(frame => Volatile.Read(ref frame.Webmcp._toolsUpdated) != null));
        });
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<WebMCPTool>> ToolsAsync(WebMCPToolsOptions? options = default)
    {
        var tools = (await _frame._channel.WebmcpToolsAsync(new(), _frame.Timeout(options?.Timeout)).ConfigureAwait(false)).Tools;
        return tools.Select(tool => new WebMCPTool
        {
            Name = tool.Name,
            Description = tool.Description,
            InputSchema = tool.InputSchema,
            Annotations = tool.Annotations != null ? new() { ReadOnly = tool.Annotations.ReadOnly, UntrustedContent = tool.Annotations.UntrustedContent, Consequential = tool.Annotations.Consequential } : null,
        }).ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> CallToolAsync<T>(string name, object? input = default, WebMCPCallToolOptions? options = default)
    {
        var result = (await _frame._channel.WebmcpCallToolAsync(new() { Name = name, Input = JSHandle.SerializeArgument(input) }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false)).Result;
        return JSHandle.ParseResult<T>(result);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> CallToolAsync(string name, object? input = default, WebMCPCallToolOptions? options = default)
        => CallToolAsync<JsonElement?>(name, input, options);
}
