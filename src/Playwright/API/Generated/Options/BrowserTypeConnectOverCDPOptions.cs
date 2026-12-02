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

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Microsoft.Playwright;

public class BrowserTypeConnectOverCDPOptions
{
    public BrowserTypeConnectOverCDPOptions() { }

    public BrowserTypeConnectOverCDPOptions(BrowserTypeConnectOverCDPOptions clone)
    {
        if (clone == null)
        {
            return;
        }

        ArtifactsDir = clone.ArtifactsDir;
        Headers = clone.Headers;
        IsLocal = clone.IsLocal;
        NoDefaults = clone.NoDefaults;
        SlowMo = clone.SlowMo;
        Timeout = clone.Timeout;
    }

    /// <summary>
    /// <para>
    /// If specified, browser artifacts (such as traces and downloads) are saved into this
    /// directory.
    /// </para>
    /// </summary>
    [JsonPropertyName("artifactsDir")]
    public string? ArtifactsDir { get; set; }

    /// <summary>
    /// <para>Additional HTTP headers to be sent with connect request. Optional.</para>
    /// <para>
    /// When <see cref="IBrowserType.ConnectOverCDPAsync"/> is an extension URL such as
    /// <c>extension://chrome</c>, the headers are not sent. They are the options of the
    /// connection:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// <c>x-playwright-extension-token</c> - the token of the extension. With the token,
    /// the user does not have to approve the connection. Without the token, the user must
    /// approve the connection before <see cref="IBrowserType.ConnectOverCDPAsync"/> expires,
    /// so set it to a value that gives the user enough time.
    /// </description></item>
    /// <item><description>
    /// <c>x-playwright-extension-client-name</c> - the name of the client that the extension
    /// shows to the user.
    /// </description></item>
    /// <item><description>
    /// <c>x-playwright-extension-tab-group</c> - pass <c>false</c> to keep the tabs out
    /// of a tab group.
    /// </description></item>
    /// <item><description><c>x-playwright-extension-tab-group-title</c> - the title of the tab group.</description></item>
    /// <item><description>
    /// <c>x-playwright-extension-tab-group-color</c> - the color of the tab group: <c>green</c>,
    /// <c>blue</c>, <c>purple</c>, <c>orange</c>, <c>pink</c>, <c>cyan</c>, <c>yellow</c>
    /// or <c>red</c>.
    /// </description></item>
    /// <item><description>
    /// <c>x-playwright-extension-background</c> - pass <c>true</c> to keep the tabs from
    /// becoming active.
    /// </description></item>
    /// <item><description>
    /// <c>x-playwright-extension-close-tabs-on-disconnect</c> - pass <c>true</c> to close
    /// the tabs of the connection when the client disconnects. This includes the tabs that
    /// the user picked for the connection.
    /// </description></item>
    /// </list>
    /// </summary>
    [JsonPropertyName("headers")]
    public IEnumerable<KeyValuePair<string, string>>? Headers { get; set; }

    /// <summary>
    /// <para>
    /// Tells Playwright that it runs on the same host as the CDP server. It will enable
    /// certain optimizations that rely upon the file system being the same between Playwright
    /// and the Browser.
    /// </para>
    /// </summary>
    [JsonPropertyName("isLocal")]
    public bool? IsLocal { get; set; }

    /// <summary>
    /// <para>
    /// When true, Playwright will not apply its default overrides to the existing default
    /// browser context. Specifically, <see cref="IBrowser.NewContextAsync"/> and font families
    /// are left at the browser's settings, focus emulation is not enabled, and media emulation
    /// options (such as <see cref="IBrowser.NewContextAsync"/>, <see cref="IBrowser.NewContextAsync"/>,
    /// <see cref="IBrowser.NewContextAsync"/>, and <see cref="IBrowser.NewContextAsync"/>)
    /// are not applied. Useful when attaching to a user's daily-driver browser where these
    /// overrides would interfere with existing browser state. New contexts created via
    /// <see cref="IBrowser.NewContextAsync"/> are not affected. Defaults to <c>false</c>.
    /// </para>
    /// </summary>
    [JsonPropertyName("noDefaults")]
    public bool? NoDefaults { get; set; }

    /// <summary>
    /// <para>
    /// Slows down Playwright operations by the specified amount of milliseconds. Useful
    /// so that you can see what is going on. Defaults to 0.
    /// </para>
    /// </summary>
    [JsonPropertyName("slowMo")]
    public float? SlowMo { get; set; }

    /// <summary>
    /// <para>
    /// Maximum time in milliseconds to wait for the connection to be established. Defaults
    /// to <c>30000</c> (30 seconds). Pass <c>0</c> to disable timeout.
    /// </para>
    /// </summary>
    [JsonPropertyName("timeout")]
    public float? Timeout { get; set; }
}
