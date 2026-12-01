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

using System.Dynamic;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of the arguments of <c>page.evaluate()</c> that upstream does not have.</summary>
public class PageEvaluateHandleTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldBeAbleToSerializeCircularDataStructures()
    {
        {
            // ExpandoObject
            dynamic a = new ExpandoObject();
            a.b = a;
            var wasCorrectlySerialized = await Page.EvaluateAsync<bool>("a => a.b === a", a);
            Assert.That(wasCorrectlySerialized, Is.True);
        }
        {
            // objects
            var a = new Dictionary<string, object>();
            a["b"] = a;
            var wasCorrectlySerialized = await Page.EvaluateAsync<bool>("a => a.b === a", a);
            Assert.That(wasCorrectlySerialized, Is.True);
        }

        {
            // lists
            var a = new List<object>();
            a.Add(a);
            var wasCorrectlySerialized = await Page.EvaluateAsync<bool>("a => window.a = a.length === 1 && a[0] && a[0] === a", a);
            Assert.That(wasCorrectlySerialized, Is.True);
        }
    }
}
