/**
 * Copyright 2017 Google Inc. All rights reserved.
 * Modifications copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Page;

/// <summary>Port of tests/page/page-add-script-tag.spec.ts.</summary>
public class PageAddScriptTagTests : UpstreamPageTest
{
    [UpstreamTest("AT-001 should throw an error if no options are provided")]
    public async Task ShouldThrowAnErrorIfNoOptionsAreProvided()
    {
        Exception error = null;
        try
        {
            // .NET: page.addScriptTag('/injectedfile.js') upstream, a string in place of the options, under
            // @ts-ignore. The call without options is what .NET has without a 'url', 'path' or 'content'.
            await Page.AddScriptTagAsync();
        }
        catch (Exception e)
        {
            error = e;
        }
        Assert.That(error.Message, Does.Contain("Provide an object with a `url`, `path` or `content` property"));
    }

    [UpstreamTest("AT-002 should work with a url")]
    public async Task ShouldWorkWithAUrl()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var scriptHandle = await Page.AddScriptTagAsync(new() { Url = "/injectedfile.js" });
        Assert.That(scriptHandle.AsElement(), Is.Not.Null);
        Assert.That(await Page.EvaluateAsync<int>("() => window['__injected']"), Is.EqualTo(42));
    }

    [UpstreamTest("AT-003 should work with a url and type=module")]
    public async Task ShouldWorkWithAUrlAndTypeModule()
    {
        await Page.GotoAsync(Server.EmptyPage);
        await Page.AddScriptTagAsync(new() { Url = "/es6/es6import.js", Type = "module" });
        Assert.That(await Page.EvaluateAsync<int>("() => window['__es6injected']"), Is.EqualTo(42));
    }

    [UpstreamTest("AT-004 should work with a path and type=module")]
    public async Task ShouldWorkWithAPathAndTypeModule()
    {
        await Page.GotoAsync(Server.EmptyPage);
        await Page.AddScriptTagAsync(new() { Path = Asset("es6/es6pathimport.js"), Type = "module" });
        await Page.WaitForFunctionAsync("window.__es6injected");
        Assert.That(await Page.EvaluateAsync<int>("() => window['__es6injected']"), Is.EqualTo(42));
    }

    [UpstreamTest("AT-005 should work with a content and type=module")]
    public async Task ShouldWorkWithAContentAndTypeModule()
    {
        await Page.GotoAsync(Server.EmptyPage);
        await Page.AddScriptTagAsync(new() { Content = "import num from '/es6/es6module.js';window.__es6injected = num;", Type = "module" });
        await Page.WaitForFunctionAsync("window.__es6injected");
        Assert.That(await Page.EvaluateAsync<int>("() => window['__es6injected']"), Is.EqualTo(42));
    }

    [UpstreamTest("AT-006 should throw an error if loading from url fail")]
    public async Task ShouldThrowAnErrorIfLoadingFromUrlFail()
    {
        await Page.GotoAsync(Server.EmptyPage);
        Exception error = null;
        try
        {
            await Page.AddScriptTagAsync(new() { Url = "/nonexistfile.js" });
        }
        catch (Exception e)
        {
            error = e;
        }
        Assert.That(error, Is.Not.Null);
    }

    [UpstreamTest("AT-007 should work with a path")]
    public async Task ShouldWorkWithAPath()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var scriptHandle = await Page.AddScriptTagAsync(new() { Path = Asset("injectedfile.js") });
        Assert.That(scriptHandle.AsElement(), Is.Not.Null);
        Assert.That(await Page.EvaluateAsync<int>("() => window['__injected']"), Is.EqualTo(42));
    }

    [UpstreamTest("AT-008 should include sourceURL when path is provided")]
    public async Task ShouldIncludeSourceURLWhenPathIsProvided()
    {
        Info.Skip(BrowserName == "webkit");

        await Page.GotoAsync(Server.EmptyPage);
        await Page.AddScriptTagAsync(new() { Path = Asset("injectedfile.js") });
        var result = await Page.EvaluateAsync<string>("() => window['__injectedError'].stack");
        Assert.That(result, Does.Contain(Path.Combine("assets", "injectedfile.js")));
    }

    [UpstreamTest("AT-009 should work with content")]
    public async Task ShouldWorkWithContent()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var scriptHandle = await Page.AddScriptTagAsync(new() { Content = "window[\"__injected\"] = 35;" });
        Assert.That(scriptHandle.AsElement(), Is.Not.Null);
        Assert.That(await Page.EvaluateAsync<int>("() => window['__injected']"), Is.EqualTo(35));
    }

    [UpstreamTest("AT-010 should throw when added with content to the CSP page")]
    public async Task ShouldThrowWhenAddedWithContentToTheCSPPage()
    {
        // Firefox fires onload for blocked script before it issues the CSP console error.
        await Page.GotoAsync(Server.Prefix + "/csp.html");
        Exception error = null;
        error = await Catch(() => Page.AddScriptTagAsync(new() { Content = "window[\"__injected\"] = 35;" }));
        Assert.That(error.Message, Does.Match("Content[- ]Security[- ]Policy"));
    }

    [UpstreamTest("AT-011 should throw when added with URL to the CSP page")]
    public async Task ShouldThrowWhenAddedWithURLToTheCSPPage()
    {
        Info.Skip(IsAndroid, "No cross-process on Android");

        await Page.GotoAsync(Server.Prefix + "/csp.html");
        Exception error = null;
        error = await Catch(() => Page.AddScriptTagAsync(new() { Url = Server.CrossProcessPrefix + "/injectedfile.js" }));
        Assert.That(error.Message, Does.Match("Content[- ]Security[- ]Policy"));
    }

    [UpstreamTest("AT-012 should throw a nice error when the request fails")]
    public async Task ShouldThrowANiceErrorWhenTheRequestFails()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var url = Server.Prefix + "/this_does_not_exist.js";
        var error = await Catch(() => Page.AddScriptTagAsync(new() { Url = url }));
        Assert.That(error.Message, Does.Contain(url));
    }

    [UpstreamTest("AT-021 should ignore unrelated CSP errors when added with URL")]
    public async Task ShouldIgnoreUnrelatedCSPErrorsWhenAddedWithURL()
    {
        Server.SetCSP("/empty.html", "connect-src 'none'");
        await Page.GotoAsync(Server.EmptyPage);
        Server.SetRoute("/slow", async (request, response) =>
        {
            await Page.EvaluateAsync("() => fetch('/blocked').catch(() => {})");
            response.SetHeader("Content-Type", "text/javascript");
            response.End("window['__injected'] = 35;");
        });
        await Page.AddScriptTagAsync(new() { Url = "/slow" });
        Assert.That(await Page.EvaluateAsync<int>("() => window['__injected']"), Is.EqualTo(35));
    }

    [UpstreamTest("AT-022 should ignore CSP errors caused by the added content")]
    public async Task ShouldIgnoreCSPErrorsCausedByTheAddedContent()
    {
        Server.SetCSP("/empty.html", "connect-src 'none'");
        await Page.GotoAsync(Server.EmptyPage);
        await Page.AddScriptTagAsync(new() { Content = "fetch('/blocked').catch(() => {}); window['__injected'] = 35;" });
        Assert.That(await Page.EvaluateAsync<int>("() => window['__injected']"), Is.EqualTo(35));
    }

    [UpstreamTest("AT-023 should not throw when the added content navigates the page")]
    public async Task ShouldNotThrowWhenTheAddedContentNavigatesThePage()
    {
        await Page.GotoAsync(Server.EmptyPage);
        await Page.AddScriptTagAsync(new() { Content = "location.href = '/title.html'" });
        await Page.WaitForURLAsync("**/title.html");
    }
}
