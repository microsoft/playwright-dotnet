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
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/webmcp.ts.</summary>
// .NET: WebMCPTool of upstream is the type of the protocol. Here it is the class of the API,
// made property by property.
internal class WebMCP : IWebMCP
{
    private readonly Frame _frame;

    internal WebMCP(Frame frame)
    {
        _frame = frame;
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
}
