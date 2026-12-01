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

using Microsoft.Playwright.Impl;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of the matching of a url that upstream does not have.</summary>
public class InterceptionTests
{
    // See https://github.com/microsoft/playwright-dotnet/issues/3433
    [DotNetTest]
    public void ShouldReplaceOnlyTheSchemeOfAWebSocketBaseURL()
    {
        Assert.That(UrlMatch.ToWebSocketBaseUrl("http://app/proxy?to=http://api"), Is.EqualTo("ws://app/proxy?to=http://api"));
        Assert.That(UrlMatch.ToWebSocketBaseUrl("https://app/proxy?to=https://api"), Is.EqualTo("wss://app/proxy?to=https://api"));

        // A base URL that has another URL in its path still matches a relative glob.
        Assert.That(UrlMatch.UrlMatches("http://app/proxy/http://api/", "ws://app/proxy/http://api/socket", new() { Glob = "./socket" }, true), Is.True);
    }
}
