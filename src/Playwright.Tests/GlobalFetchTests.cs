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

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Tests;

public class GlobalFetchTests : PlaywrightTestEx
{
    [PlaywrightTest("global-fetch.spec.ts", "should work")]
    public async Task ShouldWork()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var methodsToTest = new[] { "fetch", "delete", "get", "head", "patch", "post", "put" };
        var url = Server.Prefix + "/simple.json";
        foreach (var method in methodsToTest)
        {
            var response = await request.NameToMethod(method)(url, null);
            Assert.AreEqual(url, response.Url);
            Assert.AreEqual(200, response.Status);
            Assert.AreEqual("OK", response.StatusText);
            Assert.AreEqual(true, response.Ok);
            Assert.AreEqual("application/json; charset=utf-8", response.Headers.ToDictionary(x => x.Key, x => x.Value)["content-type"]);
            Assert.AreEqual(1, response.HeadersArray.Where(x => x.Name == "Content-Type" && x.Value == "application/json; charset=utf-8").Count());
            Assert.AreEqual(method == "head" ? "" : "{\"foo\": \"bar\"}\n", await response.TextAsync());
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should dispose global request")]
    public async Task ShouldDisposeGlobalRequest()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var response = await request.GetAsync(Server.Prefix + "/simple.json");
        var parsedJSON = await response.JsonAsync();
        Assert.AreEqual("bar", parsedJSON?.GetProperty("foo").GetString());
        await request.DisposeAsync();
        var exception = Assert.ThrowsAsync<PlaywrightException>(() => response.BodyAsync());
        Assert.AreEqual("APIResponse.BodyAsync: Response has been disposed", exception.Message);
    }

