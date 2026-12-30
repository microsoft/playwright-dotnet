/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Microsoft.Playwright;

/// <summary>
/// <para>BrowserContexts provide a way to operate multiple independent browser sessions.</para>
/// <para>
/// If a page opens another page, e.g. with a <c>window.open</c> call, the popup will
/// belong to the parent page's browser context.
/// </para>
/// <para>
/// Playwright allows creating isolated non-persistent browser contexts with <see cref="IBrowser.NewContextAsync"/>
/// method. Non-persistent browser contexts don't write any browsing data to disk.
/// </para>
/// <code>
/// using var playwright = await Playwright.CreateAsync();<br/>
/// var browser = await playwright.Firefox.LaunchAsync(new() { Headless = false });<br/>
/// // Create a new incognito browser context<br/>
/// var context = await browser.NewContextAsync();<br/>
/// // Create a new page inside context.<br/>
/// var page = await context.NewPageAsync();<br/>
/// await page.GotoAsync("https://bing.com");<br/>
/// // Dispose context once it is no longer needed.<br/>
/// await context.CloseAsync();
/// </code>
/// </summary>
public partial interface IBrowserContext : IAsyncDisposable
{
    /// <summary>
    /// <para>
    /// **DEPRECATED** Background pages have been removed from Chromium together with Manifest
    /// V2 extensions.
    /// </para>
    /// <para>This event is not emitted.</para>
    /// </summary>
    [System.Obsolete]
    event EventHandler<IPage> BackgroundPage;

    /// <summary><para>Playwright has ability to mock clock and passage of time.</para></summary>
    public IClock Clock { get; }

    /// <summary>
    /// <para>
    /// Virtual WebAuthn authenticator for this context. Lets tests seed credentials and
    /// intercept <c>navigator.credentials.create()</c> / <c>navigator.credentials.get()</c>
    /// ceremonies.
    /// </para>
    /// </summary>
    public ICredentials Credentials { get; }

    /// <summary><para>Debugger allows to pause and resume the execution.</para></summary>
    public IDebugger Debugger { get; }

    /// <summary>
    /// <para>
    /// Emitted when Browser context gets closed. This might happen because of one of the
    /// following:
    /// </para>
    /// <list type="bullet">
    /// <item><description>Browser context is closed.</description></item>
    /// <item><description>Browser application is closed or crashed.</description></item>
    /// <item><description>The <see cref="IBrowser.CloseAsync"/> method was called.</description></item>
    /// </list>
    /// </summary>
    event EventHandler<IBrowserContext> Close;

    /// <summary>
    /// <para>
    /// Emitted when JavaScript within the page calls one of console API methods, e.g. <c>console.log</c>
    /// or <c>console.dir</c>.
    /// </para>
    /// <para>
    /// The arguments passed into <c>console.log</c> and the page are available on the <see
    /// cref="IConsoleMessage"/> event handler argument.
    /// </para>
    /// <para>**Usage**</para>
    /// <code>
    /// context.Console += async (_, msg) =&gt;<br/>
    /// {<br/>
    ///     foreach (var arg in msg.Args)<br/>
    ///         Console.WriteLine(await arg.JsonValueAsync&lt;object&gt;());<br/>
    /// };<br/>
    /// <br/>
    /// await page.EvaluateAsync("console.log('hello', 5, { foo: 'bar' })");
    /// </code>
    /// <para>
    /// If you do not need the arguments, receive the messages without argument handles.
    /// This uses less memory when there are many messages:
    /// </para>
    /// <code>context.ConsoleWithoutArgs += (_, msg) =&gt; Console.WriteLine($"{msg.Type} {msg.Text}");</code>
    /// </summary>
    event EventHandler<IConsoleMessage> Console;

    /// <summary>
    /// <para>
    /// The same as <see cref="IBrowserContext.Console"/>, but the messages have empty <see
    /// cref="IConsoleMessage.Args"/>. Argument handles are not created, unless a <see cref="IBrowserContext.Console"/>
    /// listener or <see cref="IPage.ConsoleMessagesAsync"/> needs them.
    /// </para>
    /// <para>**Usage**</para>
    /// <code>context.ConsoleWithoutArgs += (_, msg) =&gt; Console.WriteLine($"{msg.Type} {msg.Text}");</code>
    /// </summary>
    event EventHandler<IConsoleMessage> ConsoleWithoutArgs;

    /// <summary>
    /// <para>
    /// Emitted when a JavaScript dialog appears, such as <c>alert</c>, <c>prompt</c>, <c>confirm</c>
    /// or <c>beforeunload</c>. Listener **must** either <see cref="IDialog.AcceptAsync"/>
    /// or <see cref="IDialog.DismissAsync"/> the dialog - otherwise the page will <a href="https://developer.mozilla.org/en-US/docs/Web/JavaScript/EventLoop#never_blocking">freeze</a>
    /// waiting for the dialog, and actions like click will never finish.
    /// </para>
    /// <para>**Usage**</para>
    /// <code>
    /// Context.Dialog += async (_, dialog) =&gt;<br/>
    /// {<br/>
    ///     await dialog.AcceptAsync();<br/>
    /// };
    /// </code>
    /// <para>
    /// When no <see cref="IPage.Dialog"/> or <see cref="IBrowserContext.Dialog"/> listeners
    /// are present, all dialogs are automatically dismissed, except <c>beforeunload</c>
    /// dialogs, which are automatically accepted.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// When no <see cref="IPage.Dialog"/> or <see cref="IBrowserContext.Dialog"/> listeners
    /// are present, all dialogs are automatically dismissed, except <c>beforeunload</c>
    /// dialogs, which are automatically accepted.
    /// </para>
    /// </remarks>
    event EventHandler<IDialog> Dialog;

    /// <summary>
    /// <para>
    /// Emitted when a JavaScript dialog in any page belonging to this context has been
    /// closed, either by <see cref="IDialog.AcceptAsync"/>, by <see cref="IDialog.DismissAsync"/>,
    /// or manually by the user in the headed browser.
    /// </para>
    /// </summary>
    event EventHandler<IDialog> DialogClosed;

    /// <summary>
    /// <para>
    /// Emitted when attachment download started in any page belonging to this context.
    /// User can access basic file operations on downloaded content via the passed <see
    /// cref="IDownload"/> instance. See also <see cref="IPage.Download"/> to receive events
    /// about a specific page.
    /// </para>
    /// </summary>
    event EventHandler<IDownload> Download;

    /// <summary>
    /// <para>
    /// Emitted when a frame is attached in any page belonging to this context. See also
    /// <see cref="IPage.FrameAttached"/> to receive events about a specific page.
    /// </para>
    /// </summary>
    event EventHandler<IFrame> FrameAttached;

    /// <summary>
    /// <para>
    /// Emitted when a frame is detached in any page belonging to this context. See also
    /// <see cref="IPage.FrameDetached"/> to receive events about a specific page.
    /// </para>
    /// </summary>
    event EventHandler<IFrame> FrameDetached;

