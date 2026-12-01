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

using System.Text;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>route.fulfill()</c> that upstream does not have.</summary>
public class PageRequestFulfillTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldSetContentLengthFromBodyBytes()
    {
        byte[] bodyBytes = Encoding.UTF8.GetBytes("1234567890");

        await Page.RouteAsync("**/bytes", async route =>
        {
            await route.FulfillAsync(new()
            {
                ContentType = "text/plain",
                BodyBytes = bodyBytes,
            });
        });

        int[] lengths = await Page.EvaluateAsync<int[]>(@"async url => {
            const response = await fetch(url);
            const contentLengthHeader = Number(response.headers.get('content-length'));
            const body = await response.arrayBuffer();
            return [contentLengthHeader, body.byteLength];
        }", Server.Prefix + "/bytes");

        Assert.That(lengths[0], Is.EqualTo(bodyBytes.Length));
        Assert.That(lengths[1], Is.EqualTo(bodyBytes.Length));
    }

    [DotNetTest]
    public async Task ShouldFulfillJsonWithTheNamesOfTheObject()
    {
        await Page.RouteAsync("**/*", route => route.FulfillAsync(new() { Json = new { Id = 1, firstName = "John", Scheme = ColorScheme.Dark, Missing = (string)null } }));
        await Page.GotoAsync(Server.EmptyPage);
        Assert.That(await Page.EvaluateAsync<string>("() => document.body.textContent"), Is.EqualTo("{\"Id\":1,\"firstName\":\"John\",\"Scheme\":1,\"Missing\":null}"));
    }
}
