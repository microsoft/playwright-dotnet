/**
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

using System.Text.Json;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Page;

/// <summary>Port of tests/page/page-aria-snapshot-json.spec.ts.</summary>
public class PageAriaSnapshotJsonTests : UpstreamPageTest
{
    // .NET: the free-form JSON snapshot is a JSON string in the API.
    private static JsonElement? FindNode(JsonElement nodes, Func<JsonElement, bool> predicate)
    {
        foreach (var node in nodes.EnumerateArray())
        {
            if (node.ValueKind == JsonValueKind.String)
            {
                continue;
            }
            if (predicate(node))
            {
                return node;
            }
            var result = node.TryGetProperty("children", out var children) ? FindNode(children, predicate) : null;
            if (result != null)
            {
                return result;
            }
        }
        return null;
    }

    [UpstreamTest("AR-096 should snapshot roles, names and text")]
    public async Task ShouldSnapshotRolesNamesAndText()
    {
        await Page.SetContentAsync(@"
    <h1>title</h1>
    <ul aria-label=""my list"">
      <li>one</li>
      <li>two</li>
    </ul>
  ");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync()), new object[]
        {
            new { role = "heading", name = "title", level = 1 },
            new
            {
                role = "list",
                name = "my list",
                children = new[]
                {
                    new { role = "listitem", text = "one" },
                    new { role = "listitem", text = "two" },
                },
            },
        });

        Server.SetRoute("/snapshot.svg", (req, res) =>
        {
            res.SetHeader("Content-Type", "image/svg+xml");
            res.End("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"400\" height=\"200\"><text x=\"10\" y=\"30\">hello</text></svg>");
        });
        await Page.GotoAsync(Server.Prefix + "/snapshot.svg");
        Assert.That(await Page.EvaluateAsync<object>("() => document.body"), Is.Null);
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync(new() { Timeout = 2000 })), new[] { new { role = "img", text = "hello" } });
        Assert.That(await Page.AriaSnapshotAsync(new() { Mode = AriaSnapshotMode.Ai, Timeout = 2000 }), Is.EqualTo(await Page.Locator(":root").AriaSnapshotAsync(new() { Mode = AriaSnapshotMode.Ai })));
    }

    [UpstreamTest("AR-097 should snapshot flags as properties")]
    public async Task ShouldSnapshotFlagsAsProperties()
    {
        await Page.SetContentAsync(@"
    <input type=""checkbox"" title=""Check"" checked required>
    <button disabled aria-required=""true"">Click</button>
    <input type=""email"" aria-label=""Email"" required aria-required=""false"">
    <textarea aria-label=""Notes"" required></textarea>
    <select aria-label=""Country"" required></select>
    <div role=""textbox"" aria-label=""Custom"" aria-required=""TrUe""></div>
    <input aria-label=""Optional"" aria-required=""false"">
  ");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync()), new object[]
        {
            new { role = "checkbox", name = "Check", @checked = true, required = true },
            new { role = "button", name = "Click", disabled = true },
            new { role = "textbox", name = "Email", required = true },
            new { role = "textbox", name = "Notes", required = true },
            new { role = "combobox", name = "Country", required = true },
            new { role = "textbox", name = "Custom", required = true },
            new { role = "textbox", name = "Optional" },
        });
        Assert.That(await Page.Locator("body").AriaSnapshotAsync(), Is.EqualTo(@"- checkbox ""Check"" [checked] [required]
- button ""Click"" [disabled]
- textbox ""Email"" [required]
- textbox ""Notes"" [required]
- combobox ""Country"" [required]
- textbox ""Custom"" [required]
- textbox ""Optional"""));
        await Expect(Page).ToMatchAriaSnapshotAsync(@"
    - textbox ""Email"" [required]
    - textbox ""Custom"" [required=true]
    - textbox ""Optional"" [required=false]
  ");
        await Expect(Page).Not.ToMatchAriaSnapshotAsync("- textbox \"Email\" [required=false]");
        await Expect(Page).Not.ToMatchAriaSnapshotAsync("- textbox \"Optional\" [required]");
    }

    [UpstreamTest("AR-098 should snapshot link url and textbox value")]
    public async Task ShouldSnapshotLinkUrlAndTextboxValue()
    {
        await Page.SetContentAsync(@"
    <a href=""https://example.com/"">Link</a>
    <input title=""Input"" value=""hello"">
  ");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync()), new object[]
        {
            new { role = "link", name = "Link", url = "https://example.com/" },
            new { role = "textbox", name = "Input", text = "hello" },
        });
    }

    [UpstreamTest("AR-099 should snapshot text fragments in children")]
    public async Task ShouldSnapshotTextFragmentsInChildren()
    {
        await Page.SetContentAsync("<p>Hello <a href=\"/link\">world</a> again</p>");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync()), new[]
        {
            new
            {
                role = "paragraph",
                children = new object[]
                {
                    "Hello",
                    new { role = "link", name = "world", url = "/link" },
                    "again",
                },
            },
        });
    }

    [UpstreamTest("AR-100 should snapshot top-level text fragments as text nodes")]
    public async Task ShouldSnapshotTopLevelTextFragmentsAsTextNodes()
    {
        await Page.SetContentAsync("Hello <button>One</button> again");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync()), new object[]
        {
            new { role = "text", text = "Hello" },
            new { role = "button", name = "One" },
            new { role = "text", text = "again" },
        });
    }

    [UpstreamTest("AR-101 should generate refs in ai mode")]
    public async Task ShouldGenerateRefsInAiMode()
    {
        await Page.SetContentAsync(@"
    <button>One</button>
    <button>Two</button>
  ");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync(new() { Mode = AriaSnapshotMode.Ai })), new[]
        {
            new
            {
                role = "generic",
                active = true,
                @ref = "e1",
                children = new[]
                {
                    new { role = "button", name = "One", @ref = "e2" },
                    new { role = "button", name = "Two", @ref = "e3" },
                },
            },
        });
        await Expect(Page.GetByRef("e2")).ToHaveTextAsync("One");
    }

    [UpstreamTest("AR-102 should mark clickable elements with cursor in ai mode")]
    public async Task ShouldMarkClickableElementsWithCursorInAiMode()
    {
        await Page.SetContentAsync("<button style=\"cursor: pointer\">One</button>");
        var json = JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync(new() { Mode = AriaSnapshotMode.Ai }));
        var button = FindNode(json, node => node.GetProperty("role").GetString() == "button");
        Assert.That(button?.GetProperty("cursor").GetString(), Is.EqualTo("pointer"));
    }

    [UpstreamTest("AR-103 should snapshot iframes in ai mode")]
    public async Task ShouldSnapshotIframesInAiMode()
    {
        await Page.SetContentAsync(@"
    <h1>Hello</h1>
    <iframe srcdoc=""<button>In frame</button>""></iframe>
  ");
        var json = JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync(new() { Mode = AriaSnapshotMode.Ai }));
        var iframe = FindNode(json, node => node.GetProperty("role").GetString() == "iframe");
        Assert.That(iframe?.GetProperty("ref").GetString(), Is.Not.Empty);
        var button = FindNode(iframe.Value.GetProperty("children"), node => node.GetProperty("role").GetString() == "button");
        Assert.That(button?.GetProperty("name").GetString(), Is.EqualTo("In frame"));
        Assert.That(button?.GetProperty("ref").GetString(), Does.Match(@"^f\d+e\d+$"));
    }

    [UpstreamTest("AR-104 should limit depth")]
    public async Task ShouldLimitDepth()
    {
        await Page.SetContentAsync("<ul><li><button>One</button></li></ul>");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync(new() { Depth = 1 })), new[]
        {
            new { role = "list", children = new[] { new { role = "listitem" } } },
        });
    }

    [UpstreamTest("AR-105 should include boxes when requested")]
    public async Task ShouldIncludeBoxesWhenRequested()
    {
        await Page.SetContentAsync("<button>One</button>");
        var json = JsonSerializer.Deserialize<JsonElement>(await Page.AriaSnapshotJSONAsync(new() { Boxes = true }));
        var button = FindNode(json, node => node.GetProperty("role").GetString() == "button");
        ExpectToEqual(button?.GetProperty("box"), new { x = AnyNumber, y = AnyNumber, width = AnyNumber, height = AnyNumber });
        Assert.That(button.Value.GetProperty("box").GetProperty("width").GetDouble(), Is.GreaterThan(0));
        Assert.That(button.Value.GetProperty("box").GetProperty("height").GetDouble(), Is.GreaterThan(0));
    }

    [UpstreamTest("AR-106 should snapshot a locator")]
    public async Task ShouldSnapshotALocator()
    {
        await Page.SetContentAsync(@"
    <h1>title</h1>
    <ul>
      <li>one</li>
      <li>two</li>
    </ul>
  ");
        ExpectToEqual(JsonSerializer.Deserialize<JsonElement>(await Page.Locator("ul").AriaSnapshotJSONAsync()), new[]
        {
            new
            {
                role = "list",
                children = new[]
                {
                    new { role = "listitem", text = "one" },
                    new { role = "listitem", text = "two" },
                },
            },
        });
    }
}