    /// <summary>
    /// <para>
    /// Emitted when a frame is navigated to a new url in any page belonging to this context.
    /// See also <see cref="IPage.FrameNavigated"/> to receive events about navigations
    /// in a specific page.
    /// </para>
    /// </summary>
    event EventHandler<IFrame> FrameNavigated;

    /// <summary>
    /// <para>
    /// The event is emitted when a new Page is created in the BrowserContext. The page
    /// may still be loading. The event will also fire for popup pages. See also <see cref="IPage.Popup"/>
    /// to receive events about popups relevant to a specific page.
    /// </para>
    /// <para>
    /// The earliest moment that page is available is when it has navigated to the initial
    /// url. For example, when opening a popup with <c>window.open('http://example.com')</c>,
    /// this event will fire when the network request to "http://example.com" is done and
    /// its response has started loading in the popup. If you would like to route/listen
    /// to this network request, use <see cref="IBrowserContext.RouteAsync"/> and <see cref="IBrowserContext.Request"/>
    /// respectively instead of similar methods on the <see cref="IPage"/>.
    /// </para>
    /// <code>
    /// var popup = await context.RunAndWaitForPageAsync(async =&gt;<br/>
    /// {<br/>
    ///     await page.GetByText("open new page").ClickAsync();<br/>
    /// });<br/>
    /// Console.WriteLine(await popup.EvaluateAsync&lt;string&gt;("location.href"));
    /// </code>
    /// <para>
    /// Use <see cref="IPage.WaitForLoadStateAsync"/> to wait until the page gets to a particular
    /// state (you should not need it in most cases).
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use <see cref="IPage.WaitForLoadStateAsync"/> to wait until the page gets to a particular
    /// state (you should not need it in most cases).
    /// </para>
    /// </remarks>
    event EventHandler<IPage> Page;

    /// <summary>
    /// <para>
    /// Emitted when a page in this context is closed. See also <see cref="IPage.Close"/>
    /// to receive events about a specific page.
    /// </para>
    /// </summary>
    event EventHandler<IPage> PageClose;

    /// <summary>
    /// <para>
    /// Emitted when the JavaScript <a href="https://developer.mozilla.org/en-US/docs/Web/Events/load"><c>load</c></a>
    /// event is dispatched in any page belonging to this context. See also <see cref="IPage.Load"/>
    /// to receive events about a specific page.
    /// </para>
    /// </summary>
    event EventHandler<IPage> PageLoad;

    /// <summary>
    /// <para>
    /// Emitted when exception is unhandled in any of the pages in this context. To listen
    /// for errors from a particular page, use <see cref="IPage.PageError"/> instead.
    /// </para>
    /// </summary>
    event EventHandler<IWebError> WebError;

    /// <summary>
    /// <para>
    /// Emitted when a request is issued from any pages created through this context. The
    /// <see cref="request"/> object is read-only. To only listen for requests from a particular
    /// page, use <see cref="IPage.Request"/>.
    /// </para>
    /// <para>
    /// In order to intercept and mutate requests, see <see cref="IBrowserContext.RouteAsync"/>
    /// or <see cref="IPage.RouteAsync"/>.
    /// </para>
    /// </summary>
    event EventHandler<IRequest> Request;

    /// <summary>
    /// <para>
    /// Emitted when a request fails, for example by timing out. To only listen for failed
    /// requests from a particular page, use <see cref="IPage.RequestFailed"/>.
    /// </para>
    /// <para>
    /// HTTP Error responses, such as 404 or 503, are still successful responses from HTTP
    /// standpoint, so request will complete with <see cref="IBrowserContext.RequestFinished"/>
    /// event and not with <see cref="IBrowserContext.RequestFailed"/>.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// HTTP Error responses, such as 404 or 503, are still successful responses from HTTP
    /// standpoint, so request will complete with <see cref="IBrowserContext.RequestFinished"/>
    /// event and not with <see cref="IBrowserContext.RequestFailed"/>.
    /// </para>
    /// </remarks>
    event EventHandler<IRequest> RequestFailed;

    /// <summary>
    /// <para>
    /// Emitted when a request finishes successfully after downloading the response body.
    /// For a successful response, the sequence of events is <c>request</c>, <c>response</c>
    /// and <c>requestfinished</c>. To listen for successful requests from a particular
    /// page, use <see cref="IPage.RequestFinished"/>.
    /// </para>
    /// </summary>
    event EventHandler<IRequest> RequestFinished;

    /// <summary>
    /// <para>
    /// Emitted when <see cref="response"/> status and headers are received for a request.
    /// For a successful response, the sequence of events is <c>request</c>, <c>response</c>
    /// and <c>requestfinished</c>. To listen for response events from a particular page,
    /// use <see cref="IPage.Response"/>.
    /// </para>
    /// </summary>
    event EventHandler<IResponse> Response;

    /// <summary>
    /// <para>
    /// Adds cookies into this browser context. All pages within this context will have
    /// these cookies installed. Cookies can be obtained via <see cref="IBrowserContext.CookiesAsync"/>.
    /// </para>
    /// <para>**Usage**</para>
    /// <code>await context.AddCookiesAsync(new[] { cookie1, cookie2 });</code>
    /// </summary>
    /// <param name="cookies">
    /// </param>
    Task AddCookiesAsync(IEnumerable<Cookie> cookies);

    /// <summary>
    /// <para>Adds a script which would be evaluated in one of the following scenarios:</para>
    /// <list type="bullet">
    /// <item><description>Whenever a page is created in the browser context or is navigated.</description></item>
    /// <item><description>
    /// Whenever a child frame is attached or navigated in any page in the browser context.
    /// In this case, the script is evaluated in the context of the newly attached frame.
    /// </description></item>
    /// </list>
    /// <para>
    /// The script is evaluated after the document was created but before any of its scripts
    /// were run. This is useful to amend the JavaScript environment, e.g. to seed <c>Math.random</c>.
    /// </para>
    /// <para>**Usage**</para>
    /// <para>An example of overriding <c>Math.random</c> before the page loads:</para>
    /// <code>await Context.AddInitScriptAsync(scriptPath: "preload.js");</code>
    /// <para>
    /// The order of evaluation of multiple scripts installed via <see cref="IBrowserContext.AddInitScriptAsync"/>
    /// and <see cref="IPage.AddInitScriptAsync"/> is not defined.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// The order of evaluation of multiple scripts installed via <see cref="IBrowserContext.AddInitScriptAsync"/>
    /// and <see cref="IPage.AddInitScriptAsync"/> is not defined.
    /// </para>
    /// </remarks>
    /// <param name="script">Script to be evaluated in all pages in the browser context.</param>
    /// <param name="scriptPath">Instead of specifying <paramref name="script"/>, gives the file name to load from.</param>
    Task<IAsyncDisposable> AddInitScriptAsync(string? script = default, string? scriptPath = default);

