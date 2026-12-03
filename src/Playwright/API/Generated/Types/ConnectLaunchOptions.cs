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

public partial class ConnectLaunchOptions
{
    /// <summary><para>Additional arguments to pass to the browser instance.</para></summary>
    [JsonPropertyName("args")]
    public IEnumerable<string>? Args { get; set; }

    /// <summary>
    /// <para>
    /// If specified, artifacts (traces, videos, downloads, HAR files, etc.) are saved into
    /// this directory.
    /// </para>
    /// </summary>
    [JsonPropertyName("artifactsDir")]
    public string? ArtifactsDir { get; set; }

    /// <summary><para>Browser distribution channel.</para></summary>
    [JsonPropertyName("channel")]
    public string? Channel { get; set; }

    /// <summary><para>Enable Chromium sandboxing. Defaults to <c>false</c>.</para></summary>
    [JsonPropertyName("chromiumSandbox")]
    public bool? ChromiumSandbox { get; set; }

    /// <summary><para>If specified, accepted downloads are downloaded into this directory.</para></summary>
    [JsonPropertyName("downloadsPath")]
    public string? DownloadsPath { get; set; }

    /// <summary><para>Path to a browser executable to run instead of the bundled one.</para></summary>
    [JsonPropertyName("executablePath")]
    public string? ExecutablePath { get; set; }

    /// <summary><para>Firefox user preferences.</para></summary>
    [JsonPropertyName("firefoxUserPrefs")]
    public IEnumerable<KeyValuePair<string, object>>? FirefoxUserPrefs { get; set; }

    /// <summary><para>Whether to run browser in headless mode. Defaults to <c>true</c>.</para></summary>
    [JsonPropertyName("headless")]
    public bool? Headless { get; set; }

    /// <summary>
    /// <para>
    /// If <c>true</c>, Playwright does not pass its own configurations args and only uses
    /// the ones from <c>args</c>. Defaults to <c>false</c>.
    /// </para>
    /// </summary>
    [JsonPropertyName("ignoreAllDefaultArgs")]
    public bool? IgnoreAllDefaultArgs { get; set; }

    /// <summary><para>Filters out the given default arguments.</para></summary>
    [JsonPropertyName("ignoreDefaultArgs")]
    public IEnumerable<string>? IgnoreDefaultArgs { get; set; }

    /// <summary><para>Network proxy settings.</para></summary>
    [JsonPropertyName("proxy")]
    public Proxy? Proxy { get; set; }

    /// <summary><para>Slows down Playwright operations by the specified amount of milliseconds.</para></summary>
    [JsonPropertyName("slowMo")]
    public float? SlowMo { get; set; }

    /// <summary>
    /// <para>
    /// Maximum time in milliseconds to wait for the browser instance to start. Defaults
    /// to <c>180000</c> (3 minutes).
    /// </para>
    /// </summary>
    [JsonPropertyName("timeout")]
    public float? Timeout { get; set; }
}
