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
using System.Text.Json.Nodes;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of a CDP session that upstream does not have.</summary>
public class SessionTests : UpstreamPageTest
{
    [SetUp]
    public void Skip() => Info.Skip(BrowserName != "chromium");

    [DotNetTest]
    public async Task ShouldRemoveEventListeners()
    {
        var client = await Page.Context.NewCDPSessionAsync(Page);
        await client.SendAsync("Network.enable");

        var events = new List<object>();
        client.Event("Network.requestWillBeSent").OnEvent += eventHandler;
        client.Event("Network.requestWillBeSent").OnEvent += eventHandler;

        await Page.GotoAsync(Server.EmptyPage);
        Assert.That(events.Count, Is.EqualTo(2));

        client.Event("Network.requestWillBeSent").OnEvent -= eventHandler;
        events.Clear();

        await Page.GotoAsync(Server.EmptyPage);
        Assert.That(events.Count, Is.EqualTo(1));

        void eventHandler(object sender, JsonElement? eventArgs) => events.Add(eventArgs);
    }

    [DotNetTest]
    public async Task ShouldSendNestedParamsInCamelCaseWithEnumsAsStrings()
    {
        var client = await Page.Context.NewCDPSessionAsync(Page);
        var response = await client.SendAsync("Runtime.evaluate", new Dictionary<string, object>
        {
            ["expression"] = "1 + 2",
            ["returnByValue"] = true,
            ["serializationOptions"] = new SerializationOptions { Serialization = Serialization.Json, MaxDepth = null },
        });
        Assert.That((int)response.Value.Deserialize<JsonNode>()["result"]["value"], Is.EqualTo(3));
    }

    private enum Serialization
    {
        [System.Runtime.Serialization.EnumMember(Value = "json")]
        Json,
    }

    private class SerializationOptions
    {
        public Serialization Serialization { get; set; }

        public int? MaxDepth { get; set; }
    }
}