    /// <summary><para>Returns an empty list.</para></summary>
    [System.Obsolete]
    IReadOnlyList<IPage> BackgroundPages { get; }

    /// <summary>
    /// <para>
    /// Gets the browser instance that owns the context. Returns <c>null</c> if the context
    /// is created outside of normal browser, e.g. Android or Electron.
    /// </para>
    /// </summary>
    IBrowser? Browser { get; }

    /// <summary>
    /// <para>Removes cookies from context. Accepts optional filter.</para>
    /// <para>**Usage**</para>
    /// <code>
    /// await context.ClearCookiesAsync();<br/>
    /// await context.ClearCookiesAsync(new() { Name = "session-id" });<br/>
    /// await context.ClearCookiesAsync(new() { Domain = "my-origin.com" });<br/>
    /// await context.ClearCookiesAsync(new() { Path = "/api/v1" });<br/>
    /// await context.ClearCookiesAsync(new() { Name = "session-id", Domain = "my-origin.com" });
    /// </code>
    /// </summary>
    /// <param name="options">Call options</param>
    Task ClearCookiesAsync(BrowserContextClearCookiesOptions? options = default);

    /// <summary>
    /// <para>Clears all permission overrides for the browser context.</para>
    /// <para>**Usage**</para>
    /// <code>
    /// var context = await browser.NewContextAsync();<br/>
    /// await context.GrantPermissionsAsync(new[] { "clipboard-read" });<br/>
    /// // Alternatively, you can use the helper class ContextPermissions<br/>
    /// //  to specify the permissions...<br/>
    /// // do stuff ...<br/>
    /// await context.ClearPermissionsAsync();
    /// </code>
    /// </summary>
    Task ClearPermissionsAsync();

    /// <summary>
    /// <para>
    /// Closes the browser context. All the pages that belong to the browser context will
    /// be closed.
    /// </para>
    /// <para>The default browser context cannot be closed.</para>
    /// </summary>
    /// <remarks><para>The default browser context cannot be closed.</para></remarks>
    /// <param name="options">Call options</param>
    Task CloseAsync(BrowserContextCloseOptions? options = default);

    /// <summary>
    /// <para>
    /// If no URLs are specified, this method returns all cookies. If URLs are specified,
    /// only cookies that affect those URLs are returned.
    /// </para>
    /// </summary>
    /// <param name="urls">Optional list of URLs.</param>
    Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync(string urls);

    /// <summary>
    /// <para>
    /// If no URLs are specified, this method returns all cookies. If URLs are specified,
    /// only cookies that affect those URLs are returned.
    /// </para>
    /// </summary>
    /// <param name="urls">Optional list of URLs.</param>
    Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync(IEnumerable<string> urls);

    /// <summary>
    /// <para>
    /// If no URLs are specified, this method returns all cookies. If URLs are specified,
    /// only cookies that affect those URLs are returned.
    /// </para>
    /// </summary>
    Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync();

    /// <summary>
    /// <para>
    /// The method adds a function called <see cref="IBrowserContext.ExposeBindingAsync"/>
    /// on the <c>window</c> object of every frame in every page in the context. When called,
    /// the function executes <see cref="IBrowserContext.ExposeBindingAsync"/> and returns
    /// a <see cref="Task"/> which resolves to the return value of <see cref="IBrowserContext.ExposeBindingAsync"/>.
    /// If the <see cref="IBrowserContext.ExposeBindingAsync"/> returns a <see cref="Promise"/>,
    /// it will be awaited.
    /// </para>
    /// <para>
    /// The first argument of the <see cref="IBrowserContext.ExposeBindingAsync"/> function
    /// contains information about the caller: <c>{ browserContext: BrowserContext, page:
    /// Page, frame: Frame }</c>.
    /// </para>
    /// <para>See <see cref="IPage.ExposeBindingAsync"/> for page-only version.</para>
    /// <para>**Usage**</para>
    /// <para>An example of exposing page URL to all frames in all pages in the context:</para>
    /// <code>
    /// using Microsoft.Playwright;<br/>
    /// <br/>
    /// using var playwright = await Playwright.CreateAsync();<br/>
    /// var browser = await playwright.Webkit.LaunchAsync(new() { Headless = false });<br/>
    /// var context = await browser.NewContextAsync();<br/>
    /// <br/>
    /// await context.ExposeBindingAsync("pageURL", source =&gt; source.Page.Url);<br/>
    /// var page = await context.NewPageAsync();<br/>
    /// await page.SetContentAsync("&lt;script&gt;\n" +<br/>
    /// "  async function onClick() {\n" +<br/>
    /// "    document.querySelector('div').textContent = await window.pageURL();\n" +<br/>
    /// "  }\n" +<br/>
    /// "&lt;/script&gt;\n" +<br/>
    /// "&lt;button onclick=\"onClick()\"&gt;Click me&lt;/button&gt;\n" +<br/>
    /// "&lt;div&gt;&lt;/div&gt;");<br/>
    /// await page.GetByRole(AriaRole.Button).ClickAsync();
    /// </code>
    /// </summary>
    /// <param name="name">Name of the function on the window object.</param>
    /// <param name="callback">Callback function that will be called in the Playwright's context.</param>
    Task<IAsyncDisposable> ExposeBindingAsync(string name, Action callback);

    /// <summary>
    /// <para>
    /// The method adds a function called <see cref="IBrowserContext.ExposeFunctionAsync"/>
    /// on the <c>window</c> object of every frame in every page in the context. When called,
    /// the function executes <see cref="IBrowserContext.ExposeFunctionAsync"/> and returns
    /// a <see cref="Task"/> which resolves to the return value of <see cref="IBrowserContext.ExposeFunctionAsync"/>.
    /// </para>
    /// <para>
    /// If the <see cref="IBrowserContext.ExposeFunctionAsync"/> returns a <see cref="Task"/>,
    /// it will be awaited.
    /// </para>
    /// <para>See <see cref="IPage.ExposeFunctionAsync"/> for page-only version.</para>
    /// <para>**Usage**</para>
    /// <para>An example of adding a <c>sha256</c> function to all pages in the context:</para>
    /// <code>
    /// using Microsoft.Playwright;<br/>
    /// using System;<br/>
    /// using System.Security.Cryptography;<br/>
    /// using System.Threading.Tasks;<br/>
    /// <br/>
    /// class BrowserContextExamples<br/>
    /// {<br/>
    ///     public static async Task Main()<br/>
    ///     {<br/>
    ///         using var playwright = await Playwright.CreateAsync();<br/>
    ///         var browser = await playwright.Webkit.LaunchAsync(new() { Headless = false });<br/>
    ///         var context = await browser.NewContextAsync();<br/>
    /// <br/>
    ///         await context.ExposeFunctionAsync("sha256", (string input) =&gt;<br/>
    ///         {<br/>
    ///             return Convert.ToBase64String(<br/>
    ///                 SHA256.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(input)));<br/>
    ///         });<br/>
    /// <br/>
    ///         var page = await context.NewPageAsync();<br/>
    ///         await page.SetContentAsync("&lt;script&gt;\n" +<br/>
    ///         "  async function onClick() {\n" +<br/>
    ///         "    document.querySelector('div').textContent = await window.sha256('PLAYWRIGHT');\n" +<br/>
    ///         "  }\n" +<br/>
    ///         "&lt;/script&gt;\n" +<br/>
    ///         "&lt;button onclick=\"onClick()\"&gt;Click me&lt;/button&gt;\n" +<br/>
    ///         "&lt;div&gt;&lt;/div&gt;");<br/>
    /// <br/>
    ///         await page.GetByRole(AriaRole.Button).ClickAsync();<br/>
    ///         Console.WriteLine(await page.TextContentAsync("div"));<br/>
    ///     }<br/>
    /// }
    /// </code>
    /// </summary>
    /// <param name="name">Name of the function on the window object.</param>
    /// <param name="callback">Callback function that will be called in the Playwright's context.</param>
    Task<IAsyncDisposable> ExposeFunctionAsync(string name, Action callback);

