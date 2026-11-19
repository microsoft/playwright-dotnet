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

using Microsoft.Playwright.Core;
using Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Tests;

/// <summary>
/// The generated channels (Microsoft.Playwright.Protocol) against a real driver. The
/// client does not use them yet, so <see cref="ProtocolHarness"/> connects them to a
/// driver of its own.
/// </summary>
public class ProtocolChannelsTests : PlaywrightTestEx
{
    private static readonly TimeoutOptions NoTimeout = new() { Signal = null, Timeout = 0 };

    private ProtocolHarness _harness = null!;
    private IBrowser _browser = null!;
    private IPage _page = null!;

    [SetUp]
    public async Task SetUpHarness()
    {
        _harness = await ProtocolHarness.CreateAsync();
        _browser = await _harness.Playwright[BrowserName].LaunchAsync();
        _page = await _browser.NewPageAsync();
    }

    [TearDown]
    public void TearDownHarness() => _harness?.Dispose();

    [PlaywrightTest]
    public async Task ShouldValidateEveryMessageOfASession()
    {
        var context = _page.Context;
        await context.AddCookiesAsync([new() { Name = "name", Value = "value", Url = Server.EmptyPage }]);
        await _page.RouteAsync("**/routed", route => route.FulfillAsync(new() { Status = 200, ContentType = "text/html", Body = "<button onclick='console.log(1, {a: 1})'>Click</button>" }));
        var response = await _page.GotoAsync(Server.Prefix + "/routed");
        await response!.AllHeadersAsync();
        await response.BodyAsync();
        await _page.GetByRole(AriaRole.Button).ClickAsync();
        Assert.AreEqual(3, await _page.EvaluateAsync<int>("a => a.x + a.y[0]", new { x = 1, y = new[] { 2 } }));
        await Expect(_page.GetByRole(AriaRole.Button)).ToHaveTextAsync("Click");
        await _page.ScreenshotAsync(new() { Clip = new() { X = 0, Y = 0, Width = 10, Height = 10 } });
        await _page.GotoAsync(Server.Prefix + "/frames/nested-frames.html");
        await _page.SetViewportSizeAsync(300, 400);
        await context.StorageStateAsync();
        await _page.CloseAsync();
        await context.CloseAsync();

        CollectionAssert.IsEmpty(_harness.Failures);
        // The session is long enough to mean something: objects, events, params and results.
        foreach (string validated in new[] { "Page initializer", "Frame initializer", "Request initializer", "Frame.navigated event", "Page.route event", "Frame.goto params", "Frame.goto result", "Page.screenshot result", "BrowserContext.storageState result" })
        {
            Assert.That(_harness.Validated.Keys, Does.Contain(validated));
        }
    }

    [PlaywrightTest]
    public async Task ShouldCallMethods()
    {
        var frame = _harness.Channel<FrameChannel>(_page.MainFrame);
        await frame.SetContentAsync(new() { Html = "<input type=file><div style='width: 50px; height: 60px'>Hello</div>", WaitUntil = "load" }, new() { Signal = null, Timeout = 30_000 });

        // A struct that is the same for the params and for the result.
        var evaluated = await frame.EvaluateExpressionAsync(
            new()
            {
                Expression = "arg => ({ text: document.querySelector('div').textContent, arg })",
                IsFunction = true,
                Arg = new() { Value = new() { A = [new() { N = 1.5 }, new() { S = "two" }, new() { V = "null" }], Id = 1 }, Handles = [] },
            },
            NoTimeout);
        var properties = evaluated.Value.O!.ToDictionary(entry => entry.K, entry => entry.V);
        Assert.AreEqual("Hello", properties["text"].S);
        Assert.AreEqual(1.5, properties["arg"].A![0].N);
        Assert.AreEqual("two", properties["arg"].A![1].S);
        Assert.AreEqual("null", properties["arg"].A![2].V);

        // A channel in the result, of a type that extends the one in the scheme.
        var div = (await frame.QuerySelectorAsync(new() { Selector = "div" }, NoTimeout)).Element!;
        Assert.IsInstanceOf<ElementHandle>(div._object);
        var box = (await div.BoundingBoxAsync(new(), NoTimeout)).Value!;
        Assert.AreEqual(50, box.Width);
        Assert.AreEqual(60, box.Height);
        Assert.IsNull((await frame.QuerySelectorAsync(new() { Selector = "span" }, NoTimeout)).Element);

        // A channel and an enum in the params: the method of the base channel, called on the derived one.
        var preview = await div.EvaluateExpressionAsync(new() { Expression = "e => e.nodeName", IsFunction = true, Arg = new() { Value = new() { H = 0 }, Handles = [div] } }, NoTimeout);
        Assert.AreEqual("DIV", preview.Value.S);

        // Binary in the params and in the result.
        byte[] bytes = [0, 1, 2, 250, 255];
        await frame.SetInputFilesAsync(new() { Selector = "input", Payloads = [new() { Name = "data.bin", MimeType = "application/octet-stream", Buffer = bytes }] }, new() { Signal = null, Timeout = 30_000 });
        Assert.AreEqual(bytes, await _page.EvaluateAsync<int[]>("async () => [...new Uint8Array(await document.querySelector('input').files[0].arrayBuffer())]"));
        var screenshot = await _harness.Channel<PageChannel>(_page).ScreenshotAsync(new() { Type = "png", Clip = new() { X = 0, Y = 0, Width = 5, Height = 5 } }, new() { Signal = null, Timeout = 30_000 });
        CollectionAssert.AreEqual(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, screenshot.Binary.Take(4));

        // A method without a result, and an array of structs.
        var context = _harness.Channel<BrowserContextChannel>(_page.Context);
        await context.AddCookiesAsync(new() { Cookies = [new() { Name = "name", Value = "value", Url = Server.EmptyPage }] }, NoTimeout);
        var cookies = (await context.CookiesAsync(new() { Urls = [Server.EmptyPage] }, NoTimeout)).Cookies;
        Assert.AreEqual(1, cookies.Count);
        Assert.AreEqual("value", cookies[0].Value);
        Assert.AreEqual(-1, cookies[0].Expires);
        Assert.AreEqual("localhost", cookies[0].Domain);

        CollectionAssert.IsEmpty(_harness.Failures);
    }

