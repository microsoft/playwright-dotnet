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
using System.Text.Json;
using System.Xml;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Adapter;

namespace Microsoft.Playwright.TestAdapter;

[ExtensionUri("settings://playwright")]
[SettingsName("Playwright")]
public class PlaywrightSettingsProvider : ISettingsProvider
{
    private static PlaywrightSettingsXml? _settings = null!;

    public static void LoadViaEnvIfNeeded()
    {
        if (_settings == null)
        {
            var settings = Environment.GetEnvironmentVariable("PW_INTERNAL_ADAPTER_SETTINGS");
            if (!string.IsNullOrEmpty(settings))
            {
                _settings = JsonSerializer.Deserialize<PlaywrightSettingsXml>(settings);
            }
            else
            {
                _settings = new PlaywrightSettingsXml();
            }
        }
    }

    public static string BrowserName
    {
        get
        {
            var browserFromEnv = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSER")?.ToLowerInvariant();
            if (!string.IsNullOrEmpty(browserFromEnv))
            {
                ValidateBrowserName(browserFromEnv!, "'PLAYWRIGHT_BROWSER' environment variable");
                return browserFromEnv!;
            }
            // Other tools set BROWSER to the browser of the system, so only a browser name counts.
            var legacyBrowserFromEnv = Environment.GetEnvironmentVariable("BROWSER")?.ToLowerInvariant();
            if (legacyBrowserFromEnv != null && IsBrowserName(legacyBrowserFromEnv))
            {
                return legacyBrowserFromEnv;
            }
            if (_settings != null && !string.IsNullOrEmpty(_settings.BrowserName))
            {
                var browser = _settings.BrowserName!.ToLowerInvariant();
                ValidateBrowserName(browser, "run settings");
                return browser;
            }
            return BrowserType.Chromium;
        }
    }

    public static float? ExpectTimeout
    {
        get
        {
            if (_settings == null)
            {
                return null;
            }
            if (_settings.ExpectTimeout.HasValue)
            {
                return _settings.ExpectTimeout.Value;
            }
            return null;
        }
    }

    /// <summary>
    /// The default timeout of the contexts that the base classes create, in milliseconds.
    /// Does not apply to navigations, see <see cref="NavigationTimeout"/>.
    /// </summary>
    public static float? ActionTimeout => _settings?.ActionTimeout;

    /// <summary>
    /// The default navigation timeout of the contexts that the base classes create, in milliseconds.
    /// </summary>
    public static float? NavigationTimeout => _settings?.NavigationTimeout;

    public static string TestIdAttribute
    {
        get
        {
            if (_settings != null && !string.IsNullOrEmpty(_settings.TestIdAttribute))
            {
                return _settings.TestIdAttribute!;
            }
            return "data-testid";
        }
    }

    /// <summary>
    /// The number of browsers that a worker keeps open, one for each set of launch and connect options
    /// that its tests use. When a test needs one more, the worker closes the browser that was not used
    /// for the longest time.
    /// </summary>
    public static int MaxBrowsersPerWorker
    {
        get
        {
            var value = _settings?.MaxBrowsersPerWorker ?? 1;
            if (value < 1)
            {
                throw new ArgumentException($"Invalid MaxBrowsersPerWorker from run settings: {value}. The minimum is 1.");
            }
            return value;
        }
    }

    public static BrowserTypeLaunchOptions LaunchOptions
    {
        get
        {
            var launchOptions = new BrowserTypeLaunchOptions(_settings?.LaunchOptions ?? new());
            if (Environment.GetEnvironmentVariable("HEADED") == "1")
            {
                launchOptions.Headless = false;
            }
#pragma warning disable CS0618 // Type or member is obsolete
            else if (_settings != null && _settings.Headless.HasValue)
            {
                launchOptions.Headless = _settings.Headless.Value;
            }
#pragma warning restore CS0618 // Type or member is obsolete
            return launchOptions;
        }
    }

    public static BrowserNewContextOptions ContextOptions
    {
        get
        {
            // A fresh copy every time, so that a test class mutating the options it got
            // from ContextOptions() doesn't affect the next one.
            var contextOptions = new BrowserNewContextOptions(_settings?.ContextOptions ?? new());
            contextOptions.Locale ??= "en-US";
            contextOptions.ColorScheme ??= ColorScheme.Light;
            return contextOptions;
        }
    }

    private static bool IsBrowserName(string browserName) =>
        browserName == BrowserType.Chromium ||
        browserName == BrowserType.Firefox ||
        browserName == BrowserType.Webkit;

    private static void ValidateBrowserName(string browserName, string fromText)
    {
        if (!IsBrowserName(browserName))
        {
            throw new ArgumentException($"Invalid browser name from {fromText}.\n" +
                $"Supported browsers: '{BrowserType.Chromium}', '{BrowserType.Firefox}', and '{BrowserType.Webkit}'\n" +
                $"Actual browser: '{browserName}'");
        }
    }

    public void Load(XmlReader reader)
    {
        // NOTE: ISettingsProvider::Load is not called when there are no runsettings (either file or passed via command line).
        _settings = new PlaywrightSettingsXml(reader);
        Environment.SetEnvironmentVariable("PW_INTERNAL_ADAPTER_SETTINGS", JsonSerializer.Serialize(_settings));
    }
}

