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

using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Library.Chromium;

/// <summary>Port of tests/library/chromium/connect-over-cdp.spec.ts.</summary>
public class ConnectOverCdpTests : UpstreamBrowserTest
{
    [UpstreamTest("CD-001 should connect to an existing cdp session")]
    public async Task ShouldConnectToAnExistingCdpSession()
    {
        var configHome = await CreateUserDataDir();
        var userDataDir = Path.Combine(configHome, "google-chrome");
        var browserServer = await BrowserType.LaunchPersistentContextAsync(userDataDir, new(LaunchPersistentContextOptions())
        {
            Args = ["--remote-debugging-port=0"],
        });
        try
        {
            // The browser writes this file some time after the launch, and not atomically.
            var activePort = "";
            await Expect(async () =>
            {
                try
                {
                    activePort = await File.ReadAllTextAsync(Path.Combine(userDataDir, "DevToolsActivePort"));
                }
                catch (Exception)
                {
                    activePort = "";
                }
                Assert.That(activePort, Does.Match(@"^\d+\n/devtools/browser/.+"));
            }).ToPassAsync();
            var port = activePort.Split('\n')[0];
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            await cdpBrowser.CloseAsync();

            // .NET: new URLSearchParams({ userDataDir }).
            var urlBrowser = await BrowserType.ConnectOverCDPAsync($"remote-debugging://chromium?userDataDir={Uri.EscapeDataString(userDataDir)}");
            Assert.That(urlBrowser.Contexts.Count, Is.EqualTo(1));
            await urlBrowser.CloseAsync();

            // .NET: process.platform.
            if (Env.Platform == "linux")
            {
                foreach (var env in new Dictionary<string, string>[]
                {
                    new() { ["CHROME_USER_DATA_DIR"] = "", ["CHROME_CONFIG_HOME"] = "", ["XDG_CONFIG_HOME"] = configHome },
                    new() { ["CHROME_USER_DATA_DIR"] = "", ["CHROME_CONFIG_HOME"] = configHome, ["XDG_CONFIG_HOME"] = Info.OutputPath("unused-config") },
                    new() { ["CHROME_USER_DATA_DIR"] = userDataDir, ["CHROME_CONFIG_HOME"] = Info.OutputPath("unused-config"), ["XDG_CONFIG_HOME"] = Info.OutputPath("unused-xdg-config") },
                })
                {
                    var child = ChildProcess(new()
                    {
                        // .NET: require.resolve('playwright-core') is the package of the driver.
                        Command = [NodeProcess.ExecPath, "-e", $@"
            const {{ chromium }} = require({JsonStringify(Path.GetDirectoryName(NodeProcess.CliPath))});
            (async () => {{
              const browser = await chromium.connectOverCDP('chrome');
              console.log('contexts: ' + browser.contexts().length);
              await browser.close();
            }})().catch(error => {{
              console.error(error);
              process.exitCode = 1;
            }});
          "],
                        Env = env,
                    });
                    await child.CleanExit();
                    Assert.That(child.Stdout, Does.Contain("contexts: 1"));
                }
            }
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-002 should connect when an existing page has no renderer")]
    public async Task ShouldConnectWhenAnExistingPageHasNoRenderer()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            // Prepare a page without a renderer, e.g. one discarded by the Memory Saver.
            var cdpBrowser1 = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var context1 = cdpBrowser1.Contexts[0];
            var healthyPage1 = await context1.NewPageAsync();
            await healthyPage1.GotoAsync(Server.Prefix + "/title.html");
            var crashedPage1 = await context1.NewPageAsync();
            await crashedPage1.GotoAsync(Server.EmptyPage);
            IgnoreErrors(crashedPage1.GotoAsync("chrome://crash"));
            await Once<IPage>(h => crashedPage1.Crash += h, h => crashedPage1.Crash -= h);
            await cdpBrowser1.CloseAsync();

            // Connecting again should not hang on the page without a renderer,
            // and should not report it at all.
            var cdpBrowser2 = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var pages = cdpBrowser2.Contexts[0].Pages;
            Assert.That(pages.Select(page => page.Url), Is.EqualTo(new[] { Server.Prefix + "/title.html" }));
            Assert.That(await pages[0].TitleAsync(), Is.EqualTo("Woof-Woof"));
            await cdpBrowser2.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-003 should connect when the opener of an existing page has no renderer")]
    public async Task ShouldConnectWhenTheOpenerOfAnExistingPageHasNoRenderer()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            // The popup should be in a different process to survive the crash of the opener.
            Args = ["--remote-debugging-port=" + port, "--site-per-process"],
        });
        try
        {
            var cdpBrowser1 = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var crashedPage1 = await cdpBrowser1.Contexts[0].NewPageAsync();
            await crashedPage1.GotoAsync(Server.EmptyPage);
            var (popup1, _) = await PromiseAll(
                crashedPage1.WaitForPopupAsync(),
                crashedPage1.EvaluateAsync("url => { window.open(url); }", Server.CrossProcessPrefix + "/title.html"));
            await popup1.WaitForLoadStateAsync();
            IgnoreErrors(crashedPage1.GotoAsync("chrome://crash"));
            await Once<IPage>(h => crashedPage1.Crash += h, h => crashedPage1.Crash -= h);
            await cdpBrowser1.CloseAsync();

            // Connecting again should not report the opener, and should not wait for it.
            var cdpBrowser2 = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var pages = cdpBrowser2.Contexts[0].Pages;
            Assert.That(pages.Select(page => page.Url), Is.EqualTo(new[] { Server.CrossProcessPrefix + "/title.html" }));
            Assert.That(await pages[0].TitleAsync(), Is.EqualTo("Woof-Woof"));
            Assert.That(await pages[0].OpenerAsync(), Is.Null);
            await cdpBrowser2.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-004 should connect when an existing page has been discarded")]
    public async Task ShouldConnectWhenAnExistingPageHasBeenDiscarded()
    {
        Info.Fixme(IsMac && RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "The \"Urgent Discard\" link is sometimes disabled on the macOS arm64 bot. Not reproducible locally.");
        var port = 9339 + Info.WorkerIndex;
        var userDataDir = await CreateUserDataDir();
        // chrome://discards is an internal debug page that is only available with this pref.
        File.WriteAllText(Path.Combine(userDataDir, "Local State"), JsonStringify(new { internal_only_uis_enabled = true }));
        var context = await BrowserType.LaunchPersistentContextAsync(userDataDir, new(LaunchPersistentContextOptions())
        {
            Headless = false,
            // Emulating the viewport of a discarded tab crashes the browser in
            // WebContentsImpl::SetDeviceEmulationSize, because it has no view.
            ViewportSize = ViewportSize.NoViewport,
            Args =
            [
                "--remote-debugging-port=" + port,
                // Chrome refuses to discard tabs with DevTools attached, and we attach to all of them.
                "--enable-features=AllowDevtoolsConnectedDiscard",
            ],
        });
        try
        {
            var victimUrl = Server.Prefix + "/title.html";
            var victim = await context.NewPageAsync();
            await victim.GotoAsync(victimUrl);
            var discards = await context.NewPageAsync();
            await discards.GotoAsync("chrome://discards/");
            // Discarding replaces the tab's WebContents, but the url in the table survives.
            var row = discards.GetByRole(AriaRole.Row, new() { Name = victimUrl });
            // This click hangs on the macOS bots sometimes. The timeout makes the error show the call log.
            await row.GetByText("Urgent Discard").ClickAsync(new() { Timeout = 10000 });
            await Expect(row).ToContainTextAsync("discarded");
            // The renderer process is shut down asynchronously after the discard.
            await discards.WaitForTimeoutAsync(3000);
            await Info.Attach("discards rows", new { body = string.Join("\n", (await discards.GetByRole(AriaRole.Row).AllInnerTextsAsync()).Select(text => Regex.Replace(text, "\\s+", " "))) });
            // .NET: await (await fetch(url)).json() is HttpClient.GetStringAsync(url) and a JsonElement.
            using var http = new HttpClient();
            var targets = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync($"http://127.0.0.1:{port}/json/list"));
            await Info.Attach("targets", new { body = JsonSerializer.Serialize(targets, new JsonSerializerOptions { WriteIndented = true }), contentType = "application/json" });

            // Connecting should not hang on the discarded page, and the page should not be reported.
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var pages = cdpBrowser.Contexts[0].Pages;
            Assert.That(pages.Select(page => page.Url).Order(StringComparer.Ordinal), Is.EqualTo(new[] { "about:blank", discards.Url }.Order(StringComparer.Ordinal)));
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [UpstreamTest("CD-006 should reject pending CDPSession calls when the browser is killed")]
    public async Task ShouldRejectPendingCDPSessionCallsWhenTheBrowserIsKilled()
    {
        Info.Skip(Mode != "default", "launchServer is only available in-process");
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
        var context = cdpBrowser.Contexts[0];
        var page = await context.NewPageAsync();
        var session = await context.NewCDPSessionAsync(page);
        var sendPromise = Catch(() => session.SendAsync("Runtime.evaluate", new Dictionary<string, object> { ["expression"] = "new Promise(() => {})", ["awaitPromise"] = true }));
        // .NET: browserServer.kill() upstream. The browser is launched and not a server here, and the call
        // of the client that kills it is killForTests() of its channel.
        await ((Microsoft.Playwright.Impl.Browser)browserServer)._channel.KillForTestsAsync(new(), Microsoft.Playwright.Impl.TimeoutSettings.NoTimeout);
        var error = await sendPromise;
        Assert.That(error.Message, Does.Contain("Target page, context or browser has been closed"));
    }

    [UpstreamTest("CD-061 should emit close event on CDPSessions when connectOverCDP disconnects")]
    public async Task ShouldEmitCloseEventOnCDPSessionsWhenConnectOverCDPDisconnects()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions()) { Args = ["--remote-debugging-port=" + port] });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var context = cdpBrowser.Contexts[0];
            var page = await context.NewPageAsync();
            var pageSession = await context.NewCDPSessionAsync(page);
            var browserSession = await cdpBrowser.NewBrowserCDPSessionAsync();
            var pageClosed = new List<ICDPSession>();
            var browserClosed = new List<ICDPSession>();
            pageSession.Close += (_, s) => pageClosed.Add(s);
            browserSession.Close += (_, s) => browserClosed.Add(s);
            await cdpBrowser.CloseAsync();
            Assert.That(pageClosed, Is.EqualTo(new[] { pageSession }));
            Assert.That(browserClosed, Is.EqualTo(new[] { browserSession }));
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-007 should write traces to provided artifactsDir on connectOverCDP")]
    public async Task ShouldWriteTracesToProvidedArtifactsDirOnConnectOverCDP()
    {
        Info.Skip(Trace == "on");
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions()) { Args = ["--remote-debugging-port=" + port] });
        var artifactsDir = Info.OutputPath("custom-artifacts");
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/", new() { ArtifactsDir = artifactsDir });
            var context = cdpBrowser.Contexts[0];
            await context.Tracing.StartAsync(new() { Name = "cdp-trace", Snapshots = true, Screenshots = true });
            var page = await context.NewPageAsync();
            await page.SetContentAsync("<button>Hello</button>");
            // The trace file of a discarded chunk is removed, check it before the chunk stops.
            await Expect(() => Assert.That(File.Exists(Path.Combine(artifactsDir, "cdp-trace.trace")), Is.True)).ToPassAsync();
            await context.Tracing.StopChunkAsync();