    /// <summary>
    /// <para>
    /// Grants specified permissions to the browser context. Only grants corresponding permissions
    /// to the given origin if specified.
    /// </para>
    /// </summary>
    /// <param name="permissions">
    /// A list of permissions to grant.
    /// Supported permissions differ between browsers, and even between different versions
    /// of the same browser. Any permission may stop working after an update.
    /// Here are some permissions that may be supported by some browsers:
    /// <list type="bullet">
    /// <item><description><c>'accelerometer'</c></description></item>
    /// <item><description><c>'ambient-light-sensor'</c></description></item>
    /// <item><description><c>'background-sync'</c></description></item>
    /// <item><description><c>'camera'</c></description></item>
    /// <item><description><c>'clipboard-read'</c></description></item>
    /// <item><description><c>'clipboard-write'</c></description></item>
    /// <item><description><c>'geolocation'</c></description></item>
    /// <item><description><c>'gyroscope'</c></description></item>
    /// <item><description><c>'local-fonts'</c></description></item>
    /// <item><description><c>'local-network-access'</c></description></item>
    /// <item><description><c>'magnetometer'</c></description></item>
    /// <item><description><c>'microphone'</c></description></item>
    /// <item><description><c>'midi-sysex'</c> (system-exclusive midi)</description></item>
    /// <item><description><c>'midi'</c></description></item>
    /// <item><description><c>'notifications'</c></description></item>
    /// <item><description><c>'payment-handler'</c></description></item>
    /// <item><description><c>'storage-access'</c></description></item>
    /// <item><description><c>'screen-wake-lock'</c></description></item>
    /// </list>
    /// </param>
    /// <param name="options">Call options</param>
    Task GrantPermissionsAsync(IEnumerable<string> permissions, BrowserContextGrantPermissionsOptions? options = default);

    /// <summary>
    /// <para>
    /// Indicates that the browser context is in the process of closing or has already been
    /// closed.
    /// </para>
    /// </summary>
    bool IsClosed { get; }

    /// <summary>
    /// <para>CDP sessions are only supported on Chromium-based browsers.</para>
    /// <para>Returns the newly created session.</para>
    /// </summary>
    /// <remarks><para>CDP sessions are only supported on Chromium-based browsers.</para></remarks>
    /// <param name="page">
    /// Target to create new session for. For backwards-compatibility, this parameter is
    /// named <c>page</c>, but it can be a <c>Page</c> or <c>Frame</c> type.
    /// </param>
    Task<ICDPSession> NewCDPSessionAsync(IPage page);

    /// <summary>
    /// <para>CDP sessions are only supported on Chromium-based browsers.</para>
    /// <para>Returns the newly created session.</para>
    /// </summary>
    /// <remarks><para>CDP sessions are only supported on Chromium-based browsers.</para></remarks>
    /// <param name="page">
    /// Target to create new session for. For backwards-compatibility, this parameter is
    /// named <c>page</c>, but it can be a <c>Page</c> or <c>Frame</c> type.
    /// </param>
    Task<ICDPSession> NewCDPSessionAsync(IFrame page);

    /// <summary><para>Creates a new page in the browser context.</para></summary>
    /// <param name="options">Call options</param>
    Task<IPage> NewPageAsync(BrowserContextNewPageOptions? options = default);

    /// <summary><para>Returns all open pages in the context.</para></summary>
    IReadOnlyList<IPage> Pages { get; }

    /// <summary>
    /// <para>
    /// API testing helper associated with this context. Requests made with this API will
    /// use context cookies.
    /// </para>
    /// </summary>
    public IAPIRequestContext APIRequest { get; }

    /// <summary>
    /// <para>
    /// Routing provides the capability to modify network requests that are made by any
    /// page in the browser context. Once route is enabled, every request matching the url
    /// pattern will stall unless it's continued, fulfilled or aborted.
    /// </para>
    /// <para>
    /// <see cref="IBrowserContext.RouteAsync"/> will not intercept requests intercepted
    /// by Service Worker. See <a href="https://github.com/microsoft/playwright/issues/1090">this</a>
    /// issue. We recommend disabling Service Workers when using request interception by
    /// setting <see cref="IBrowser.NewContextAsync"/> to <c>'block'</c>.
    /// </para>
    /// <para>**Usage**</para>
    /// <para>An example of a naive handler that aborts all image requests:</para>
    /// <code>
    /// var context = await browser.NewContextAsync();<br/>
    /// var page = await context.NewPageAsync();<br/>
    /// await context.RouteAsync("**/*.{png,jpg,jpeg}", r =&gt; r.AbortAsync());<br/>
    /// await page.GotoAsync("https://theverge.com");<br/>
    /// await browser.CloseAsync();
    /// </code>
    /// <para>or the same snippet using a regex pattern instead:</para>
    /// <code>
    /// var context = await browser.NewContextAsync();<br/>
    /// var page = await context.NewPageAsync();<br/>
    /// await context.RouteAsync(new Regex("(\\.png$)|(\\.jpg$)"), r =&gt; r.AbortAsync());<br/>
    /// await page.GotoAsync("https://theverge.com");<br/>
    /// await browser.CloseAsync();
    /// </code>
    /// <para>
    /// It is possible to examine the request to decide the route action. For example, mocking
    /// all requests that contain some post data, and leaving all other requests as is:
    /// </para>
    /// <code>
    /// await page.RouteAsync("/api/**", async r =&gt;<br/>
    /// {<br/>
    ///     if (r.Request.PostData.Contains("my-string"))<br/>
    ///         await r.FulfillAsync(new() { Body = "mocked-data" });<br/>
    ///     else<br/>
    ///         await r.ContinueAsync();<br/>
    /// });
    /// </code>
    /// <para>
    /// Page routes (set up with <see cref="IPage.RouteAsync"/>) take precedence over browser
    /// context routes when request matches both handlers.
    /// </para>
    /// <para>To remove a route with its handler you can use <see cref="IBrowserContext.UnrouteAsync"/>.</para>
    /// <para>Enabling routing disables http cache.</para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IBrowserContext.RouteAsync"/> will not intercept requests intercepted
    /// by Service Worker. See <a href="https://github.com/microsoft/playwright/issues/1090">this</a>
    /// issue. We recommend disabling Service Workers when using request interception by
    /// setting <see cref="IBrowser.NewContextAsync"/> to <c>'block'</c>.
    /// </para>
    /// <para>Enabling routing disables http cache.</para>
    /// </remarks>
    /// <param name="url">
    /// A glob pattern, regex pattern, or predicate that receives a <see cref="URL"/> to
    /// match during routing. If <see cref="IBrowser.NewContextAsync"/> is set in the context
    /// options and the provided URL is a string that does not start with <c>*</c>, it is
    /// resolved using the <a href="https://developer.mozilla.org/en-US/docs/Web/API/URL/URL"><c>new
    /// URL()</c></a> constructor.
    /// </param>
    /// <param name="handler">handler function to route the request.</param>
    /// <param name="options">Call options</param>
    Task<IAsyncDisposable> RouteAsync(string url, Action<IRoute> handler, BrowserContextRouteOptions? options = default);

