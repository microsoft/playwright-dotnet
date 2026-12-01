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

/// <summary>Tests of the boolean matchers that upstream does not have.</summary>
public class ExpectBooleanTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task NotToBeOKShouldFail()
    {
        var response = await Page.APIRequest.GetAsync(Server.EmptyPage);
        var exception = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(response).Not.ToBeOKAsync());
        Assert.That(exception.Message, Does.Contain("Expect(response).Not.ToBeOKAsync() failed"));
    }

    // EX-068 passes a page to toBeOK() through "as any"; what .NET can pass in its place is null.
    [DotNetTest]
    public async Task ToBeFailWithInvalidArgument()
    {
        IAPIResponse response = null;
        await ThrowsAsync<ArgumentNullException>(() => Expect(response).ToBeOKAsync());
        Assert.Throws<ArgumentNullException>(() => Expect(response));
    }
}
