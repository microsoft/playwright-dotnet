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

using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>playwright.request</c> that upstream does not have.</summary>
public class GlobalFetchTests : UpstreamPlaywrightTest
{
    [DotNetTest]
    public async Task ShouldNotModifyRequestMethodInOptions()
    {
        var request = await RequestFixture();
        Server.SetRoute("/echo", (req, res) => res.End(req.Method));
        var options = new APIRequestContextOptions();
        {
            var response = await request.FetchAsync(Server.Prefix + "/echo", options);
            await Expect(response).ToBeOKAsync();
            Assert.That(await response.TextAsync(), Is.EqualTo("GET"));
            Assert.That(options.Method, Is.Null);
        }
        {
            var response = await request.DeleteAsync(Server.Prefix + "/echo", options);
            await Expect(response).ToBeOKAsync();
            Assert.That(await response.TextAsync(), Is.EqualTo("DELETE"));
            Assert.That(options.Method, Is.Null);
        }
        {
            var response = await request.PutAsync(Server.Prefix + "/echo", options);
            await Expect(response).ToBeOKAsync();
            Assert.That(await response.TextAsync(), Is.EqualTo("PUT"));
            Assert.That(options.Method, Is.Null);
        }
    }

    [DotNetTest]
    public async Task ShouldSerializeNullValuesInJSON()
    {
        var request = await RequestFixture();
        Server.SetRoute("/echo", async (req, res) => res.End(await req.PostBody));
        var response = await request.PostAsync(Server.Prefix + "/echo", new() { DataObject = new { foo = (object)null } });
        await Expect(response).ToBeOKAsync();
        Assert.That(await response.TextAsync(), Is.EqualTo("{\"foo\":null}"));
    }

    [DotNetTest]
    public async Task ShouldSerializeDataObjectInCamelCaseWithEnumsAsStrings()
    {
        var request = await RequestFixture();
        Server.SetRoute("/echo", async (req, res) => res.End(await req.PostBody));
        var response = await request.PostAsync(Server.Prefix + "/echo", new() { DataObject = new { FirstName = "John", Scheme = ColorScheme.NoPreference, Nested = new { Media = (Media?)Media.Print } } });
        Assert.That(await response.TextAsync(), Is.EqualTo("{\"firstName\":\"John\",\"scheme\":\"no-preference\",\"nested\":{\"media\":\"print\"}}"));
    }

    [DotNetTest]
    public async Task ShouldThrowWhenTwoKindsOfDataAreSet()
    {
        var request = await RequestFixture();
        var exception = await ThrowsAsync<PlaywrightException>(() => request.PostAsync(Server.EmptyPage, new() { DataByte = new byte[] { 1 }, DataObject = new { a = 1 } }));
        Assert.That(exception.Message, Does.Contain("Only one of 'Data', 'Form' or 'Multipart' can be specified"));
    }
}