    /// <summary>
    /// <para>
    /// Routing provides the capability to modify network requests that are made by any
    /// page in the browser context. Once route is enabled, every request matching the url
    /// pattern will stall unless it's continued, fulfilled or aborted.
    /// </para>
    /// <para>
    /// <see cref="IBrowserContext.RouteAsync"/> will not intercept requests intercepted
    /// by Service Worker. See <a href="https://github.com/microsoft/playwright/issues/1090">this</a>
    /// issue. We recommend disabling Service Workers when using request interception by
    /// setting <see cref="IBrowser.NewContextAsync"/> to <c>'block'</c>.
    /// </para>
    /// <para>**Usage**</para>
    /// <para>An example of a naive handler that aborts all image requests:</para>
    /// <code>
    /// var context = await browser.NewContextAsync();<br/>
    /// var page = await context.NewPageAsync();<br/>
    /// await context.RouteAsync("**/*.{png,jpg,jpeg}", r =&gt; r.AbortAsync());<br/>
    /// await page.GotoAsync("https://theverge.com");<br/>
    /// await browser.CloseAsync();
    /// </code>
    /// <para>or the same snippet using a regex pattern instead:</para>
    /// <code>
    /// var context = await browser.NewContextAsync();<br/>
    /// var page = await context.NewPageAsync();<br/>
    /// await context.RouteAsync(new Regex("(\\.png$)|(\\.jpg$)"), r =&gt; r.AbortAsync());<br/>
    /// await page.GotoAsync("https://theverge.com");<br/>
    /// await browser.CloseAsync();
    /// </code>
    /// <para>
    /// It is possible to examine the request to decide the route action. For example, mocking
    /// all requests that contain some post data, and leaving all other requests as is:
    /// </para>
    /// <code>
    /// await page.RouteAsync("/api/**", async r =&gt;<br/>
    /// {<br/>
    ///     if (r.Request.PostData.Contains("my-string"))<br/>
    ///         await r.FulfillAsync(new() { Body = "mocked-data" });<br/>
    ///     else<br/>
    ///         await r.ContinueAsync();<br/>
    /// });
    /// </code>
    /// <para>
    /// Page routes (set up with <see cref="IPage.RouteAsync"/>) take precedence over browser
    /// context routes when request matches both handlers.
    /// </para>
    /// <para>To remove a route with its handler you can use <see cref="IBrowserContext.UnrouteAsync"/>.</para>
    /// <para>Enabling routing disables http cache.</para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IBrowserContext.RouteAsync"/> will not intercept requests intercepted
    /// by Service Worker. See <a href="https://github.com/microsoft/playwright/issues/1090">this</a>
    /// issue. We recommend disabling Service Workers when using request interception by
    /// setting <see cref="IBrowser.NewContextAsync"/> to <c>'block'</c>.
    /// </para>
    /// <para>Enabling routing disables http cache.</para>
    /// </remarks>
    /// <param name="url">
    /// A glob pattern, regex pattern, or predicate that receives a <see cref="URL"/> to
    /// match during routing. If <see cref="IBrowser.NewContextAsync"/> is set in the context
    /// options and the provided URL is a string that does not start with <c>*</c>, it is
    /// resolved using the <a href="https://developer.mozilla.org/en-US/docs/Web/API/URL/URL"><c>new
    /// URL()</c></a> constructor.
    /// </param>
    /// <param name="handler">handler function to route the request.</param>
    /// <param name="options">Call options</param>
    Task<IAsyncDisposable> RouteAsync(Regex url, Action<IRoute> handler, BrowserContextRouteOptions? options = default);

    /// <summary>
    /// <para>
    /// Routing provides the capability to modify network requests that are made by any
    /// page in the browser context. Once route is enabled, every request matching the url
    /// pattern will stall unless it's continued, fulfilled or aborted.
    /// </para>
    /// <para>
    /// <see cref="IBrowserContext.RouteAsync"/> will not intercept requests intercepted
    /// by Service Worker. See <a href="https://github.com/microsoft/playwright/issues/1090">this</a>
    /// issue. We recommend disabling Service Workers when using request interception by
    /// setting <see cref="IBrowser.NewContextAsync"/> to <c>'block'</c>.
    /// </para>
    /// <para>**Usage**</para>
    /// <para>An example of a naive handler that aborts all image requests:</para>
    /// <code>
    /// var context = await browser.NewContextAsync();<br/>
    /// var page = await context.NewPageAsync();<br/>
    /// await context.RouteAsync("**/*.{png,jpg,jpeg}", r =&gt; r.AbortAsync());<br/>
    /// await page.GotoAsync("https://theverge.com");<br/>
    /// await browser.CloseAsync();
    /// </code>
    /// <para>or the same snippet using a regex pattern instead:</para>
    /// <code>
    /// var context = await browser.NewContextAsync();<br/>
    /// var page = await context.NewPageAsync();<br/>
    /// await context.RouteAsync(new Regex("(\\.png$)|(\\.jpg$)"), r =&gt; r.AbortAsync());<br/>
    /// await page.GotoAsync("https://theverge.com");<br/>
    /// await browser.CloseAsync();
    /// </code>
    /// <para>
    /// It is possible to examine the request to decide the route action. For example, mocking
    /// all requests that contain some post data, and leaving all other requests as is:
    /// </para>
    /// <code>
    /// await page.RouteAsync("/api/**", async r =&gt;<br/>
    /// {<br/>
    ///     if (r.Request.PostData.Contains("my-string"))<br/>
    ///         await r.FulfillAsync(new() { Body = "mocked-data" });<br/>
    ///     else<br/>
    ///         await r.ContinueAsync();<br/>
    /// });
    /// </code>
    /// <para>
    /// Page routes (set up with <see cref="IPage.RouteAsync"/>) take precedence over browser
    /// context routes when request matches both handlers.
    /// </para>
    /// <para>To remove a route with its handler you can use <see cref="IBrowserContext.UnrouteAsync"/>.</para>
    /// <para>Enabling routing disables http cache.</para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IBrowserContext.RouteAsync"/> will not intercept requests intercepted
    /// by Service Worker. See <a href="https://github.com/microsoft/playwright/issues/1090">this</a>
    /// issue. We recommend disabling Service Workers when using request interception by
    /// setting <see cref="IBrowser.NewContextAsync"/> to <c>'block'</c>.
    /// </para>
    /// <para>Enabling routing disables http cache.</para>
    /// </remarks>
    /// <param name="url">
    /// A glob pattern, regex pattern, or predicate that receives a <see cref="URL"/> to
    /// match during routing. If <see cref="IBrowser.NewContextAsync"/> is set in the context
    /// options and the provided URL is a string that does not start with <c>*</c>, it is
    /// resolved using the <a href="https://developer.mozilla.org/en-US/docs/Web/API/URL/URL"><c>new
    /// URL()</c></a> constructor.
    /// </param>
    /// <param name="handler">handler function to route the request.</param>
    /// <param name="options">Call options</param>
    Task<IAsyncDisposable> RouteAsync(Func<string, bool> url, Action<IRoute> handler, BrowserContextRouteOptions? options = default);

