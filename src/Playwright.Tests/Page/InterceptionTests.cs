/**
 * Copyright 2018 Google Inc. All rights reserved.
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

using System.Text.RegularExpressions;
using Microsoft.Playwright.Impl;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Page;

/// <summary>Port of tests/page/interception.spec.ts.</summary>
public class InterceptionTests : UpstreamPageTest
{
    [UpstreamTest("RO-151 should work with navigation @smoke")]
    public async Task ShouldWorkWithNavigation()
    {
        var requests = new Dictionary<string, IRequest>();
        await Page.RouteAsync("**/*", route =>
        {
            requests[route.Request.Url.Split('/').Last()] = route.Request;
            IgnoreErrors(route.ContinueAsync());
        });
        Server.SetRedirect("/rrredirect", "/frames/one-frame.html");
        await Page.GotoAsync(Server.Prefix + "/rrredirect");
        Assert.That(requests["rrredirect"].IsNavigationRequest, Is.EqualTo(true));
        Assert.That(requests["frame.html"].IsNavigationRequest, Is.EqualTo(true));
        Assert.That(requests["script.js"].IsNavigationRequest, Is.EqualTo(false));
        Assert.That(requests["style.css"].IsNavigationRequest, Is.EqualTo(false));
    }

    [UpstreamTest("RO-152 should intercept after a service worker")]
    public async Task ShouldInterceptAfterAServiceWorker()
    {
        Info.Skip(IsAndroid);

        await Page.GotoAsync(Server.Prefix + "/serviceworkers/fetchdummy/sw.html");
        await Page.EvaluateAsync("() => window['activationPromise']");

        // Sanity check.
        var swResponse = await Page.EvaluateAsync<string>("() => window['fetchDummy']('foo')");
        Assert.That(swResponse, Is.EqualTo("responseFromServiceWorker:foo"));

        await Page.RouteAsync("**/foo", route =>
        {
            var slash = route.Request.Url.LastIndexOf('/');
            var name = route.Request.Url.Substring(slash + 1);
            IgnoreErrors(route.FulfillAsync(new()
            {
                Status = 200,
                ContentType = "text/css",
                Body = "responseFromInterception:" + name,
            }));
        });

        // Page route is applied after service worker fetch event.
        var swResponse2 = await Page.EvaluateAsync<string>("() => window['fetchDummy']('foo')");
        Assert.That(swResponse2, Is.EqualTo("responseFromServiceWorker:foo"));

        // Frozen WebKit predates the header preservation fix.
        if (!IsFrozenWebkit)
        {
            var headers = new Dictionary<string, string>
            {
                ["cache-control"] = "max-age=12345",
                ["accept-language"] = "fr-CH",
                ["accept"] = "application/custom",
            };
            var receivedHeaders = await Page.EvaluateAsync<object>(@"async headers => {
      const response = await fetch('headers', { headers });
      return response.json();
    }", headers);
            // .NET: expect(receivedHeaders).toMatchObject(headers)
            ExpectToEqual(receivedHeaders, ObjectContaining(headers));
        }

        // Page route is not applied to service worker initiated fetch.
        var nonInterceptedResponse = await Page.EvaluateAsync<string>("() => window['fetchDummy']('passthrough')");
        Assert.That(nonInterceptedResponse, Is.EqualTo("FAILURE: Not Found"));

        // Firefox/Juggler does not want to fetch the redirect for some reason.
        if (BrowserName != "firefox" || IsBidi)
        {
            // Page route is not applied to service worker initiated fetch with redirect.
            Server.SetRedirect("/serviceworkers/fetchdummy/passthrough", "/simple.json");
            var redirectedResponse = await Page.EvaluateAsync<string>("() => window['fetchDummy']('passthrough')");
            Assert.That(redirectedResponse, Is.EqualTo("{\"foo\": \"bar\"}\n"));
        }
    }

    [UpstreamTest("RO-153 should work with glob")]
    public void ShouldWorkWithGlob()
    {
        // .NET: globToRegexPattern() and urlMatches() of the client are UrlMatch.GlobToRegexPattern() and
        // UrlMatch.UrlMatches(), which are internal.
        Regex globToRegex(string glob)
        {
            return new Regex(UrlMatch.GlobToRegexPattern(glob));
        }
        bool urlMatches(string baseURL, string urlString, string match) => UrlMatch.UrlMatches(baseURL, urlString, new() { Glob = match });
        Assert.That(globToRegex("**/*.js").IsMatch("https://localhost:8080/foo.js"), Is.True);
        Assert.That(globToRegex("**/*.css").IsMatch("https://localhost:8080/foo.js"), Is.False);
        Assert.That(globToRegex("*.js").IsMatch("https://localhost:8080/foo.js"), Is.False);
        Assert.That(globToRegex("https://**/*.js").IsMatch("https://localhost:8080/foo.js"), Is.True);
        Assert.That(globToRegex("http://localhost:8080/simple/path.js").IsMatch("http://localhost:8080/simple/path.js"), Is.True);
        Assert.That(globToRegex("**/{a,b}.js").IsMatch("https://localhost:8080/a.js"), Is.True);
        Assert.That(globToRegex("**/{a,b}.js").IsMatch("https://localhost:8080/b.js"), Is.True);
        Assert.That(globToRegex("**/{a,b}.js").IsMatch("https://localhost:8080/c.js"), Is.False);

        Assert.That(globToRegex("**/*.{png,jpg,jpeg}").IsMatch("https://localhost:8080/c.jpg"), Is.True);
        Assert.That(globToRegex("**/*.{png,jpg,jpeg}").IsMatch("https://localhost:8080/c.jpeg"), Is.True);
        Assert.That(globToRegex("**/*.{png,jpg,jpeg}").IsMatch("https://localhost:8080/c.png"), Is.True);
        Assert.That(globToRegex("**/*.{png,jpg,jpeg}").IsMatch("https://localhost:8080/c.css"), Is.False);
        Assert.That(globToRegex("foo*").IsMatch("foo.js"), Is.True);
        Assert.That(globToRegex("foo*").IsMatch("foo/bar.js"), Is.False);
        Assert.That(globToRegex("http://localhost:3000/signin-oidc*").IsMatch("http://localhost:3000/signin-oidc/foo"), Is.False);
        Assert.That(globToRegex("http://localhost:3000/signin-oidc*").IsMatch("http://localhost:3000/signin-oidcnice"), Is.True);

        Assert.That(globToRegex("**/*.js").IsMatch("/foo.js"), Is.True);
        Assert.That(globToRegex("asd/**.js").IsMatch("/foo.js"), Is.False);
        Assert.That(globToRegex("**/*.js").IsMatch("bar_foo.js"), Is.False);

        // range [] is NOT supported
        Assert.That(globToRegex("**/api/v[0-9]").IsMatch("http://example.com/api/v[0-9]"), Is.True);
        Assert.That(globToRegex("**/api/v[0-9]").IsMatch("http://example.com/api/version"), Is.False);

        // query params
        Assert.That(globToRegex("**/api\\?param").IsMatch("http://example.com/api?param"), Is.True);
        Assert.That(globToRegex("**/api\\?param").IsMatch("http://example.com/api-param"), Is.False);
        Assert.That(globToRegex("**/three-columns/settings.html\\?**id=settings-**").IsMatch("http://mydomain:8080/blah/blah/three-columns/settings.html?id=settings-e3c58efe-02e9-44b0-97ac-dd138100cf7c&blah"), Is.True);

        Assert.That(globToRegex("\\?").ToString(), Is.EqualTo(@"^\?$"));
        Assert.That(globToRegex("\\").ToString(), Is.EqualTo(@"^\\$"));
        Assert.That(globToRegex("\\\\").ToString(), Is.EqualTo(@"^\\$"));
        Assert.That(globToRegex("\\[").ToString(), Is.EqualTo(@"^\[$"));
        Assert.That(globToRegex("[a-z]").ToString(), Is.EqualTo(@"^\[a-z\]$"));
        Assert.That(globToRegex("$^+.\\*()|\\?\\{\\}\\[\\]").ToString(), Is.EqualTo(@"^\$(?:\^|%5E)\+\.\*\(\)\|\?(?:\{|%7B)(?:\}|%7D)\[\]$"));

        Assert.That(urlMatches(null, "http://playwright.dev/", "http://playwright.dev"), Is.True);
        Assert.That(urlMatches(null, "http://playwright.dev/?a=b", "http://playwright.dev?a=b"), Is.True);
        Assert.That(urlMatches(null, "http://playwright.dev/", "h*://playwright.dev"), Is.True);
        Assert.That(urlMatches(null, "http://api.playwright.dev/?x=y", "http://*.playwright.dev?x=y"), Is.True);
        Assert.That(urlMatches(null, "http://playwright.dev/foo/bar", "**/foo/**"), Is.True);
        Assert.That(urlMatches("http://playwright.dev", "http://playwright.dev/?x=y", "?x=y"), Is.True);
        Assert.That(urlMatches("http://playwright.dev/foo/", "http://playwright.dev/foo/bar?x=y", "./bar?x=y"), Is.True);

        // '$$', '$&', '$`' and "$'" are special in String.prototype.replace with a string argument.
        Assert.That(urlMatches(null, "http://playwright.dev/foo$$bar", "http://playwright.dev/foo$$bar"), Is.True);
        Assert.That(urlMatches(null, "http://playwright.dev/a$&b", "http://playwright.dev/a$&b"), Is.True);
        Assert.That(urlMatches("http://playwright.dev", "http://playwright.dev/p$$q", "./p$$q"), Is.True);

        // Case insensitive matching
        Assert.That(urlMatches(null, "https://playwright.dev/fooBAR", "HtTpS://pLaYwRiGhT.dEv/fooBAR"), Is.True);
        Assert.That(urlMatches("http://ignored", "https://playwright.dev/fooBAR", "HtTpS://pLaYwRiGhT.dEv/fooBAR"), Is.True);
        // Path and search query are case-sensitive
        Assert.That(urlMatches(null, "https://playwright.dev/foobar", "https://playwright.dev/fooBAR"), Is.False);
        Assert.That(urlMatches(null, "https://playwright.dev/foobar?a=b", "https://playwright.dev/foobar?A=B"), Is.False);

        // Literal globs are normalized through new URL(), so explicit default ports,
        // percent-encoding and IDN hosts match request.url() which is already normalized.
        Assert.That(urlMatches(null, "http://example.com/path", "http://example.com:80/path"), Is.True);
        Assert.That(urlMatches(null, "https://example.com/path", "https://example.com:443/path"), Is.True);
        Assert.That(urlMatches(null, "http://example.com:8080/path", "http://example.com:8080/path"), Is.True);
        Assert.That(urlMatches(null, "http://localhost/", "http://localhost:80/**"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/foo%20bar", "http://example.com/foo bar"), Is.True);
        Assert.That(urlMatches(null, "http://xn--mnchen-3ya.de/", "http://münchen.de/"), Is.True);
        // https://github.com/microsoft/playwright/issues/44650
        Assert.That(urlMatches(null, "http://example.com/caf%C3%A9-noir", "http://example.com/caf\u00e9-*"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/search?q=caf%C3%A9", "http://example.com/search?q=caf\u00e9"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/search?q=red%20shoes", "**/search?q=red shoes"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/%D0%BA%D0%BD%D0%B8%D0%B3%D0%B8/1", "**/\u043a\u043d\u0438\u0433\u0438/*"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/%F0%9F%98%80/1", "**/\U0001f600/*"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/caf%C3%A9", "**/{caf\u00e9,tea}"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/search?q=cafe", "**/search?q=caf\u00e9"), Is.False);
        Assert.That(urlMatches(null, "data:text/html,hello world", "**hello world"), Is.True);

        Assert.That(urlMatches(null, "http://example.com/a%5Ebfoo", "**/a^b*"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/a%5E%60%7Bb%7Dfoo", "**/a^`\\{b\\}*"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/a^`{b}foo", "**/a^`\\{b\\}*"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/a%5E%60%7Bb%7Dfoo", "http://example.com/a^`\\{b\\}*"), Is.True);
        Assert.That(urlMatches(null, "http://example.com/a%5E%60%7Bc%7Dfoo", "**/a^`\\{b\\}*"), Is.False);

        Assert.That(urlMatches(null, "https://localhost:3000/?a=b", "**/?a=b"), Is.True);
        Assert.That(urlMatches(null, "https://localhost:3000/?a=b", "**?a=b"), Is.True);
        Assert.That(urlMatches(null, "https://localhost:3000/?a=b", "**=b"), Is.True);

        // Custom schema.
        Assert.That(urlMatches(null, "my.custom.protocol://foo", "my.custom.protocol://**"), Is.True);
        Assert.That(urlMatches(null, "my.p://foo", "my.{p,y}://**"), Is.False);
        Assert.That(urlMatches(null, "my.p://foo/", "my.{p,y}://**"), Is.True);
        Assert.That(urlMatches(null, "file:///foo/", "f*e://**"), Is.True);

        // This is not supported, we treat ? as a query separator.
        Assert.That(globToRegex("http://localhost:8080/?imple/path.js").IsMatch("http://localhost:8080/Simple/path.js"), Is.False);
        Assert.That(urlMatches(null, "http://playwright.dev/", "http://playwright.?ev"), Is.False);
        Assert.That(urlMatches(null, "http://playwright./?ev", "http://playwright.?ev"), Is.True);
        Assert.That(urlMatches(null, "http://playwright.dev/foo", "http://playwright.dev/f??"), Is.False);
        Assert.That(urlMatches(null, "http://playwright.dev/f??", "http://playwright.dev/f??"), Is.True);
        Assert.That(urlMatches(null, "http://playwright.dev/?x=y", "http://playwright.dev\\?x=y"), Is.True);
        Assert.That(urlMatches(null, "http://playwright.dev/?x=y", "http://playwright.dev/\\?x=y"), Is.True);
        Assert.That(urlMatches("http://playwright.dev/foo", "http://playwright.dev/foo?bar", "?bar"), Is.True);
        Assert.That(urlMatches("http://playwright.dev/foo", "http://playwright.dev/foo?bar", "\\\\?bar"), Is.True);
        Assert.That(urlMatches("http://first.host/", "http://second.host/foo", "**/foo"), Is.True);
        Assert.That(urlMatches("http://playwright.dev/", "http://localhost/", "*//localhost/"), Is.True);

        // /**/ should match /.
        Assert.That(urlMatches(null, "https://foo/bar.js", "https://foo/**/bar.js"), Is.True);
        Assert.That(urlMatches(null, "https://foo/bar.js", "https://foo/**/**/bar.js"), Is.True);

        var customPrefixes = new[] { "about", "data", "chrome", "edge", "file" };
        foreach (var prefix in customPrefixes)
        {
            Assert.That(urlMatches("http://playwright.dev/", $"{prefix}:blank", $"{prefix}:blank"), Is.True);
            Assert.That(urlMatches("http://playwright.dev/", $"{prefix}:blank", $"http://playwright.dev/"), Is.False);
            Assert.That(urlMatches(null, $"{prefix}:blank", $"{prefix}:blank"), Is.True);
            Assert.That(urlMatches(null, $"{prefix}:blank", $"{prefix}:*"), Is.True);
            Assert.That(urlMatches(null, $"not{prefix}:blank", $"{prefix}:*"), Is.False);
        }

    }

    [UpstreamTest("RO-154 should throw on unbalanced glob braces")]
    public void ShouldThrowOnUnbalancedGlobBraces()
    {
        // .NET: globToRegexPattern() of the client is UrlMatch.GlobToRegexPattern(), which is internal.
        Assert.That(Assert.Throws<PlaywrightException>(() => UrlMatch.GlobToRegexPattern("{foo")).Message, Does.Contain("Invalid glob pattern \"{foo\": unmatched '{'"));
        Assert.That(Assert.Throws<PlaywrightException>(() => UrlMatch.GlobToRegexPattern("}foo")).Message, Does.Contain("Invalid glob pattern \"}foo\": unmatched '}'"));
        Assert.That(Assert.Throws<PlaywrightException>(() => UrlMatch.GlobToRegexPattern("http://*/foo{")).Message, Does.Contain("unmatched '{'"));
        Assert.That(Assert.Throws<PlaywrightException>(() => UrlMatch.GlobToRegexPattern("**/*.png?{")).Message, Does.Contain("unmatched '{'"));
        Assert.That(Assert.Throws<PlaywrightException>(() => UrlMatch.GlobToRegexPattern("https://example.com/{a")).Message, Does.Contain("unmatched '{'"));
        Assert.That(Assert.Throws<PlaywrightException>(() => UrlMatch.GlobToRegexPattern("{{foo}")).Message, Does.Contain("nested '{' is not supported"));
        // Escaped braces remain literal and must not throw.
        Assert.DoesNotThrow(() => UrlMatch.GlobToRegexPattern("\\{foo"));
        Assert.DoesNotThrow(() => UrlMatch.GlobToRegexPattern("foo\\}"));
    }

    [UpstreamTest("RO-155 should throw on page.route with invalid glob")]
    public async Task ShouldThrowOnPageRouteWithInvalidGlob()
    {
        var error = await ThrowsAsync<PlaywrightException>(() => Page.RouteAsync("http://*/foo{", route => route.ContinueAsync()));
        Assert.That(error.Message, Does.Contain("unmatched '{'"));
    }

    [UpstreamTest("RO-156 should intercept by glob")]
    public async Task ShouldInterceptByGlob()
    {
        Info.Skip(IsAndroid);

        await Page.GotoAsync(Server.EmptyPage);
        await Page.RouteAsync("http://localhos**?*oo", async route =>
        {
            await route.FulfillAsync(new()
            {
                Status = 200,
                Body = "intercepted",
            });
        });
        var result = await Page.EvaluateAsync<string>("url => fetch(url).then(r => r.text())", Server.Prefix + "/?foo");
        Assert.That(result, Is.EqualTo("intercepted"));
    }

    [UpstreamTest("RO-157 should intercept network activity from worker")]
    public async Task ShouldInterceptNetworkActivityFromWorker()
    {
        Info.Skip(IsAndroid);

        await Page.GotoAsync(Server.EmptyPage);
        Server.SetRoute("/data_for_worker", (req, res) => res.End("failed to intercept"));
        var url = Server.Prefix + "/data_for_worker";
        await Page.RouteAsync(url, route =>
        {
            IgnoreErrors(route.FulfillAsync(new()
            {
                Status = 200,
                Body = "intercepted",
            }));
        });
        var (msg, _) = await PromiseAll(
            Page.WaitForConsoleMessageAsync(),
            Page.EvaluateAsync(@"url => new Worker(URL.createObjectURL(new Blob([`
      fetch(""${url}"").then(response => response.text()).then(console.log);
    `], { type: 'application/javascript' })))", url));
        Assert.That(msg.Text, Is.EqualTo("intercepted"));
    }

    [UpstreamTest("RO-158 should intercept worker requests when enabled after worker creation")]
    public async Task ShouldInterceptWorkerRequestsWhenEnabledAfterWorkerCreation()
    {
        Info.Skip(IsAndroid);
        Info.Skip(BrowserName == "chromium" && BrowserMajorVersion < 130, "fixed in Chromium 130");

        await Page.GotoAsync(Server.EmptyPage);
        Server.SetRoute("/data_for_worker", (req, res) => res.End("failed to intercept"));
        var url = Server.Prefix + "/data_for_worker";
        await PromiseAll(
            Page.WaitForWorkerAsync(),
            Page.EvaluateAsync(@"url => {
      window.w = new Worker(URL.createObjectURL(new Blob([`
        onmessage = function(e) {
          fetch(""${url}"").then(response => response.text()).then(console.log);
        };
      `], { type: 'application/javascript' })));
    }", url));
        // Install the route **after** the worker has been created.
        await Page.RouteAsync(url, route =>
        {
            IgnoreErrors(route.FulfillAsync(new()
            {
                Status = 200,
                Body = "intercepted",
            }));
        });
        var (msg, _) = await PromiseAll(
            Page.WaitForConsoleMessageAsync(),
            Page.EvaluateAsync("() => window.w.postMessage('')"));
        Assert.That(msg.Text, Is.EqualTo("intercepted"));
    }

    [UpstreamTest("RO-159 should intercept network activity from worker 2")]
    public async Task ShouldInterceptNetworkActivityFromWorker2()
    {
        Info.Skip(IsAndroid);

        var url = Server.Prefix + "/worker/worker.js";
        await Page.RouteAsync(url, route =>
        {
            IgnoreErrors(route.FulfillAsync(new()
            {
                Status = 200,
                Body = "console.log(\"intercepted\");",
                ContentType = "application/javascript",
            }));
        });
        var (msg, _) = await PromiseAll(
            Page.WaitForConsoleMessageAsync(),
            Page.GotoAsync(Server.Prefix + "/worker/worker.html"));
        Assert.That(msg.Text, Is.EqualTo("intercepted"));
    }

    [UpstreamTest("RO-162 should not break remote worker importScripts")]
    public async Task ShouldNotBreakRemoteWorkerImportScripts()
    {
        await Page.RouteAsync("**", async route =>
        {
            await route.ContinueAsync();
        });
        await Page.GotoAsync(Server.Prefix + "/worker/worker-http-import.html");
        await Page.WaitForSelectorAsync("#status:has-text('finished')");
    }

    [UpstreamTest("RO-163 should disable memory cache when intercepting")]
    public async Task ShouldDisableMemoryCacheWhenIntercepting()
    {
        var interceted = 0;
        await Page.RouteAsync("**/page.html", route =>
        {
            ++interceted;
            IgnoreErrors(route.FulfillAsync(new()
            {
                Body = "success",
            }));
        });
        await Page.GotoAsync(Server.Prefix + "/page.html");
        Assert.That(await Page.Locator("body").TextContentAsync(), Does.Contain("success"));
        await Page.GotoAsync(Server.EmptyPage);
        await Expect(Page).ToHaveURLAsync(Server.EmptyPage);
        Assert.That(interceted, Is.EqualTo(1));
        await Page.GoBackAsync();
        await Expect(Page).ToHaveURLAsync(Server.Prefix + "/page.html");
        Assert.That(interceted, Is.EqualTo(2));
    }

    [UpstreamTest("RO-164 should intercept blob url requests")]
    public async Task ShouldInterceptBlobUrlRequests()
    {
        Info.Skip(BrowserName != "webkit");
        await Page.GotoAsync(Server.EmptyPage);
        await Page.RouteAsync("**/*", route =>
        {
            IgnoreErrors(route.FulfillAsync(new()
            {
                Status = 200,
                Body = "intercepted",
            }));
        });
        Page.Console += (_, msg) =>
        {
            // console.log(msg.text())
        };
        var response = await Page.EvaluateAsync<string>(@"async () => {
    const blobUrl = URL.createObjectURL(new Blob(['failed to intercept'], { type: 'text/plain' }));
    return await fetch(blobUrl).then(response => response.text());
  }");
        Assert.That(response, Is.EqualTo("intercepted"));
    }
}