    [PlaywrightTest("global-fetch.spec.ts", "support global userAgent option")]
    public async Task ShouldSupportGlobalUserAgentOption()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new() { UserAgent = "My Agent" });
        var (receivedUserAgent, response) = await TaskUtils.WhenAll(
           Server.WaitForRequest("/empty.html", request => request.Headers.ToDictionary(x => x.Key, x => x.Value)["User-Agent"]),
            request.GetAsync(Server.EmptyPage)
        );
        Assert.AreEqual(true, response.Ok);
        Assert.AreEqual(Server.EmptyPage, response.Url);
        Assert.AreEqual("My Agent", receivedUserAgent);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should support global timeout option")]
    public async Task ShouldSupportGlobalTimeoutOption()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new() { Timeout = 100 });
        Server.SetRoute("/empty.html", async request => await Task.Delay(5_000));
        var exception = Assert.ThrowsAsync<TimeoutException>(() => request.GetAsync(Server.EmptyPage));
        StringAssert.Contains("Timeout 100ms exceeded", exception.Message);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should propagate extra http headers with redirects")]
    public async Task ShouldPropagateExtraHttpHeadersWithRedirects()
    {
        Server.SetRedirect("/a/redirect1", "/b/c/redirect2");
        Server.SetRedirect("/b/c/redirect2", "/simple.json");
        var request = await Playwright.APIRequest.NewContextAsync(new() { ExtraHTTPHeaders = new Dictionary<string, string>() { { "My-Secret", "Value" } } });
        var (req1MySecret, req2MySecret, req3MySecret, _) = await TaskUtils.WhenAll(
            Server.WaitForRequest("/a/redirect1", r => r.Headers["My-Secret"]),
            Server.WaitForRequest("/b/c/redirect2", r => r.Headers["My-Secret"]),
            Server.WaitForRequest("/simple.json", r => r.Headers["My-Secret"]),
            request.GetAsync(Server.Prefix + "/a/redirect1"));
        Assert.AreEqual("Value", req1MySecret);
        Assert.AreEqual("Value", req2MySecret);
        Assert.AreEqual("Value", req3MySecret);
    }

    [PlaywrightTest("global-fetch.spec.ts", "should support global httpCredentials option")]
    public async Task ShouldSupportGlobalHttpCredentialsOption()
    {
        Server.SetAuth("/empty.html", "user", "pass");
        var request1 = await Playwright.APIRequest.NewContextAsync();
        var response1 = await request1.GetAsync(Server.EmptyPage);
        Assert.AreEqual(401, response1.Status);
        await request1.DisposeAsync();

        var request2 = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "pass" } });
        var response2 = await request2.GetAsync(Server.EmptyPage);
        Assert.AreEqual(200, response2.Status);
        await request2.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return error with wrong credentials")]
    public async Task ShouldReturnErrorWithWrongCredentials()
    {
        Server.SetAuth("/empty.html", "user", "pass");
        var request = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "wrong" } });
        var response = await request.GetAsync(Server.EmptyPage);
        Assert.AreEqual(401, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should work with correct credentials and matching origin")]
    public async Task ShouldWorkWithCorrectCredentialsAndMatchingOrigin()
    {
        Server.SetAuth("/empty.html", "user", "pass");
        var request = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "pass", Origin = Server.Prefix } });
        var response = await request.GetAsync(Server.EmptyPage);
        Assert.AreEqual(200, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should work with correct credentials and matching origin case insensitive")]
    public async Task ShouldWorkWithCorrectCredentialsAndMatchingOriginCaseInsensitive()
    {
        Server.SetAuth("/empty.html", "user", "pass");
        var request = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "pass", Origin = Server.Prefix.ToUpperInvariant() } });
        var response = await request.GetAsync(Server.EmptyPage);
        Assert.AreEqual(200, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return error with correct credentials and mismatching scheme")]
    public async Task ShouldReturnErrorWithCorrectCredentialsAndMismatchingScheme()
    {
        Server.SetAuth("/empty.html", "user", "pass");
        var request = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "pass", Origin = Server.Prefix.Replace("http://", "https://") } });
        var response = await request.GetAsync(Server.EmptyPage);
        Assert.AreEqual(401, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return error with correct credentials and mismatching hostname")]
    public async Task ShouldReturnErrorWithCorrectCredentialsandMismatchingHostname()
    {
        Server.SetAuth("/empty.html", "user", "pass");
        var hostname = new Uri(Server.Prefix).Host;
        var origin = Server.Prefix.Replace(hostname, "mismatching-hostname");
        var request = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "pass", Origin = origin } });
        var response = await request.GetAsync(Server.EmptyPage);
        Assert.AreEqual(401, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return error with correct credentials and mismatching port")]
    public async Task ShouldReturnErrorWithCorrectCredentialsAndMismatchingPort()
    {
        Server.SetAuth("/empty.html", "user", "pass");
        var origin = Server.Prefix.Replace(Server.Port.ToString(CultureInfo.InvariantCulture), (Server.Port + 1).ToString(CultureInfo.InvariantCulture));
        var request = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "pass", Origin = origin } });
        var response = await request.GetAsync(Server.EmptyPage);
        Assert.AreEqual(401, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should use proxy")]
    [Ignore("Fetch API is using the CONNECT Http proxy server method all the time")]
    public async Task ShouldUseProxy()
    {
        Server.SetRoute("/target.html", ctx => ctx.Response.WriteAsync("<html><title>Served by the proxy</title></html>"));
        var request = await Playwright.APIRequest.NewContextAsync(new() { Proxy = new() { Server = $"127.0.0.1:{Server.Port}" } });
        var response = await request.GetAsync(Server.Prefix + "/target.html");
        StringAssert.Contains("Served by the proxy", await response.TextAsync());
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should support HTTPCredentials.send")]
    public async Task ShouldSupportHTTPCredentialsSend()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new() { HttpCredentials = new() { Username = "user", Password = "pass", Origin = Server.Prefix.ToUpperInvariant(), Send = HttpCredentialsSend.Always } });
        {
            var (requestHeaders, response) = await TaskUtils.WhenAll(
                Server.WaitForRequest("/empty.html", request => request.Headers.ToDictionary(header => header.Key, header => header.Value)),
                request.GetAsync(Server.EmptyPage)
            );
            Assert.AreEqual(requestHeaders["Authorization"], "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("user:pass")));
            Assert.AreEqual(200, response.Status);
        }
        {
            var (requestHeaders, response) = await TaskUtils.WhenAll(
                Server.WaitForRequest("/empty.html", request => request.Headers.ToDictionary(header => header.Key, header => header.Value)),
                request.GetAsync(Server.CrossProcessPrefix + "/empty.html")
            );
            Assert.AreEqual(200, response.Status);
            // Not sent to another origin.
            Assert.AreEqual(false, requestHeaders.ContainsKey("Authorization"));
        }
        await request.DisposeAsync();
    }


    [PlaywrightTest("global-fetch.spec.ts", "should support multiple httpCredentials")]
    public async Task ShouldSupportMultipleHttpCredentials()
    {
        Server.SetAuth("/empty.html", "user1", "pass1");
        var request = await Playwright.APIRequest.NewContextAsync(new()
        {
            HttpCredentialsList = new[]
            {
                new HttpCredentials { Username = "user1", Password = "pass1", Origin = Server.Prefix },
                new HttpCredentials { Username = "user2", Password = "pass2", Origin = Server.CrossProcessPrefix },
            },
        });
        var response1 = await request.GetAsync(Server.EmptyPage);
        Assert.AreEqual(200, response1.Status);
        // Wrong credentials are picked for the other origin.
        var response2 = await request.GetAsync(Server.CrossProcessPrefix + "/empty.html");
        Assert.AreEqual(401, response2.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should support HTTPCredentials.send with multiple httpCredentials")]
    public async Task ShouldSupportHTTPCredentialsSendWithMultipleHttpCredentials()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new()
        {
            HttpCredentialsList = new[]
            {
                new HttpCredentials { Username = "user1", Password = "pass1", Origin = Server.Prefix, Send = HttpCredentialsSend.Always },
                new HttpCredentials { Username = "user2", Password = "pass2", Origin = Server.CrossProcessPrefix, Send = HttpCredentialsSend.Unauthorized },
            },
        });
        {
            var (requestHeaders, response) = await TaskUtils.WhenAll(
                Server.WaitForRequest("/empty.html", request => request.Headers.ToDictionary(header => header.Key, header => header.Value)),
                request.GetAsync(Server.EmptyPage)
            );
            Assert.AreEqual(requestHeaders["Authorization"], "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("user1:pass1")));
            Assert.AreEqual(200, response.Status);
        }
        {
            var (requestHeaders, response) = await TaskUtils.WhenAll(
                Server.WaitForRequest("/empty.html", request => request.Headers.ToDictionary(header => header.Key, header => header.Value)),
                request.GetAsync(Server.CrossProcessPrefix + "/empty.html")
            );
            // This origin has send: 'unauthorized', so credentials are not sent proactively.
            Assert.AreEqual(false, requestHeaders.ContainsKey("Authorization"));
            Assert.AreEqual(200, response.Status);
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should support global ignoreHTTPSErrors option")]
    public async Task ShouldSupportGlobalIgnoreHTTPSErrorsOption()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new() { IgnoreHTTPSErrors = true });
        var response = await request.GetAsync(HttpsServer.EmptyPage);
        Assert.AreEqual(200, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should propagate ignoreHTTPSErrors on redirects")]
    public async Task ShouldPropagateIgnoreHTTPSErrorsOnRedirect()
    {
        HttpsServer.SetRedirect("/redir", "/empty.html");
        var request = await Playwright.APIRequest.NewContextAsync();
        var response = await request.GetAsync(HttpsServer.Prefix + "/redir", new() { IgnoreHTTPSErrors = true });
        Assert.AreEqual(200, response.Status);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return server address from response")]
    public async Task ShouldReturnServerAddressFromResponse()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        // The second request reuses the keep-alive socket and should report the address as well.
        for (int i = 0; i < 2; i++)
        {
            var response = await request.GetAsync(Server.EmptyPage);
            var addr = await response.ServerAddrAsync();
            Assert.IsNotNull(addr);
            StringAssert.IsMatch("^(127\\.0\\.0\\.1|::1)$", addr.IpAddress);
            Assert.AreEqual(Server.Port, addr.Port);
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return security details from response")]
    public async Task ShouldReturnSecurityDetailsFromResponse()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new() { IgnoreHTTPSErrors = true });
        // The second request reuses the keep-alive socket and should report the details as well.
        for (int i = 0; i < 2; i++)
        {
            var response = await request.GetAsync(HttpsServer.EmptyPage);
            var details = await response.SecurityDetailsAsync();
            Assert.IsNotNull(details);
            Assert.AreEqual("puppeteer-tests", details.SubjectName);
            Assert.AreEqual("puppeteer-tests", details.Issuer);
            StringAssert.Contains("TLS", details.Protocol);
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return null security details for http response")]
    public async Task ShouldReturnNullSecurityDetailsForHttpResponse()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var response = await request.GetAsync(Server.EmptyPage);
        Assert.IsNull(await response.SecurityDetailsAsync());
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should resolve url relative to global baseURL option")]
    public async Task ShouldResolveUrlRelativeToGlobalBaseURLOption()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new() { BaseURL = Server.Prefix });
        var response = await request.GetAsync("/empty.html");
        Assert.AreEqual(Server.EmptyPage, response.Url);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return empty body")]
    public async Task ShouldReturnEmptyBody()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var response = await request.GetAsync(Server.EmptyPage);
        var body = await response.BodyAsync();
        Assert.AreEqual(0, body.Length);
        Assert.AreEqual("", await response.TextAsync());
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "serialize corectly")]
    public async Task ShouldSerializeCorrectly()
    {
        var testCases = new List<(string, (string, object), string)>(){
                ("object", (null, new {Foo="Bar" }), "{\u0022foo\u0022:\u0022Bar\u0022}"),
                ("array", (null, new object[]{"foo", "bar", 2021 }), "[\"foo\",\"bar\",2021]"),
                ("string", ("foo", null), "foo"),
                ("string (falsey)", (string.Empty, null), string.Empty),
                ("number", (null, 2021), "2021"),
                ("number (falsey)", (null, 0), "0"),
                ("boolean", (null, true), "true"),
                ("bool (false)", (null, false), "false"),
                ("null", (null, null), string.Empty),
                ("literal string undefined", ("undefined", null), "undefined"),
            };
        IAPIRequestContext request;
        IAPIResponse response;

        Server.SetRoute("/in-is-out", ctx => ctx.Request.Body.CopyToAsync(ctx.Response.Body));

        foreach (var (name, (valueString, valueObject), expected) in testCases)
        {
            request = await Playwright.APIRequest.NewContextAsync();

            response = await request.PostAsync(Server.Prefix + "/in-is-out", new() { DataObject = valueObject, DataString = valueString });
            Assert.AreEqual(expected, await response.TextAsync());

            var stringifiedValue = JsonSerializer.Serialize(string.IsNullOrEmpty(valueString) ? valueString : valueObject);
            foreach (var contentType in new[] { "application/json", "Application/JSON; charset=utf-8" })
            {
                var (serverRequestBody, _) = await TaskUtils.WhenAll(
                    Server.WaitForRequest("/in-is-out", request =>
                    {
                        using StreamReader reader = new(request.Body, Encoding.UTF8);
                        return reader.ReadToEndAsync().GetAwaiter().GetResult();
                    }),
                    request.PostAsync(Server.Prefix + "/in-is-out", new() { DataString = stringifiedValue, Headers = new Dictionary<string, string>() { ["Content-Type"] = contentType } })
                );
                Assert.AreEqual(stringifiedValue, serverRequestBody);
            }

            await request.DisposeAsync();
        }
    }

    [PlaywrightTest("global-fetch.spec.ts", "should accept already serialized data as Buffer when content-type is application/json")]
    public async Task ShouldAcceptAlreadySerializedDataAsBufferWhenContentTypeIsJSON()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var value = Encoding.UTF8.GetBytes("{\"foo\":\"Bar\"}");
        var (serverPostBody, _) = await TaskUtils.WhenAll(
            Server.WaitForRequest("/empty.html", request =>
            {
                using StreamReader reader = new(request.Body);
                return reader.ReadToEndAsync().GetAwaiter().GetResult();
            }),
            request.PostAsync(Server.EmptyPage, new() { DataByte = value, Headers = new Dictionary<string, string>() { ["Content-Type"] = "application/json" } })
        );
        Assert.AreEqual(value, serverPostBody);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should have nice toString")]
    public async Task ShouldHaveANiceToString()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var response = await request.PostAsync(Server.EmptyPage, new() { Data = "My post data", Headers = new Dictionary<string, string>() { ["Content-Type"] = "application/json" } });
        var str = response.ToString();
        StringAssert.Contains("APIResponse: 200 OK", str);
        foreach (var header in response.HeadersArray)
        {
            StringAssert.Contains($"  {header.Name}: {header.Value}", str);
        }
        await response.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should not fail on empty body with encoding")]
    public async Task ShouldNotFailOnEmptyBodyWithEncoding()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        foreach (var method in new[] { "head", "put" })
        {
            foreach (var encoding in new[] { "br", "gzip", "deflate" })
            {
                Server.SetRoute("/empty.html", (ctx) =>
                {
                    ctx.Response.StatusCode = 200;
                    ctx.Response.Headers.Append("Content-Encoding", encoding);
                    ctx.Response.Headers.Append("Content-Type", "text/plain");
                    return Task.CompletedTask;
                });
                var response = await request.NameToMethod(method)(Server.EmptyPage, null);
                Assert.AreEqual(200, response.Status);
                Assert.AreEqual(0, (await response.BodyAsync()).Length);
            }
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should return body for failing requests")]
    public async Task ShouldReturnBodyForFailingRequests()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        foreach (var method in new[] { "head", "put", "trace" })
        {
            Server.SetRoute("/empty.html", async (ctx) =>
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Headers.Append("Content-Length", "10");
                ctx.Response.Headers.Append("Content-Type", "text/plain");
                await ctx.Response.WriteAsync("Not found.");
            });
            var response = await request.FetchAsync(Server.EmptyPage, new() { Method = method });
            Assert.AreEqual(404, response.Status);
            // HEAD response returns empty body in node http module.
            Assert.AreEqual(method == "head" ? "" : "Not found.", await response.TextAsync());
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should throw an error when maxRedirects is exceeded")]
    public async Task ShouldThrowAnErrorWhenMaxRedirectsIsExceeded()
    {
        Server.SetRedirect("/a/redirect1", "/b/c/redirect2");
        Server.SetRedirect("/b/c/redirect2", "/b/c/redirect3");
        Server.SetRedirect("/b/c/redirect3", "/b/c/redirect4");
        Server.SetRedirect("/b/c/redirect4", "/simple.json");

        var request = await Playwright.APIRequest.NewContextAsync();
        foreach (var method in new[] { "GET", "PUT", "POST", "OPTIONS", "HEAD", "PATCH" })
        {
            foreach (var maxRedirects in new[] { 1, 2, 3 })
            {
                var exception = await PlaywrightAssert.ThrowsAsync<PlaywrightException>(() => request.FetchAsync($"{Server.Prefix}/a/redirect1", new() { Method = method, MaxRedirects = maxRedirects }));
                StringAssert.Contains("Max redirect count exceeded", exception.Message);
            }
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should not follow redirects when maxRedirects is set to 0")]
    public async Task ShouldNotFollowRedirectsWhenMaxRedirectsIsSetTo0()
    {
        Server.SetRedirect("/a/redirect1", "/b/c/redirect2");
        Server.SetRedirect("/b/c/redirect2", "/simple.json");

        var request = await Playwright.APIRequest.NewContextAsync();
        foreach (var method in new[] { "GET", "PUT", "POST", "OPTIONS", "HEAD", "PATCH" })
        {
            var response = await request.FetchAsync($"{Server.Prefix}/a/redirect1", new() { Method = method, MaxRedirects = 0 });
            Assert.AreEqual("/b/c/redirect2", response.Headers["location"]);
            Assert.AreEqual(302, response.Status);
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should not follow redirects when maxRedirects is set to 0 in newContext")]
    public async Task ShouldNotFollowRedirectsWhenMaxRedirectsIsSetTo0InNewContext()
    {
        Server.SetRedirect("/a/redirect1", "/b/c/redirect2");
        Server.SetRedirect("/b/c/redirect2", "/simple.json");

        var request = await Playwright.APIRequest.NewContextAsync(new() { MaxRedirects = 0 });
        foreach (var method in new[] { "GET", "PUT", "POST", "OPTIONS", "HEAD", "PATCH" })
        {
            var response = await request.FetchAsync($"{Server.Prefix}/a/redirect1", new() { Method = method });
            Assert.AreEqual("/b/c/redirect2", response.Headers["location"]);
            Assert.AreEqual(302, response.Status);
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should throw an error when maxRedirects is less than 0")]
    public async Task ShouldThrowAnErrorWhenMaxRedirectsIsLessThan0()
    {
        Server.SetRedirect("/a/redirect1", "/b/c/redirect2");
        Server.SetRedirect("/b/c/redirect2", "/simple.json");

        var request = await Playwright.APIRequest.NewContextAsync();
        foreach (var method in new[] { "GET", "PUT", "POST", "OPTIONS", "HEAD", "PATCH" })
        {
            var exception = await PlaywrightAssert.ThrowsAsync<PlaywrightException>(() => request.FetchAsync($"{Server.Prefix}/a/redirect1", new() { Method = method, MaxRedirects = -1 }));
            StringAssert.Contains("'MaxRedirects' must be greater than or equal to '0'", exception.Message);
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should not modify request method in options")]
    public async Task ShouldNotModifyRequestMethodInOptions()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        Server.SetRoute("/echo", (ctx) =>
        {
            ctx.Response.StatusCode = 200;
            return ctx.Response.WriteAsync(ctx.Request.Method);
        });
        var options = new APIRequestContextOptions();
        {
            var response = await request.FetchAsync(Server.Prefix + "/echo", options);
            await Expect(response).ToBeOKAsync();
            Assert.AreEqual("GET", await response.TextAsync());
            Assert.IsNull(options.Method);
        }
        {
            var response = await request.DeleteAsync(Server.Prefix + "/echo", options);
            await Expect(response).ToBeOKAsync();
            Assert.AreEqual("DELETE", await response.TextAsync());
            Assert.IsNull(options.Method);
        }
        {
            var response = await request.PutAsync(Server.Prefix + "/echo", options);
            await Expect(response).ToBeOKAsync();
            Assert.AreEqual("PUT", await response.TextAsync());
            Assert.IsNull(options.Method);
        }
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should serialize null values in JSON")]
    public async Task ShouldSerializeNullValuesInJSON()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        Server.SetRoute("/echo", ctx => ctx.Request.Body.CopyToAsync(ctx.Response.Body));
        var response = await request.PostAsync(Server.Prefix + "/echo", new() { DataObject = new { foo = (object)null } });
        await Expect(response).ToBeOKAsync();
        Assert.AreEqual("{\"foo\":null}", await response.TextAsync());
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should throw when failOnStatusCode is set to true inside APIRequest context options")]
    public async Task ShouldThrowWhenFailOnStatusCodeIsSet()
    {
        var request = await Playwright.APIRequest.NewContextAsync(new() { FailOnStatusCode = true });
        Server.SetRoute("/empty.html", async (ctx) =>
        {
            ctx.Response.StatusCode = 404;
            ctx.Response.Headers.Append("Content-Length", "10");
            ctx.Response.Headers.Append("Content-Type", "text/plain");
            await ctx.Response.WriteAsync("Not found.");
        });
        var exception = await PlaywrightAssert.ThrowsAsync<PlaywrightException>(async () => await request.PostAsync(Server.Prefix + "/empty.html"));
        StringAssert.Contains("404 Not Found", exception.Message);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch.spec.ts", "should retry ECONNRESET")]
    public async Task ShouldRetryECONNRESET()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        int requestCount = 0;
        Server.SetRoute("/test", (context) =>
        {
            if (requestCount++ < 3)
            {
                context.Abort();
                return Task.CompletedTask;
            }
            context.Response.Headers.ContentType = "text/plain";
            context.Response.StatusCode = 200;
            return context.Response.WriteAsync("Hello!");
        });
        var response = await request.GetAsync(Server.Prefix + "/test", new() { MaxRetries = 3 });
        Assert.AreEqual(200, response.Status);
        Assert.AreEqual("Hello!", await response.TextAsync());
        Assert.AreEqual(4, requestCount);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch-cookie.spec.ts", "addCookies should add cookies to the cookie jar")]
    public async Task AddCookiesShouldAddCookiesToTheCookieJar()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        await request.AddCookiesAsync(new[]
        {
            new Cookie { Name = "a", Value = "b", Url = Server.EmptyPage },
            new Cookie { Name = "c", Value = "d", Domain = "localhost", Path = "/input", HttpOnly = true, SameSite = SameSiteAttribute.Strict },
            new Cookie { Name = "e", Value = "f", Domain = "other.com", Path = "/" },
        });
        var (cookieHeader, _) = await TaskUtils.WhenAll(
            Server.WaitForRequest("/input/button.html", serverRequest => serverRequest.Headers["Cookie"].ToString()),
            request.GetAsync(Server.Prefix + "/input/button.html")
        );
        Assert.AreEqual("a=b; c=d", cookieHeader);
        var cookies = await request.CookiesAsync();
        CollectionAssert.AreEqual(
            new[]
            {
                "a=b; domain=localhost; path=/; httpOnly=False; secure=False; sameSite=Lax",
                "c=d; domain=localhost; path=/input; httpOnly=True; secure=False; sameSite=Strict",
                "e=f; domain=other.com; path=/; httpOnly=False; secure=False; sameSite=Lax",
            },
            cookies.Select(c => $"{c.Name}={c.Value}; domain={c.Domain}; path={c.Path}; httpOnly={c.HttpOnly}; secure={c.Secure}; sameSite={c.SameSite}").ToArray());
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch-cookie.spec.ts", "addCookies should validate cookies")]
    public async Task AddCookiesShouldValidateCookies()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var exception = await PlaywrightAssert.ThrowsAsync<PlaywrightException>(() => request.AddCookiesAsync(new[] { new Cookie { Name = "a", Value = "b" } }));
        StringAssert.Contains("Cookie should have a url or a domain/path pair", exception.Message);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch-cookie.spec.ts", "cookies should return cookies filtered by urls")]
    public async Task CookiesShouldReturnCookiesFilteredByUrls()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        await request.AddCookiesAsync(new[]
        {
            new Cookie { Name = "a", Value = "b", Domain = "localhost", Path = "/" },
            new Cookie { Name = "c", Value = "d", Domain = "localhost", Path = "/input" },
            new Cookie { Name = "e", Value = "f", Domain = ".one.com", Path = "/" },
            new Cookie { Name = "g", Value = "h", Domain = "two.com", Path = "/", Secure = true },
        });
        CollectionAssert.AreEqual(new[] { "a", "c", "e", "g" }, (await request.CookiesAsync()).Select(c => c.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "a" }, (await request.CookiesAsync(Server.EmptyPage)).Select(c => c.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "a", "c" }, (await request.CookiesAsync(Server.Prefix + "/input/button.html")).Select(c => c.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "e" }, (await request.CookiesAsync(new[] { "http://sub.one.com/", "http://two.com/" })).Select(c => c.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "e", "g" }, (await request.CookiesAsync(new[] { "http://sub.one.com/", "https://two.com/" })).Select(c => c.Name).ToArray());
        Assert.IsEmpty(await request.CookiesAsync("http://other.com/"));
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch-cookie.spec.ts", "cookies should only return cookies that apply to the url")]
    public async Task CookiesShouldOnlyReturnCookiesThatApplyToTheUrl()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        await request.AddCookiesAsync(new[]
        {
            new Cookie { Name = "hostonly", Value = "v", Domain = "one.com", Path = "/api" },
            new Cookie { Name = "subdomains", Value = "v", Domain = ".one.com", Path = "/api" },
            new Cookie { Name = "slash", Value = "v", Domain = "one.com", Path = "/foo/" },
        });
        async Task<string[]> Names(string url) => (await request.CookiesAsync(url)).Select(c => c.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "hostonly", "subdomains" }, await Names("http://one.com/api"));
        CollectionAssert.AreEqual(new[] { "hostonly", "subdomains" }, await Names("http://one.com/api/x"));
        Assert.IsEmpty(await Names("http://one.com/apiv2"));
        CollectionAssert.AreEqual(new[] { "subdomains" }, await Names("http://sub.one.com/api"));
        Assert.IsEmpty(await Names("http://notone.com/api"));
        Assert.IsEmpty(await Names("http://one.com/foo"));
        CollectionAssert.AreEqual(new[] { "slash" }, await Names("http://one.com/foo/"));
        CollectionAssert.AreEqual(new[] { "slash" }, await Names("http://one.com/foo/bar"));
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch-cookie.spec.ts", "clearCookies should remove all cookies")]
    public async Task ClearCookiesShouldRemoveAllCookies()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        await request.AddCookiesAsync(new[]
        {
            new Cookie { Name = "a", Value = "b", Url = Server.EmptyPage },
            new Cookie { Name = "c", Value = "d", Domain = "one.com", Path = "/" },
        });
        await request.ClearCookiesAsync();
        Assert.IsEmpty(await request.CookiesAsync());
        var (cookieHeader, _) = await TaskUtils.WhenAll(
            Server.WaitForRequest("/empty.html", serverRequest => serverRequest.Headers["Cookie"].ToString()),
            request.GetAsync(Server.EmptyPage)
        );
        Assert.AreEqual(string.Empty, cookieHeader);
        await request.DisposeAsync();
    }

    [PlaywrightTest("global-fetch-cookie.spec.ts", "clearCookies should filter by name, domain and path")]
    public async Task ClearCookiesShouldFilterByNameDomainAndPath()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        await request.AddCookiesAsync(new[]
        {
            new Cookie { Name = "session", Value = "1", Domain = "one.com", Path = "/" },
            new Cookie { Name = "session", Value = "2", Domain = "two.com", Path = "/" },
            new Cookie { Name = "session", Value = "3", Domain = "two.com", Path = "/api" },
            new Cookie { Name = "other", Value = "4", Domain = "one.com", Path = "/" },
        });
        async Task<string[]> ValuesAsync() => (await request.CookiesAsync()).Select(c => c.Value).OrderBy(v => v).ToArray();

        await request.ClearCookiesAsync(new() { Name = "session", Domain = "two.com", Path = "/api" });
        CollectionAssert.AreEqual(new[] { "1", "2", "4" }, await ValuesAsync());

        await request.ClearCookiesAsync(new() { DomainRegex = new Regex(@"one\.com$") });
        CollectionAssert.AreEqual(new[] { "2" }, await ValuesAsync());

        await request.ClearCookiesAsync(new() { NameRegex = new Regex("^sess") });
        Assert.IsEmpty(await ValuesAsync());
        await request.DisposeAsync();
    }

    [PlaywrightTest]
    public async Task ShouldSerializeDataObjectInCamelCaseWithEnumsAsStrings()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        Server.SetRoute("/echo", ctx => ctx.Request.Body.CopyToAsync(ctx.Response.Body));
        var response = await request.PostAsync(Server.Prefix + "/echo", new() { DataObject = new { FirstName = "John", Scheme = ColorScheme.NoPreference, Nested = new { Media = (Media?)Media.Print } } });
        Assert.AreEqual("{\"firstName\":\"John\",\"scheme\":\"no-preference\",\"nested\":{\"media\":\"print\"}}", await response.TextAsync());
        await request.DisposeAsync();
    }

    [PlaywrightTest]
    public async Task ShouldThrowWhenTwoKindsOfDataAreSet()
    {
        var request = await Playwright.APIRequest.NewContextAsync();
        var exception = await PlaywrightAssert.ThrowsAsync<PlaywrightException>(() => request.PostAsync(Server.EmptyPage, new() { DataByte = new byte[] { 1 }, DataObject = new { a = 1 } }));
        StringAssert.Contains("Only one of 'Data', 'Form' or 'Multipart' can be specified", exception.Message);
        await request.DisposeAsync();
    }
}