    /// <summary>
    /// <para>
    /// If specified the network requests that are made in the context will be served from
    /// the HAR file. Read more about <a href="https://playwright.dev/dotnet/docs/mock#replaying-from-har">Replaying
    /// from HAR</a>.
    /// </para>
    /// <para>
    /// Playwright will not serve requests intercepted by Service Worker from the HAR file.
    /// See <a href="https://github.com/microsoft/playwright/issues/1090">this</a> issue.
    /// We recommend disabling Service Workers when using request interception by setting
    /// <see cref="IBrowser.NewContextAsync"/> to <c>'block'</c>.
    /// </para>
    /// </summary>
    /// <param name="har">
    /// Path to a <a href="http://www.softwareishard.com/blog/har-12-spec">HAR</a> file
    /// with prerecorded network data. If <c>path</c> is a relative path, then it is resolved
    /// relative to the current working directory.
    /// </param>
    /// <param name="options">Call options</param>
    Task RouteFromHARAsync(string har, BrowserContextRouteFromHAROptions? options = default);

    /// <summary>
    /// <para>
    /// This method allows to modify websocket connections that are made by any page in
    /// the browser context.
    /// </para>
    /// <para>
    /// Note that only <c>WebSocket</c>s created after this method was called will be routed.
    /// It is recommended to call this method before creating any pages.
    /// </para>
    /// <para>**Usage**</para>
    /// <para>
    /// Below is an example of a simple handler that blocks some websocket messages. See
    /// <see cref="IWebSocketRoute"/> for more details and examples.
    /// </para>
    /// <code>
    /// await context.RouteWebSocketAsync("/ws", ws =&gt; {<br/>
    ///   var server = ws.ConnectToServer();<br/>
    ///   ws.OnMessage(frame =&gt; {<br/>
    ///     if (frame.Text == "to-be-blocked")<br/>
    ///       return;<br/>
    ///     server.Send(frame.Text);<br/>
    ///   });<br/>
    /// });
    /// </code>
    /// </summary>
    /// <param name="url">
    /// Only WebSockets with the url matching this pattern will be routed. A string pattern
    /// can be relative to the <see cref="IBrowser.NewContextAsync"/> context option.
    /// </param>
    /// <param name="handler">Handler function to route the WebSocket.</param>
    Task RouteWebSocketAsync(string url, Action<IWebSocketRoute> handler);

    /// <summary>
    /// <para>
    /// This method allows to modify websocket connections that are made by any page in
    /// the browser context.
    /// </para>
    /// <para>
    /// Note that only <c>WebSocket</c>s created after this method was called will be routed.
    /// It is recommended to call this method before creating any pages.
    /// </para>
    /// <para>**Usage**</para>
    /// <para>
    /// Below is an example of a simple handler that blocks some websocket messages. See
    /// <see cref="IWebSocketRoute"/> for more details and examples.
    /// </para>
    /// <code>
    /// await context.RouteWebSocketAsync("/ws", ws =&gt; {<br/>
    ///   var server = ws.ConnectToServer();<br/>
    ///   ws.OnMessage(frame =&gt; {<br/>
    ///     if (frame.Text == "to-be-blocked")<br/>
    ///       return;<br/>
    ///     server.Send(frame.Text);<br/>
    ///   });<br/>
    /// });
    /// </code>
    /// </summary>
    /// <param name="url">
    /// Only WebSockets with the url matching this pattern will be routed. A string pattern
    /// can be relative to the <see cref="IBrowser.NewContextAsync"/> context option.
    /// </param>
    /// <param name="handler">Handler function to route the WebSocket.</param>
    Task RouteWebSocketAsync(Regex url, Action<IWebSocketRoute> handler);

    /// <summary>
    /// <para>
    /// This method allows to modify websocket connections that are made by any page in
    /// the browser context.
    /// </para>
    /// <para>
    /// Note that only <c>WebSocket</c>s created after this method was called will be routed.
    /// It is recommended to call this method before creating any pages.
    /// </para>
    /// <para>**Usage**</para>
    /// <para>
    /// Below is an example of a simple handler that blocks some websocket messages. See
    /// <see cref="IWebSocketRoute"/> for more details and examples.
    /// </para>
    /// <code>
    /// await context.RouteWebSocketAsync("/ws", ws =&gt; {<br/>
    ///   var server = ws.ConnectToServer();<br/>
    ///   ws.OnMessage(frame =&gt; {<br/>
    ///     if (frame.Text == "to-be-blocked")<br/>
    ///       return;<br/>
    ///     server.Send(frame.Text);<br/>
    ///   });<br/>
    /// });
    /// </code>
    /// </summary>
    /// <param name="url">
    /// Only WebSockets with the url matching this pattern will be routed. A string pattern
    /// can be relative to the <see cref="IBrowser.NewContextAsync"/> context option.
    /// </param>
    /// <param name="handler">Handler function to route the WebSocket.</param>
    Task RouteWebSocketAsync(Func<string, bool> url, Action<IWebSocketRoute> handler);