    [PlaywrightTest]
    public async Task ShouldRaiseEvents()
    {
        var frame = _harness.Channel<FrameChannel>(_page.MainFrame);
        var navigated = new List<FrameNavigatedEvent>();
        var loadStates = new List<string>();
        frame.Navigated += navigated.Add;
        frame.Loadstate += e => loadStates.Add($"+{e.Add}-{e.Remove}");
        var page = _harness.Channel<PageChannel>(_page);
        int closed = 0;
        page.Close += _ => closed++;

        await _page.GotoAsync(Server.EmptyPage);
        await _page.CloseAsync();

        Assert.AreEqual(1, navigated.Count);
        Assert.AreEqual(Server.EmptyPage, navigated[0].Url);
        Assert.AreEqual(string.Empty, navigated[0].Name);
        Assert.IsNull(navigated[0].Error);
        Assert.IsInstanceOf<Request>(navigated[0].NewDocument!.Request!._object);
        CollectionAssert.Contains(loadStates, "+load-");
        Assert.AreEqual(1, closed);
        CollectionAssert.IsEmpty(_harness.Failures);
    }

    [PlaywrightTest]
    public void ShouldReadInitializers()
    {
        var page = _harness.Initializer<PageInitializer>(_page);
        Assert.AreSame(_harness.Channel<FrameChannel>(_page.MainFrame), page.MainFrame);
        Assert.IsFalse(page.IsClosed);
        Assert.IsNull(page.Opener);
        Assert.AreEqual(1280, page.ViewportSize!.Width);
        var browser = _harness.Initializer<BrowserInitializer>(_browser);
        Assert.AreEqual(_browser.Version, browser.Version);
        Assert.AreEqual(BrowserName, browser.Name);
    }

    [PlaywrightTest]
    public void ShouldValidateParamsBeforeSending()
    {
        var frame = _harness.Channel<FrameChannel>(_page.MainFrame);
        int sent = _harness.ValidatedCount;

        var exception = Assert.ThrowsAsync<ValidationException>(() => frame.ClickAsync(new() { Selector = null! }, NoTimeout));
        Assert.AreEqual("selector: expected string, got undefined", exception.Message);
        exception = Assert.ThrowsAsync<ValidationException>(() => frame.ClickAsync(new() { Selector = "div", Button = "primary" }, NoTimeout));
        Assert.AreEqual("button: expected one of (left|right|middle)", exception.Message);
        exception = Assert.ThrowsAsync<ValidationException>(() => frame.ClickAsync(new() { Selector = "div", Modifiers = ["Alt", "Hyper"] }, NoTimeout));
        Assert.AreEqual("modifiers[1]: expected one of (Alt|Control|ControlOrMeta|Meta|Shift)", exception.Message);
        // A channel of another type than the scheme asks for.
        var div = new ElementHandleChannel();
        exception = Assert.ThrowsAsync<ValidationException>(() => frame.EvaluateExpressionAsync(new() { Expression = "1", Arg = new() { Value = new() { H = 0 }, Handles = [div] } }, NoTimeout));
        Assert.AreEqual("arg.handles[0]: expected channel *", exception.Message);

        Assert.AreEqual(sent, _harness.ValidatedCount);
    }
}
