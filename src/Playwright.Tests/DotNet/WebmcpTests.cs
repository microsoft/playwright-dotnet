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

using System.Text.Json;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>page.webmcp</c> that upstream does not have.</summary>
public class WebmcpTests : UpstreamPageTest
{
    public override BrowserTypeLaunchOptions LaunchOptions()
    {
        // WebKit, which this file skips, does not start with the argument of Chromium.
        if (BrowserName == "webkit")
        {
            return base.LaunchOptions();
        }
        if (BrowserName == "firefox")
        {
            return new(base.LaunchOptions())
            {
                FirefoxUserPrefs = new Dictionary<string, object>(base.LaunchOptions().FirefoxUserPrefs ?? [])
                {
                    ["dom.modelcontext.enabled"] = true,
                    ["dom.modelcontext.testing.enabled"] = true,
                },
            };
        }
        return new(base.LaunchOptions()) { Args = [.. base.LaunchOptions().Args ?? [], "--enable-features=WebMCP"] };
    }

    [SetUp]
    public void Skip() => Info.Skip(BrowserName == "webkit", "WebKit does not implement WebMCP");

    [SetUp]
    public void Skip2() => Info.Skip(IsBidi, "WebMCP is not implemented over BiDi");

    private const string AddTool = @"
        modelContext.registerTool({
            name: 'add',
            description: 'Adds two numbers',
            inputSchema: { type: 'object', properties: { a: { type: 'number' }, b: { type: 'number' } }, required: ['a', 'b'] },
            annotations: { readOnlyHint: true },
            async execute(input) { return { content: [{ type: 'text', text: String(input.a + input.b) }] }; },
        });
    ";

    private static string RegisterScript(string tools)
        => "<script>const modelContext = document.modelContext || navigator.modelContext;" + tools + "</script>";

    private void Serve(string path, string body)
    {
        Server.SetRoute(path, (req, res) =>
        {
            res.WriteHead(200, new() { ["Content-Type"] = "text/html" });
            res.End("<title>WebMCP</title>" + body);
        });
    }

    private static string TextContent(JsonElement result, int index = 0)
        => result.GetProperty("content")[index].GetProperty("text").GetString();

    [DotNetTest]
    public async Task ShouldReturnJsonElementWithoutTypeArgument()
    {
        Serve("/webmcp.html", RegisterScript(AddTool));
        await Page.GotoAsync(Server.Prefix + "/webmcp.html");

        var result = await Page.Webmcp.CallToolAsync("add", new { a = 2, b = 40 });
        Assert.That(TextContent(result.Value), Is.EqualTo("42"));
    }
}