    /// <summary>
    /// <para>
    /// This setting will change the default maximum navigation time for the following methods
    /// and related shortcuts:
    /// </para>
    /// <list type="bullet">
    /// <item><description><see cref="IPage.GoBackAsync"/></description></item>
    /// <item><description><see cref="IPage.GoForwardAsync"/></description></item>
    /// <item><description><see cref="IPage.GotoAsync"/></description></item>
    /// <item><description><see cref="IPage.ReloadAsync"/></description></item>
    /// <item><description><see cref="IPage.SetContentAsync"/></description></item>
    /// <item><description><see cref="IPage.RunAndWaitForNavigationAsync"/></description></item>
    /// </list>
    /// <para>
    /// <see cref="IPage.SetDefaultNavigationTimeout"/> and <see cref="IPage.SetDefaultTimeout"/>
    /// take priority over <see cref="IBrowserContext.SetDefaultNavigationTimeout"/>.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IPage.SetDefaultNavigationTimeout"/> and <see cref="IPage.SetDefaultTimeout"/>
    /// take priority over <see cref="IBrowserContext.SetDefaultNavigationTimeout"/>.
    /// </para>
    /// </remarks>
    /// <param name="timeout">Maximum navigation time in milliseconds</param>
    void SetDefaultNavigationTimeout(float timeout);

    /// <summary>
    /// <para>
    /// This setting will change the default maximum time for all the methods accepting
    /// <see cref="IBrowserContext.SetDefaultTimeout"/> option.
    /// </para>
    /// <para>
    /// <see cref="IPage.SetDefaultNavigationTimeout"/>, <see cref="IPage.SetDefaultTimeout"/>
    /// and <see cref="IBrowserContext.SetDefaultNavigationTimeout"/> take priority over
    /// <see cref="IBrowserContext.SetDefaultTimeout"/>.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IPage.SetDefaultNavigationTimeout"/>, <see cref="IPage.SetDefaultTimeout"/>
    /// and <see cref="IBrowserContext.SetDefaultNavigationTimeout"/> take priority over
    /// <see cref="IBrowserContext.SetDefaultTimeout"/>.
    /// </para>
    /// </remarks>
    /// <param name="timeout">Maximum time in milliseconds. Pass <c>0</c> to disable timeout.</param>
    void SetDefaultTimeout(float timeout);

    /// <summary>
    /// <para>
    /// The extra HTTP headers will be sent with every request initiated by any page in
    /// the context. These headers are merged with page-specific extra HTTP headers set
    /// with <see cref="IPage.SetExtraHTTPHeadersAsync"/>. If page overrides a particular
    /// header, page-specific header value will be used instead of the browser context header
    /// value.
    /// </para>
    /// <para>
    /// <see cref="IBrowserContext.SetExtraHTTPHeadersAsync"/> does not guarantee the order
    /// of headers in the outgoing requests.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IBrowserContext.SetExtraHTTPHeadersAsync"/> does not guarantee the order
    /// of headers in the outgoing requests.
    /// </para>
    /// </remarks>
    /// <param name="headers">
    /// An object containing additional HTTP headers to be sent with every request. All
    /// header values must be strings.
    /// </param>
    Task SetExtraHTTPHeadersAsync(IEnumerable<KeyValuePair<string, string>> headers);

    /// <summary>
    /// <para>
    /// Sets the context's geolocation. Passing <c>null</c> or <c>undefined</c> emulates
    /// position unavailable.
    /// </para>
    /// <para>**Usage**</para>
    /// <code>
    /// await context.SetGeolocationAsync(new Geolocation()<br/>
    /// {<br/>
    ///     Latitude = 59.95f,<br/>
    ///     Longitude = 30.31667f<br/>
    /// });
    /// </code>
    /// <para>
    /// Consider using <see cref="IBrowserContext.GrantPermissionsAsync"/> to grant permissions
    /// for the browser context pages to read its geolocation.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// Consider using <see cref="IBrowserContext.GrantPermissionsAsync"/> to grant permissions
    /// for the browser context pages to read its geolocation.
    /// </para>
    /// </remarks>
    /// <param name="geolocation">
    /// </param>
    Task SetGeolocationAsync(Geolocation? geolocation);

    /// <summary>
    /// <para>Sets the credentials for HTTP authentication for this browser context.</para>
    /// <para>
    /// Browsers may cache credentials per origin after a successful authentication, so
    /// changing credentials for an origin that has already been authenticated may have
    /// no effect.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// Browsers may cache credentials per origin after a successful authentication, so
    /// changing credentials for an origin that has already been authenticated may have
    /// no effect.
    /// </para>
    /// </remarks>
    /// <param name="httpCredentials">
    /// Credentials for <a href="https://developer.mozilla.org/en-US/docs/Web/HTTP/Authentication">HTTP
    /// authentication</a>. If no origin is specified, the username and password are sent
    /// to any servers upon unauthorized responses.
    /// Pass an array to use different credentials for different origins. The first entry
    /// that matches the request origin is used, and entries with no origin match any request.
    /// </param>
    Task SetHTTPCredentialsAsync(HttpCredentials httpCredentials);

    /// <summary>
    /// <para>Sets the credentials for HTTP authentication for this browser context.</para>
    /// <para>
    /// Browsers may cache credentials per origin after a successful authentication, so
    /// changing credentials for an origin that has already been authenticated may have
    /// no effect.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// Browsers may cache credentials per origin after a successful authentication, so
    /// changing credentials for an origin that has already been authenticated may have
    /// no effect.
    /// </para>
    /// </remarks>
    /// <param name="httpCredentials">
    /// Credentials for <a href="https://developer.mozilla.org/en-US/docs/Web/HTTP/Authentication">HTTP
    /// authentication</a>. If no origin is specified, the username and password are sent
    /// to any servers upon unauthorized responses.
    /// Pass an array to use different credentials for different origins. The first entry
    /// that matches the request origin is used, and entries with no origin match any request.
    /// </param>
    Task SetHTTPCredentialsAsync(IEnumerable<HttpCredentials> httpCredentials);

    /// <param name="offline">
    /// Whether to emulate network being offline for the browser context.
    /// Offline emulation affects HTTP requests, such as page navigations, <c>fetch()</c>
    /// and <c>XMLHttpRequest</c>.
    /// WebSocket behavior depends on the browser and whether the connection is already
    /// established. Chromium and Firefox fail new WebSocket connections while offline,
    /// but do not close already-open connections. Chromium can defer incoming messages
    /// until the context goes back online, rather than lose them; Firefox can continue
    /// delivering messages while offline. WebKit can allow both new WebSocket connections
    /// and traffic on established connections while offline. Do not rely on offline emulation
    /// to test WebSocket message loss or connection closure.
    /// Offline emulation does not affect WebRTC traffic: established <c>RTCPeerConnection</c>s
    /// keep sending and receiving media over UDP. To test WebRTC connection loss, interrupt
    /// the connection outside the browser, for example by stopping the TURN server or using
    /// an OS-level firewall.
    /// </param>
    Task SetOfflineAsync(bool offline);

