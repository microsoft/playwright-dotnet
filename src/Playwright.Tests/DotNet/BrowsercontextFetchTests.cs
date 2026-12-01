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

using System.Text.Json.Serialization;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>context.request</c> that upstream does not have.</summary>
public class BrowsercontextFetchTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldNotAllowFilePayloadsInFormParameter()
    {
        var file = new FilePayload()
        {
            Name = "f.js",
            MimeType = "text/javascript",
            Buffer = Array.Empty<byte>()
        };
        var formData = Context.APIRequest.CreateFormData();
        formData.Set("file", file);
        var exception = await ThrowsAsync<PlaywrightException>(() => Context.APIRequest.PostAsync(Server.EmptyPage, new() { Form = formData }));
        Assert.That(exception.Message, Does.Contain("Form requests don't support file payloads, use Multipart=formData instead."));
    }

    [DotNetTest]
    public async Task ShouldParseResponseJSONWhilePassingAType()
    {
        var response = await Context.APIRequest.GetAsync(Server.Prefix + "/simple.json");
        var json = await response.JsonAsync<SimpleObject>();
        Assert.That(json.Foo, Is.EqualTo("bar"));
    }

    private record SimpleObject
    {
        [JsonPropertyName("foo")]
        public string Foo { get; set; }
    }

    [DotNetTest]
    public async Task ShouldParseResponseJSONWhilePassingATypeWithSerializerOptions()
    {
        var response = await Context.APIRequest.GetAsync(Server.Prefix + "/simple.json");
        var json = await response.JsonAsync<SimpleObject>(new() { PropertyNameCaseInsensitive = true });
        Assert.That(json.Foo, Is.EqualTo("bar"));
    }
}