            Assert.That(File.Exists(Path.Combine(artifactsDir, "cdp-trace.network")), Is.True);
            Assert.That(Directory.Exists(Path.Combine(artifactsDir, "resources")), Is.True);
            await PromiseAll(
                Once<IBrowser>(h => cdpBrowser.Disconnected += h, h => cdpBrowser.Disconnected -= h),
                browserServer.CloseAsync());
            Assert.That(Directory.Exists(artifactsDir), Is.True);
        }
        finally
        {
            await Catch(() => browserServer.CloseAsync());
        }
    }

    [UpstreamTest("CD-008 should connectOverCDP and manage downloads in default context")]
    public async Task ShouldConnectOverCDPAndManageDownloadsInDefaultContext()
    {
        Server.SetRoute("/downloadWithFilename", (req, res) =>
        {
            res.SetHeader("Content-Type", "application/octet-stream");
            res.SetHeader("Content-Disposition", "attachment; filename=file.txt");
            res.End("Hello world");
        });

        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });

        try
        {
            var browser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var page = await browser.Contexts[0].NewPageAsync();
            await page.SetContentAsync($"<a href=\"{Server.Prefix}/downloadWithFilename\">download</a>");

            var download = await PromiseAll(
                page.WaitForDownloadAsync(),
                page.ClickAsync("a"));
            Assert.That(download.Page, Is.SameAs(page));
            Assert.That(download.Url, Is.EqualTo($"{Server.Prefix}/downloadWithFilename"));
            Assert.That(download.SuggestedFilename, Is.EqualTo("file.txt"));

            var userPath = Info.OutputPath("download.txt");
            await download.SaveAsAsync(userPath);
            Assert.That(File.Exists(userPath), Is.True);
            Assert.That(File.ReadAllText(userPath), Is.EqualTo("Hello world"));
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-009 should connect to an existing cdp session twice")]
    public async Task ShouldConnectToAnExistingCdpSessionTwice()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser1 = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var cdpBrowser2 = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var contexts1 = cdpBrowser1.Contexts;
            Assert.That(contexts1.Count, Is.EqualTo(1));
            var context1 = contexts1[0];
            var page1 = await context1.NewPageAsync();
            await page1.GotoAsync(Server.EmptyPage);

            var contexts2 = cdpBrowser2.Contexts;
            Assert.That(contexts2.Count, Is.EqualTo(1));
            var context2 = contexts2[0];
            var page2 = await context2.NewPageAsync();
            await page2.GotoAsync(Server.EmptyPage);

            Assert.That(context1.Pages.Count, Is.EqualTo(2));
            Assert.That(context2.Pages.Count, Is.EqualTo(2));

            await page1.EvaluateAsync("() => alert('dialog race')");
            Assert.That(await context2.Pages[0].TitleAsync(), Is.EqualTo(""));

            await cdpBrowser1.CloseAsync();
            await cdpBrowser2.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-010 should connect to existing page with iframe and navigate")]
    public async Task ShouldConnectToExistingPageWithIframeAndNavigate()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            {
                var context1 = await browserServer.NewContextAsync(ContextOptions());
                var page = await context1.NewPageAsync();
                await page.GotoAsync(Server.Prefix + "/frames/one-frame.html");
            }
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            await contexts[0].Pages[0].GotoAsync(Server.EmptyPage);
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-012 should connect over a ws endpoint")]
    public async Task ShouldConnectOverAWsEndpoint()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            // .NET: http.get(url) that collects the data of the response is HttpClient.GetStringAsync(url).
            using var http = new HttpClient();
            var json = await http.GetStringAsync($"http://127.0.0.1:{port}/json/version/");
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync(JsonSerializer.Deserialize<JsonElement>(json).GetProperty("webSocketDebuggerUrl").GetString());
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            await cdpBrowser.CloseAsync();

            // also connect with the deprecated wsEndpoint option
            // .NET: the wsEndpoint option is not in the .NET API, the endpoint is always the first argument:
            // const cdpBrowser2 = await browserType.connectOverCDP({ wsEndpoint: JSON.parse(json).webSocketDebuggerUrl });
            // const contexts2 = cdpBrowser2.contexts();
            // expect(contexts2.length).toBe(1);
            // await cdpBrowser2.close();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-013 should send extra headers with connect request")]
    public async Task ShouldSendExtraHeadersWithConnectRequest()
    {
        {
            Server.OnceWebSocketConnection(ws => ws.OnceMessage(_ => ws.Close()));
            // .NET: the wsEndpoint option is the endpointURL argument.
            var (request, _) = await PromiseAll(
                Server.WaitForWebSocketConnectionRequest(),
                Catch(() => BrowserType.ConnectOverCDPAsync($"ws://localhost:{Server.Port}/ws", new()
                {
                    Headers = new Dictionary<string, string>
                    {
                        ["User-Agent"] = "Playwright",
                        ["foo"] = "bar",
                    },
                })));
            Assert.That(request.Headers["user-agent"], Is.EqualTo("Playwright"));
            Assert.That(request.Headers["foo"], Is.EqualTo("bar"));
        }
        {
            var (request, _) = await PromiseAll(
                Server.WaitForRequest("/json/version/"),
                Catch(() => BrowserType.ConnectOverCDPAsync($"http://localhost:{Server.Port}", new()
                {
                    Headers = new Dictionary<string, string>
                    {
                        ["User-Agent"] = "Playwright",
                        ["foo"] = "bar",
                    },
                })));
            Assert.That(request.Headers["user-agent"], Is.EqualTo("Playwright"));
            Assert.That(request.Headers["foo"], Is.EqualTo("bar"));
        }
    }

    [UpstreamTest("CD-014 should keep URL parameters when adding json/version")]
    public async Task ShouldKeepURLParametersWhenAddingJsonVersion()
    {
        await PromiseAll(
            Server.WaitForRequest("/browser/json/version/?foo=bar"),
            Catch(() => BrowserType.ConnectOverCDPAsync($"http://localhost:{Server.Port}/browser/?foo=bar")));
    }

    [UpstreamTest("CD-015 should append /json/version with a slash if there isnt one")]
    public async Task ShouldAppendJsonVersionWithASlashIfThereIsntOne()
    {
        await PromiseAll(
            Server.WaitForRequest("/browser/json/version/?foo=bar"),
            Catch(() => BrowserType.ConnectOverCDPAsync($"http://localhost:{Server.Port}/browser?foo=bar")));
    }

    [UpstreamTest("CD-016 should send default User-Agent header with connect request")]
    public async Task ShouldSendDefaultUserAgentHeaderWithConnectRequest()
    {
        {
            Server.OnceWebSocketConnection(ws => ws.OnceMessage(_ => ws.Close()));
            var (request, _) = await PromiseAll(
                Server.WaitForWebSocketConnectionRequest(),
                Catch(() => BrowserType.ConnectOverCDPAsync($"ws://localhost:{Server.Port}/ws", new()
                {
                    Headers = new Dictionary<string, string>
                    {
                        ["foo"] = "bar",
                    },
                })));
            // .NET: getUserAgent() upstream, a function of the driver package. The driver sends the same
            // header with a request of playwright.request, and the port reads it there.
            var apiRequest = await Playwright.APIRequest.NewContextAsync();
            var (apiServerRequest, _) = await PromiseAll(
                Server.WaitForRequest("/empty.html"),
                apiRequest.GetAsync(Server.EmptyPage));
            await apiRequest.DisposeAsync();
            Assert.That(request.Headers["user-agent"], Is.EqualTo(apiServerRequest.Headers["user-agent"]));
            Assert.That(request.Headers["foo"], Is.EqualTo("bar"));
        }
    }

    [UpstreamTest("CD-017 should report all pages in an existing browser")]
    public async Task ShouldReportAllPagesInAnExistingBrowser()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            for (var i = 0; i < 3; i++)
            {
                await contexts[0].NewPageAsync();
            }
            await cdpBrowser.CloseAsync();

            var cdpBrowser2 = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            Assert.That(cdpBrowser2.Contexts[0].Pages.Count, Is.EqualTo(3));

            await cdpBrowser2.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-018 should connect via https")]
    public async Task ShouldConnectViaHttps()
    {
        Info.Skip(Mode != "default"); // Out of process transport does not allow us to set env vars dynamically.

        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        // .NET: http.get(url) that collects the data of the response is HttpClient.GetStringAsync(url).
        using var http = new HttpClient();
        var json = await http.GetStringAsync($"http://127.0.0.1:{port}/json/version/");
        HttpsServer.SetRoute("/json/version/", (req, res) =>
        {
            res.WriteHead(200);
            res.End(json);
        });
        var oldValue = Environment.GetEnvironmentVariable("NODE_TLS_REJECT_UNAUTHORIZED");
        // https://stackoverflow.com/a/21961005/552185
        Environment.SetEnvironmentVariable("NODE_TLS_REJECT_UNAUTHORIZED", "0");
        // .NET: left out, the warning is of the driver process: suppressCertificateWarning();
        try
        {
            // .NET: the driver is another process, which reads its environment when it starts. So the browser type is
            // of a driver that the test starts, not the one of the fixture.
            using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
            var cdpBrowser = await playwright[BrowserName].ConnectOverCDPAsync($"https://localhost:{HttpsServer.Port}/");
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            for (var i = 0; i < 3; i++)
            {
                await contexts[0].NewPageAsync();
            }
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable("NODE_TLS_REJECT_UNAUTHORIZED", oldValue);
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-019 should return valid browser from context.browser()")]
    public async Task ShouldReturnValidBrowserFromContextBrowser()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            Assert.That(contexts[0].Browser, Is.SameAs(cdpBrowser));

            var context2 = await cdpBrowser.NewContextAsync(ContextOptions());
            Assert.That(context2.Browser, Is.SameAs(cdpBrowser));

            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-055 should work with registered selector engines")]
    public async Task ShouldWorkWithRegisteredSelectorEngines()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var existingPage = await browserServer.NewPageAsync(NewPageOptions());
            await existingPage.SetContentAsync("<div>existing</div>");
            await existingPage.EvaluateAsync("() => console.log(document.querySelector('div'))");
            await Playwright.Selectors.RegisterAsync("cdpTag", new()
            {
                Script = "(" + @"() => ({
      query: (root, selector) => root.querySelector(selector),
      queryAll: (root, selector) => Array.from(root.querySelectorAll(selector)),
    })" + ")()",
            });
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            Assert.That(await cdpBrowser.Contexts[0].Pages[0].Locator("cdpTag=div").TextContentAsync(), Is.EqualTo("existing"));
            var page = await cdpBrowser.Contexts[0].NewPageAsync();
            await page.SetContentAsync("<div>hello</div>");
            Assert.That(await page.Locator("cdpTag=div").TextContentAsync(), Is.EqualTo("hello"));
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-056 should respect the test id attribute in strict mode errors")]
    public async Task ShouldRespectTheTestIdAttributeInStrictModeErrors()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            Playwright.Selectors.SetTestIdAttribute("data-foo");
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var page = await cdpBrowser.Contexts[0].NewPageAsync();
            await page.SetContentAsync("<button data-foo=\"a\">x</button><button data-foo=\"b\">x</button>");
            var error = await ThrowsAsync<PlaywrightException>(() => page.Locator("button").ClickAsync());
            Assert.That(error.Message, Does.Contain("aka GetByTestId(\"a\")"));
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            Playwright.Selectors.SetTestIdAttribute("data-testid");
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-020 should report an expected error when the endpointURL returns a non-expected status code")]
    public async Task ShouldReportAnExpectedErrorWhenTheEndpointURLReturnsANonExpectedStatusCode()
    {
        Server.SetRoute("/json/version/", (req, resp) =>
        {
            resp.StatusCode = 404;
            resp.End(JsonStringify(new
            {
                webSocketDebuggerUrl = "dont-use-me",
            }));
        });
        var error = await ThrowsAsync<PlaywrightException>(() => BrowserType.ConnectOverCDPAsync(Server.Prefix));
        Assert.That(error.Message, Does.Contain($"Unexpected status 404 when connecting to {Server.Prefix}/json/version/"));
    }

    [UpstreamTest("CD-021 should report an expected error when the endpoint URL JSON webSocketDebuggerUrl is undefined")]
    public async Task ShouldReportAnExpectedErrorWhenTheEndpointURLJSONWebSocketDebuggerUrlIsUndefined()
    {
        Server.SetRoute("/json/version/", (req, resp) =>
        {
            // .NET: JSON.stringify leaves out a property that is undefined.
            resp.End(JsonStringify(new
            {
            }));
        });
        var error = await ThrowsAsync<PlaywrightException>(() => BrowserType.ConnectOverCDPAsync(Server.Prefix));
        Assert.That(error.Message, Does.Contain("Invalid URL"));
    }

    [UpstreamTest("CD-022 should connect to an existing cdp session when passed as a first argument")]
    public async Task ShouldConnectToAnExistingCdpSessionWhenPassedAsAFirstArgument()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-023 should use proxy with connectOverCDP")]
    public async Task ShouldUseProxyWithConnectOverCDP()
    {
        Server.SetRoute("/target.html", (req, res) =>
        {
            res.End("<html><title>Served by the proxy</title></html>");
        });
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var context = await cdpBrowser.NewContextAsync(new(ContextOptions())
            {
                Proxy = new() { Server = $"localhost:{Server.Port}" },
            });
            var page = await context.NewPageAsync();
            await page.GotoAsync("http://non-existent.test/target.html");
            Assert.That(await page.TitleAsync(), Is.EqualTo("Served by the proxy"));
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-024 should use env proxy with connectOverCDP discovery request")]
    public async Task ShouldUseEnvProxyWithConnectOverCDPDiscoveryRequest()
    {
        Info.Skip(Mode != "default"); // Out of process transport does not allow us to set env vars dynamically.
        ProxyServer.ForwardTo(Server.Port);

        var oldValue = Environment.GetEnvironmentVariable("HTTP_PROXY");
        try
        {
            Environment.SetEnvironmentVariable("HTTP_PROXY", ProxyServer.Url);
            // .NET: the driver is another process, which reads its environment when it starts. So the browser type is
            // of a driver that the test starts, not the one of the fixture.
            using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
            var error = await Catch(() => playwright[BrowserName].ConnectOverCDPAsync(Server.Prefix));
            Assert.That(error.Message, Does.Contain($"Unexpected status 404 when connecting to {Server.Prefix}/json/version/"));
            Assert.That(ProxyServer.RequestUrls, Is.EqualTo(new[] { $"{Server.Prefix}/json/version/" }));
        }
        finally
        {
            // .NET: a null value deletes the variable, so the two branches of upstream are one call.
            Environment.SetEnvironmentVariable("HTTP_PROXY", oldValue);
        }
    }

    [UpstreamTest("CD-025 should send target Host header when using env HTTP proxy with connectOverCDP")]
    public async Task ShouldSendTargetHostHeaderWhenUsingEnvHTTPProxyWithConnectOverCDP()
    {
        Info.Skip(Mode != "default"); // Out of process transport does not allow us to set env vars dynamically.
        ProxyServer.ForwardTo(Server.Port);

        var oldValue = Environment.GetEnvironmentVariable("HTTP_PROXY");
        try
        {
            Environment.SetEnvironmentVariable("HTTP_PROXY", ProxyServer.Url);
            // .NET: the driver is another process, which reads its environment when it starts. So the browser type is
            // of a driver that the test starts, not the one of the fixture.
            using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
            var error = await Catch(() => playwright[BrowserName].ConnectOverCDPAsync(Server.Prefix));
            Assert.That(error.Message, Does.Contain($"Unexpected status 404 when connecting to {Server.Prefix}/json/version/"));
            Assert.That(ProxyServer.RequestHosts, Is.EqualTo(new[] { new Uri(Server.Prefix).Authority }));
        }
        finally
        {
            // .NET: a null value deletes the variable, so the two branches of upstream are one call.
            Environment.SetEnvironmentVariable("HTTP_PROXY", oldValue);
        }
    }

    [UpstreamTest("CD-026 should be able to connect via localhost")]
    public async Task ShouldBeAbleToConnectViaLocalhost()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://localhost:{port}");
            var contexts = cdpBrowser.Contexts;
            Assert.That(contexts.Count, Is.EqualTo(1));
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-027 emulate media should not be affected by second connectOverCDP with noDefaults")]
    public async Task EmulateMediaShouldNotBeAffectedBySecondConnectOverCDPWithNoDefaults()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            async Task<bool> isPrint(IPage page)
            {
                return await page.EvaluateAsync<bool>("() => matchMedia('print').matches");
            }

            var browser1 = await BrowserType.ConnectOverCDPAsync($"http://localhost:{port}");
            var context1 = await browser1.NewContextAsync(ContextOptions());
            var page1 = await context1.NewPageAsync();
            await page1.EmulateMediaAsync(new() { Media = Media.Print });
            Assert.That(await isPrint(page1), Is.EqualTo(true));
            var browser2 = await BrowserType.ConnectOverCDPAsync($"http://localhost:{port}", new() { NoDefaults = true });
            Assert.That(await isPrint(page1), Is.EqualTo(true));
            await PromiseAll(
                browser1.CloseAsync(),
                browser2.CloseAsync());
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-028 should allow tracing over cdp session")]
    public async Task ShouldAllowTracingOverCdpSession()
    {
        Info.Skip(Trace == "on");

        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var context = cdpBrowser.Contexts[0];
            await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });
            var page = await context.NewPageAsync();
            await page.EvaluateAsync("() => 2 + 2");
            var traceZip = Info.OutputPath("trace.zip");
            await context.Tracing.StopAsync(new() { Path = traceZip });
            await cdpBrowser.CloseAsync();
            Assert.That(File.Exists(traceZip), Is.EqualTo(true));
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-029 setInputFiles should preserve lastModified timestamp")]
    public async Task SetInputFilesShouldPreserveLastModifiedTimestamp()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var context = cdpBrowser.Contexts[0];
            var page = await context.NewPageAsync();
            await page.SetContentAsync("<input type=file multiple=true/>");
            var input = page.Locator("input");
            var files = new[] { "file-to-upload.txt", "file-to-upload-2.txt" };
            await input.SetInputFilesAsync(files.Select(f => Asset(f)));
            Assert.That(await input.EvaluateAsync<string[]>("e => [...e.files].map(f => f.name)"), Is.EqualTo(files));
            var timestamps = await input.EvaluateAsync<double[]>("e => [...e.files].map(f => f.lastModified)");
            // .NET: fs.statSync(file).mtimeMs is the last write time in milliseconds since the Unix epoch.
            var expectedTimestamps = files.Select(file => Math.Round((File.GetLastWriteTimeUtc(Asset(file)) - DateTime.UnixEpoch).TotalMilliseconds, MidpointRounding.AwayFromZero)).ToArray();
            // On Linux browser sometimes reduces the timestamp by 1ms: 1696272058110.0715  -> 1696272058109 or even
            // rounds it to seconds in WebKit: 1696272058110 -> 1696272058000.
            for (var i = 0; i < timestamps.Length; i++)
            {
                Assert.That(Math.Abs(timestamps[i] - expectedTimestamps[i]), Is.LessThanOrEqualTo(1000), $"expected: {string.Join(",", expectedTimestamps)}; actual: {string.Join(",", timestamps)}");
            }
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-031 should print custom ws close error")]
    public async Task ShouldPrintCustomWsCloseError()
    {
        Server.OnceWebSocketConnection((ws, request) =>
        {
            ws.OnMessage(message =>
            {
                ws.Close(4123, "Oh my!");
            });
        });
        var error = await Catch(() => BrowserType.ConnectOverCDPAsync($"ws://localhost:{Server.Port}/ws"));
        Assert.That(error.Message, Does.Contain("Browser logs:\n\nOh my!\n"));
    }

    [UpstreamTest("CD-033 should get title and URL of existing page")]
    public async Task ShouldGetTitleAndURLOfExistingPage()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        var browsers = new List<IBrowser>();
        try
        {
            {
                var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
                browsers.Add(cdpBrowser);
                var context = cdpBrowser.Contexts[0];
                var page = await context.NewPageAsync();
                await page.GotoAsync(Server.EmptyPage);
                await page.EvaluateAsync("() => document.title = 'my title'");
            }

            {
                var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
                browsers.Add(cdpBrowser);

                var context = cdpBrowser.Contexts[0];
                var page = context.Pages[0];
                Assert.That(page.Url, Is.EqualTo(Server.EmptyPage));
                Assert.That(await page.TitleAsync(), Is.EqualTo("my title"));
            }
        }
        finally
        {
            foreach (var browser in browsers)
            {
                await browser.CloseAsync();
            }
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-034 should skip default overrides with noDefaults")]
    public async Task ShouldSkipDefaultOverridesWithNoDefaults()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var browser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/", new()
            {
                NoDefaults = true,
            });
            var defaultContext = browser.Contexts[0];
            var page = await defaultContext.NewPageAsync();

            // Browser.setDownloadBehavior was not sent, so no Playwright download event fires.
            Server.SetRoute("/download", (req, res) =>
            {
                res.SetHeader("Content-Type", "application/octet-stream");
                res.SetHeader("Content-Disposition", "attachment; filename=file.txt");
                res.End("Hello world");
            });
            await page.SetContentAsync($"<a href=\"{Server.Prefix}/download\">download</a>");
            var sawDownload = false;
            page.Download += (_, _) => { sawDownload = true; };
            await page.ClickAsync("a");
            await page.WaitForTimeoutAsync(500);
            Assert.That(sawDownload, Is.EqualTo(false));

            await browser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-035 noDefaults should not affect new contexts")]
    public async Task NoDefaultsShouldNotAffectNewContexts()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions())
        {
            Args = ["--remote-debugging-port=" + port],
        });
        try
        {
            var browser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/", new()
            {
                NoDefaults = true,
            });

            // New contexts should still get normal Playwright defaults.
            var newContext = await browser.NewContextAsync(ContextOptions());
            var page = await newContext.NewPageAsync();
            var hasFocus = await page.EvaluateAsync<bool>("() => document.hasFocus()");
            Assert.That(hasFocus, Is.EqualTo(true));

            await newContext.CloseAsync();
            await browser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-058 should click in a background page with noDefaults")]
    public async Task ShouldClickInABackgroundPageWithNoDefaults()
    {
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions()) { Args = ["--remote-debugging-port=" + port] });
        try
        {
            var browser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/", new() { NoDefaults = true });
            var defaultContext = browser.Contexts[0];
            var page = await defaultContext.NewPageAsync();
            await page.SetContentAsync("<button onclick=\"this.textContent = 'Clicked'\">Click me</button>");
            var otherPage = await defaultContext.NewPageAsync();
            await otherPage.BringToFrontAsync();

            await page.GetByRole(AriaRole.Button).ClickAsync(new() { Timeout = 5000 });
            await Expect(page.GetByRole(AriaRole.Button)).ToHaveTextAsync("Clicked");

            await browser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-059 should not attribute a child frame request to the main frame when connecting to a busy page")]
    public async Task ShouldNotAttributeAChildFrameRequestToTheMainFrameWhenConnectingToABusyPage()
    {
        Server.SetRoute("/child.html", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End("<button>child</button>");
        });
        var port = 9339 + Info.WorkerIndex;
        var browserServer = await BrowserType.LaunchAsync(new(LaunchOptions()) { Args = ["--remote-debugging-port=" + port] });
        try
        {
            var hostPage = await browserServer.NewPageAsync(NewPageOptions());
            await hostPage.GotoAsync(Server.EmptyPage);
            await hostPage.SetContentAsync("<button>main</button>");
            // The page is busy while we connect, so the frame tree arrives late. The request
            // for the iframe is reported by the browser process, before the frame tree.
            await hostPage.EvaluateAsync(@"() => {
      const busy = ms => {
        const start = performance.now();
        while (performance.now() - start < ms) {}
      };
      setTimeout(() => {
        busy(1500);
        const iframe = document.createElement('iframe');
        iframe.name = 'child';
        iframe.src = '/child.html';
        document.body.appendChild(iframe);
        busy(500);
      }, 0);
    }");

            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var page = cdpBrowser.Contexts.SelectMany(context => context.Pages).FirstOrDefault(page => page.Url == Server.EmptyPage);
            await page.GetByRole(AriaRole.Button, new() { Name = "main" }).ClickAsync(new() { Timeout = 5000 });
            await page.FrameLocator("iframe").GetByRole(AriaRole.Button, new() { Name = "child" }).ClickAsync(new() { Timeout = 5000 });
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browserServer.CloseAsync();
        }
    }

    [UpstreamTest("CD-057 should connect to an existing page that activated a prerender")]
    public async Task ShouldConnectToAnExistingPageThatActivatedAPrerender()
    {
        Info.Skip(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PWTEST_CHANNEL")), "Test default channel only");

        // Chromium does not prerender in a tab with a DevTools session attached, so the tab
        // must prerender and activate before anything connects to it. Launch the browser
        // without Playwright and open the tab through the http endpoint.
        // Page A clicks the link only after page B started to prerender. A click before
        // that is a regular navigation, and the test does not test anything.
        var prerenderStartedPromise = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Server.SetRoute("/prerender-started", (req, res) =>
        {
            prerenderStartedPromise.TrySetResult();
            res.End();
        });
        Server.SetRoute("/wait-for-prerender", async (req, res) =>
        {
            await prerenderStartedPromise.Task;
            res.End();
        });
        Server.SetRoute("/prerender-a.html", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End(@"
      <script type=""speculationrules"">{""prerender"":[{""source"":""list"",""urls"":[""/prerender-b.html""]}]}</script>
      <a id=""go"" href=""/prerender-b.html"">go</a>
      <script>fetch('/wait-for-prerender').then(() => go.click())</script>
    ");
        });
        Server.SetRoute("/prerender-b.html", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End(@"
      <title>Page B</title><button onclick=""alert('hi')"">button</button>
      <script>if (document.prerendering) fetch('/prerender-started')</script>
    ");
        });

        var browserProcess = ChildProcess(new()
        {
            Command =
            [
                BrowserType.ExecutablePath,
                .. (Headless ? new[] { "--headless=new" } : Array.Empty<string>()),
                "--remote-debugging-port=0",
                "--user-data-dir=" + await CreateUserDataDir(),
                "--no-first-run",
                "--no-default-browser-check",
                "--no-sandbox",
                // Without these, the browser can wait for the system key storage and never load the page.
                "--password-store=basic",
                "--use-mock-keychain",
            ],
        });
        // The browser prints the endpoint when it starts to listen.
        var endpointRegex = new Regex(@"DevTools listening on ws://([^/]+)/");
        await Expect(() => Assert.That(browserProcess.Stderr, Does.Match(endpointRegex.ToString()))).ToPassAsync();
        var endpointURL = $"http://{endpointRegex.Match(browserProcess.Stderr).Groups[1].Value}/";
        // .NET: fetch() is HttpClient and a parsed JSON response.
        using var http = new HttpClient();
        using var newTargetResponse = await http.PutAsync(endpointURL + "json/new?" + Server.Prefix + "/prerender-a.html", null);
        var targetId = JsonSerializer.Deserialize<JsonElement>(await newTargetResponse.Content.ReadAsStringAsync()).GetProperty("id").GetString();
        // Wait for the tab to activate the prerendered page.
        await Expect(async () =>
        {
            var targets = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync(endpointURL + "json/list"));
            Assert.That(targets.EnumerateArray().FirstOrDefault(t => t.GetProperty("id").GetString() == targetId).GetProperty("url").GetString(), Is.EqualTo(Server.Prefix + "/prerender-b.html"));
        }).ToPassAsync();

        var cdpBrowser = await BrowserType.ConnectOverCDPAsync(endpointURL);
        var page = cdpBrowser.Contexts[0].Pages.FirstOrDefault(p => p.Url == Server.Prefix + "/prerender-b.html");
        Assert.That(page, Is.Not.Null);
        Assert.That(await page.TitleAsync(), Is.EqualTo("Page B"));
        // Make sure the page was actually prerendered, otherwise this test is not testing anything.
        Assert.That(await page.EvaluateAsync<double>("() => performance.getEntriesByType('navigation')[0].activationStart"), Is.GreaterThan(0));
        Assert.That(await page.Locator("button").BoundingBoxAsync(), Is.Not.Null);
        var session = await page.Context.NewCDPSessionAsync(page.MainFrame);
        Assert.That((await session.SendAsync("Runtime.evaluate", new Dictionary<string, object> { ["expression"] = "document.title" })).Value.GetProperty("result").GetProperty("value").GetString(), Is.EqualTo("Page B"));
        var dialogPromise = Once<IDialog>(h => page.Dialog += h, h => page.Dialog -= h);
        var clickPromise = page.Locator("button").ClickAsync();
        var dialog = await dialogPromise;
        Assert.That(dialog.Message, Is.EqualTo("hi"));
        await dialog.DismissAsync();
        await clickPromise;
        await cdpBrowser.CloseAsync();
    }

    [UpstreamTest("CD-053 should connect when another client inspects a terminated shared worker")]
    [Ignore("fixme")]
    public async Task ShouldConnectWhenAnotherClientInspectsATerminatedSharedWorker()
    {
        var port = 9339 + Info.WorkerIndex;
        var browser = await BrowserType.LaunchAsync(new(LaunchOptions()) { Args = ["--remote-debugging-port=" + port] });
        try
        {
            // Another client inspects the shared worker.
            var page = await browser.NewPageAsync(NewPageOptions());
            var inspector = await browser.NewBrowserCDPSessionAsync();
            var workerCreated = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            inspector.Event("Target.targetCreated").OnEvent += (_, @event) =>
            {
                if (@event.Value.GetProperty("targetInfo").GetProperty("type").GetString() == "shared_worker")
                {
                    workerCreated.TrySetResult(@event.Value.GetProperty("targetInfo").GetProperty("targetId").GetString());
                }
            };
            await inspector.SendAsync("Target.setDiscoverTargets", new Dictionary<string, object> { ["discover"] = true });
            await page.GotoAsync(Server.Prefix + "/shared-worker/shared-worker.html");
            Assert.That(await page.EvaluateAsync<string>("window.sharedWorkerResponsePromise"), Is.EqualTo("echo:hello"));
            var workerTargetId = await workerCreated.Task;
            await inspector.SendAsync("Target.attachToTarget", new Dictionary<string, object> { ["targetId"] = workerTargetId, ["flatten"] = true });

            // The last client of the shared worker goes away, so the worker is terminated.
            // The inspector stays attached, so the worker target lingers without a browser context.
            await page.CloseAsync();
            await Expect(async () =>
            {
                var targetInfos = (await inspector.SendAsync("Target.getTargets")).Value.GetProperty("targetInfos");
                Assert.That(targetInfos.EnumerateArray().Any(info => info.GetProperty("targetId").GetString() == workerTargetId), Is.EqualTo(false));
            }).ToPassAsync();

            // A new client auto-attaches to the lingering worker target.
            var cdpBrowser = await BrowserType.ConnectOverCDPAsync($"http://127.0.0.1:{port}/");
            var page2 = await cdpBrowser.Contexts[0].NewPageAsync();
            Assert.That(await page2.EvaluateAsync<int>("1 + 1"), Is.EqualTo(2));
            await cdpBrowser.CloseAsync();
        }
        finally
        {
            await browser.CloseAsync();
        }
    }
}