    /// <summary>
    /// <para>
    /// Returns storage state for this browser context, contains current cookies, local
    /// storage snapshot, IndexedDB snapshot, origin private file system snapshot and virtual
    /// WebAuthn credentials.
    /// </para>
    /// </summary>
    /// <param name="options">Call options</param>
    Task<string> StorageStateAsync(BrowserContextStorageStateOptions? options = default);

    /// <summary>
    /// <para>
    /// Clears the existing cookies, local storage, IndexedDB entries, origin private file
    /// system entries and virtual WebAuthn credentials, and sets the new storage state.
    /// When the storage state contains credentials, the virtual WebAuthn authenticator
    /// is installed (equivalent to <see cref="ICredentials.InstallAsync"/>), preventing
    /// all real authenticators from working in this context.
    /// </para>
    /// <para>**Usage**</para>
    /// <code>
    /// // Load storage state from a file and apply it to the context.<br/>
    /// await context.SetStorageStateAsync("state.json");
    /// </code>
    /// </summary>
    /// <param name="storageStatePath">
    /// Populates context with given storage state. This option can be used to initialize
    /// context with logged-in information obtained via <see cref="IBrowserContext.StorageStateAsync"/>.
    /// Path to the file with saved storage state.
    /// </param>
    Task SetStorageStateAsync(string storageStatePath);

    /// <summary>
    /// <para>
    /// Changes the user agent for all existing pages and pages created later in this browser
    /// context.
    /// </para>
    /// </summary>
    /// <param name="userAgent">The user agent to use in this browser context.</param>
    Task SetUserAgentAsync(string userAgent);

    public ITracing Tracing { get; }

    /// <summary>
    /// <para>
    /// Removes all routes created with <see cref="IBrowserContext.RouteAsync"/> and <see
    /// cref="IBrowserContext.RouteFromHARAsync"/>.
    /// </para>
    /// </summary>
    /// <param name="options">Call options</param>
    Task UnrouteAllAsync(BrowserContextUnrouteAllOptions? options = default);

    /// <summary>
    /// <para>
    /// Removes a route created with <see cref="IBrowserContext.RouteAsync"/>. When <see
    /// cref="IBrowserContext.UnrouteAsync"/> is not specified, removes all routes for the
    /// <see cref="IBrowserContext.UnrouteAsync"/>.
    /// </para>
    /// </summary>
    /// <param name="url">
    /// A glob pattern, regex pattern, or predicate receiving <see cref="URL"/> used to
    /// register a routing with <see cref="IBrowserContext.RouteAsync"/>.
    /// </param>
    /// <param name="handler">Optional handler function used to register a routing with <see cref="IBrowserContext.RouteAsync"/>.</param>
    Task UnrouteAsync(string url, Action<IRoute>? handler = default);

    /// <summary>
    /// <para>
    /// Removes a route created with <see cref="IBrowserContext.RouteAsync"/>. When <see
    /// cref="IBrowserContext.UnrouteAsync"/> is not specified, removes all routes for the
    /// <see cref="IBrowserContext.UnrouteAsync"/>.
    /// </para>
    /// </summary>
    /// <param name="url">
    /// A glob pattern, regex pattern, or predicate receiving <see cref="URL"/> used to
    /// register a routing with <see cref="IBrowserContext.RouteAsync"/>.
    /// </param>
    /// <param name="handler">Optional handler function used to register a routing with <see cref="IBrowserContext.RouteAsync"/>.</param>
    Task UnrouteAsync(Regex url, Action<IRoute>? handler = default);

    /// <summary>
    /// <para>
    /// Removes a route created with <see cref="IBrowserContext.RouteAsync"/>. When <see
    /// cref="IBrowserContext.UnrouteAsync"/> is not specified, removes all routes for the
    /// <see cref="IBrowserContext.UnrouteAsync"/>.
    /// </para>
    /// </summary>
    /// <param name="url">
    /// A glob pattern, regex pattern, or predicate receiving <see cref="URL"/> used to
    /// register a routing with <see cref="IBrowserContext.RouteAsync"/>.
    /// </param>
    /// <param name="handler">Optional handler function used to register a routing with <see cref="IBrowserContext.RouteAsync"/>.</param>
    Task UnrouteAsync(Func<string, bool> url, Action<IRoute>? handler = default);

    /// <summary>
    /// <para>
    /// Performs action and waits for a <see cref="IConsoleMessage"/> to be logged by in
    /// the pages in the context. If predicate is provided, it passes <see cref="IConsoleMessage"/>
    /// value into the <c>predicate</c> function and waits for <c>predicate(message)</c>
    /// to return a truthy value. Will throw an error if the page is closed before the <see
    /// cref="IBrowserContext.Console"/> event is fired.
    /// </para>
    /// </summary>
    /// <param name="options">Call options</param>
    Task<IConsoleMessage> WaitForConsoleMessageAsync(BrowserContextWaitForConsoleMessageOptions? options = default);

    /// <summary>
    /// <para>
    /// Performs action and waits for a <see cref="IConsoleMessage"/> to be logged by in
    /// the pages in the context. If predicate is provided, it passes <see cref="IConsoleMessage"/>
    /// value into the <c>predicate</c> function and waits for <c>predicate(message)</c>
    /// to return a truthy value. Will throw an error if the page is closed before the <see
    /// cref="IBrowserContext.Console"/> event is fired.
    /// </para>
    /// </summary>
    /// <param name="action">Action that triggers the event.</param>
    /// <param name="options">Call options</param>
    Task<IConsoleMessage> RunAndWaitForConsoleMessageAsync(Func<Task> action, BrowserContextRunAndWaitForConsoleMessageOptions? options = default);

    /// <summary>
    /// <para>
    /// Performs action and waits for a new <see cref="IPage"/> to be created in the context.
    /// If predicate is provided, it passes <see cref="IPage"/> value into the <c>predicate</c>
    /// function and waits for <c>predicate(event)</c> to return a truthy value. Will throw
    /// an error if the context closes before new <see cref="IPage"/> is created.
    /// </para>
    /// </summary>
    /// <param name="options">Call options</param>
    Task<IPage> WaitForPageAsync(BrowserContextWaitForPageOptions? options = default);

    /// <summary>
    /// <para>
    /// Performs action and waits for a new <see cref="IPage"/> to be created in the context.
    /// If predicate is provided, it passes <see cref="IPage"/> value into the <c>predicate</c>
    /// function and waits for <c>predicate(event)</c> to return a truthy value. Will throw
    /// an error if the context closes before new <see cref="IPage"/> is created.
    /// </para>
    /// </summary>
    /// <param name="action">Action that triggers the event.</param>
    /// <param name="options">Call options</param>
    Task<IPage> RunAndWaitForPageAsync(Func<Task> action, BrowserContextRunAndWaitForPageOptions? options = default);
}
