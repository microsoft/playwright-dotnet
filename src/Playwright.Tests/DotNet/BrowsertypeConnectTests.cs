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

using System.IO.Compression;
using System.Text.Json;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>browserType.connect()</c> that upstream does not have.</summary>
public class BrowsertypeConnectTests : UpstreamBrowserTest
{
    [DotNetTest]
    public async Task ShouldSendLaunchOptionsAsASCIIHeaders()
    {
        var requestTask = Server.WaitForWebSocketConnectionRequest();
        var connectTask = Catch(() => BrowserType.ConnectAsync($"ws://localhost:{Server.Port}/ws", new()
        {
            Timeout = 100,
            LaunchOptions = new()
            {
                Args = ["--test=\u00e9"],
                Headless = true,
                IgnoreAllDefaultArgs = true,
                FirefoxUserPrefs = new Dictionary<string, object> { ["test.pref"] = true },
                SlowMo = 0.1f,
                Timeout = 12.5f,
            },
        }));
        var request = await requestTask;
        var header = request.Headers["x-playwright-launch-options"];
        Assert.That(header.All(c => c < 128), Is.True);
        var options = JsonSerializer.Deserialize<JsonElement>(header);
        Assert.That(options.GetProperty("args")[0].GetString(), Is.EqualTo("--test=\u00e9"));
        Assert.That(options.GetProperty("headless").GetBoolean(), Is.True);
        Assert.That(options.GetProperty("ignoreAllDefaultArgs").GetBoolean(), Is.True);
        Assert.That(options.GetProperty("firefoxUserPrefs").GetProperty("test.pref").GetBoolean(), Is.True);
        Assert.That(options.GetProperty("slowMo").GetDouble(), Is.EqualTo(0.1));
        Assert.That(options.GetProperty("timeout").GetDouble(), Is.EqualTo(12.5));
        Assert.That(options.TryGetProperty("proxy", out _), Is.False);
        await connectTask;
    }

    [DotNetTest]
    public async Task ShouldRecordContextTraceWithNoDirectoryName()
    {
        var tracePath = "trace.zip";
        var remoteServer = await StartRemoteServer("launchServer");
        var browser = await BrowserType.ConnectAsync(remoteServer.WsEndpoint());
        var context = await browser.NewContextAsync(ContextOptions());
        var page = await context.NewPageAsync();

        await context.Tracing.StartAsync(new() { Sources = true });
        await page.GotoAsync(Server.EmptyPage);
        await page.SetContentAsync("<button>Click</button>");
        await page.ClickAsync("button");
        try
        {
            await context.Tracing.StopAsync(new() { Path = tracePath });

            await browser.CloseAsync();

            Assert.That(tracePath, Does.Exist);
            var extracted = Info.OutputPath("trace");
            ZipFile.ExtractToDirectory(tracePath, extracted);
            Assert.That(Path.Combine(extracted, "trace.trace"), Does.Exist);
            Assert.That(Path.Combine(extracted, "trace.network"), Does.Exist);
            Assert.That(Directory.GetFiles(Path.Combine(extracted, "src"), "*.cs"), Has.Length.EqualTo(1));
        }
        finally
        {
            File.Delete(tracePath);
        }
    }
}
