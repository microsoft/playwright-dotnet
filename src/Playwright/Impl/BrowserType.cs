/*
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/browserType.ts.</summary>
// .NET: no BrowserServerLauncher, no BrowserServer and no _serverLauncher: launchServer() is
// not in the .NET API.
internal class BrowserType : ChannelOwner<channels.BrowserTypeChannel, channels.BrowserTypeInitializer>, IBrowserType
{
    internal readonly HashSet<BrowserContext> _contexts = new();
    internal Playwright _playwright = null!;

    internal static BrowserType From(channels.BrowserTypeChannel browserType)
    {
        return (BrowserType)browserType._object!;
    }

    internal BrowserType(ChannelOwner parent, string type, string guid, channels.BrowserTypeInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    public string ExecutablePath
    {
        get
        {
            if (string.IsNullOrEmpty(_initializer.ExecutablePath))
            {
                throw new PlaywrightException("Browser is not supported on current platform");
            }
            return _initializer.ExecutablePath;
        }
    }

    public string Name => _initializer.Name;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IBrowser> LaunchAsync(BrowserTypeLaunchOptions? options = default) => WrapApiCallAsync<IBrowser>(async () =>
    {
        // .NET: the options have no userDataDir and no port, so there is nothing to assert.
        var defaultLaunchOptions = _playwright._defaultLaunchOptions;
        // .NET: "{ ...this._playwright._defaultLaunchOptions, ...options }" upstream.
        options = new()
        {
            Args = options?.Args ?? defaultLaunchOptions?.Args,
            ArtifactsDir = options?.ArtifactsDir ?? defaultLaunchOptions?.ArtifactsDir,
            Channel = options?.Channel ?? defaultLaunchOptions?.Channel,
            ChromiumSandbox = options?.ChromiumSandbox ?? defaultLaunchOptions?.ChromiumSandbox,
            DownloadsPath = options?.DownloadsPath ?? defaultLaunchOptions?.DownloadsPath,
            Env = options?.Env ?? defaultLaunchOptions?.Env,
            ExecutablePath = options?.ExecutablePath ?? defaultLaunchOptions?.ExecutablePath,
            FirefoxUserPrefs = options?.FirefoxUserPrefs ?? defaultLaunchOptions?.FirefoxUserPrefs,
            HandleSIGHUP = options?.HandleSIGHUP ?? defaultLaunchOptions?.HandleSIGHUP,
            HandleSIGINT = options?.HandleSIGINT ?? defaultLaunchOptions?.HandleSIGINT,
            HandleSIGTERM = options?.HandleSIGTERM ?? defaultLaunchOptions?.HandleSIGTERM,
            Headless = options?.Headless ?? defaultLaunchOptions?.Headless,
            IgnoreAllDefaultArgs = options?.IgnoreAllDefaultArgs ?? defaultLaunchOptions?.IgnoreAllDefaultArgs,
            IgnoreDefaultArgs = options?.IgnoreDefaultArgs ?? defaultLaunchOptions?.IgnoreDefaultArgs,
            Proxy = options?.Proxy ?? defaultLaunchOptions?.Proxy,
            SlowMo = options?.SlowMo ?? defaultLaunchOptions?.SlowMo,
            Timeout = options?.Timeout ?? defaultLaunchOptions?.Timeout,
            TracesDir = options?.TracesDir ?? defaultLaunchOptions?.TracesDir,
        };
        var launchOptions = ToLaunchParams(options);
        var browser = Browser.From((await _channel.LaunchAsync(launchOptions, new TimeoutSettings().LaunchTimeout(options.Timeout)).ConfigureAwait(false)).Browser);
        browser.ConnectToBrowserType(this, options);
        return browser;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IBrowserContext> LaunchPersistentContextAsync(string userDataDir, BrowserTypeLaunchPersistentContextOptions? options = default) => WrapApiCallAsync<IBrowserContext>(async () =>
    {
        // .NET: the options have no port, so there is nothing to assert.
        var defaultLaunchOptions = _playwright._defaultLaunchOptions;
        // .NET: "{ ...this._playwright._defaultLaunchOptions, ...options }" upstream. The options
        // of the selectors go into the params below, see Selectors.WithSelectorOptions().
        options = new BrowserTypeLaunchPersistentContextOptions(options!)
        {
            Args = options?.Args ?? defaultLaunchOptions?.Args,
            ArtifactsDir = options?.ArtifactsDir ?? defaultLaunchOptions?.ArtifactsDir,
            Channel = options?.Channel ?? defaultLaunchOptions?.Channel,
            ChromiumSandbox = options?.ChromiumSandbox ?? defaultLaunchOptions?.ChromiumSandbox,
            DownloadsPath = options?.DownloadsPath ?? defaultLaunchOptions?.DownloadsPath,
            Env = options?.Env ?? defaultLaunchOptions?.Env,
            ExecutablePath = options?.ExecutablePath ?? defaultLaunchOptions?.ExecutablePath,
            FirefoxUserPrefs = options?.FirefoxUserPrefs ?? defaultLaunchOptions?.FirefoxUserPrefs,
            HandleSIGHUP = options?.HandleSIGHUP ?? defaultLaunchOptions?.HandleSIGHUP,
            HandleSIGINT = options?.HandleSIGINT ?? defaultLaunchOptions?.HandleSIGINT,
            HandleSIGTERM = options?.HandleSIGTERM ?? defaultLaunchOptions?.HandleSIGTERM,
            Headless = options?.Headless ?? defaultLaunchOptions?.Headless,
            IgnoreAllDefaultArgs = options?.IgnoreAllDefaultArgs ?? defaultLaunchOptions?.IgnoreAllDefaultArgs,
            IgnoreDefaultArgs = options?.IgnoreDefaultArgs ?? defaultLaunchOptions?.IgnoreDefaultArgs,
            Proxy = options?.Proxy ?? defaultLaunchOptions?.Proxy,
            SlowMo = options?.SlowMo ?? defaultLaunchOptions?.SlowMo,
            Timeout = options?.Timeout ?? defaultLaunchOptions?.Timeout,
            TracesDir = options?.TracesDir ?? defaultLaunchOptions?.TracesDir,
        };
        await _instrumentation.RunBeforeCreateBrowserContextAsync(options).ConfigureAwait(false);

        // .NET: an options class per method. prepareBrowserContextParams() takes the options of
        // a context, and fills the context options of the params that it is given.
        var contextOptions = new BrowserNewContextOptions
        {
            AcceptDownloads = options.AcceptDownloads,
            BaseURL = options.BaseURL,
            BypassCSP = options.BypassCSP,
            ClientCertificates = options.ClientCertificates,
            ColorScheme = options.ColorScheme,
            Contrast = options.Contrast,
            DeviceScaleFactor = options.DeviceScaleFactor,
            ExtraHTTPHeaders = options.ExtraHTTPHeaders,
            ForcedColors = options.ForcedColors,
            Geolocation = options.Geolocation,
            HasTouch = options.HasTouch,
            HttpCredentials = options.HttpCredentials,
            HttpCredentialsList = options.HttpCredentialsList,
            IgnoreHTTPSErrors = options.IgnoreHTTPSErrors,
            IsMobile = options.IsMobile,
            JavaScriptEnabled = options.JavaScriptEnabled,
            Locale = options.Locale,
            Offline = options.Offline,
            Permissions = options.Permissions,
            Proxy = options.Proxy,
            RecordHarContent = options.RecordHarContent,
            RecordHarMode = options.RecordHarMode,
            RecordHarOmitContent = options.RecordHarOmitContent,
            RecordHarPath = options.RecordHarPath,
            RecordHarUrlFilter = options.RecordHarUrlFilter,
            RecordHarUrlFilterRegex = options.RecordHarUrlFilterRegex,
            RecordHarUrlFilterString = options.RecordHarUrlFilterString,
            RecordVideoDir = options.RecordVideoDir,
            RecordVideoFps = options.RecordVideoFps,
            RecordVideoSize = options.RecordVideoSize,
            ReducedMotion = options.ReducedMotion,
            ScreenSize = options.ScreenSize,
            ServiceWorkers = options.ServiceWorkers,
            StrictSelectors = options.StrictSelectors,
            TimezoneId = options.TimezoneId,
            UserAgent = options.UserAgent,
            ViewportSize = options.ViewportSize,
        };
        var persistentParams = new channels.BrowserTypeLaunchPersistentContextParams
        {
            // .NET: the launch options, which "...contextParams" has upstream.
            ExecutablePath = options.ExecutablePath,
            Args = options.Args?.ToList(),
            HandleSIGINT = options.HandleSIGINT,
            HandleSIGTERM = options.HandleSIGTERM,
            HandleSIGHUP = options.HandleSIGHUP,
            Headless = options.Headless,
            Proxy = options.Proxy != null ? new channels.LaunchOptionsProxy { Server = options.Proxy.Server, Bypass = options.Proxy.Bypass, Username = options.Proxy.Username, Password = options.Proxy.Password } : null,
            DownloadsPath = options.DownloadsPath,
            TracesDir = options.TracesDir,
            ArtifactsDir = options.ArtifactsDir,
            ChromiumSandbox = options.ChromiumSandbox,
            FirefoxUserPrefs = options.FirefoxUserPrefs?.ToDictionary(pref => pref.Key, pref => pref.Value),
            SlowMo = options.SlowMo.ToDouble(),
            // .NET: ignoreDefaultArgs is two options, IgnoreDefaultArgs and IgnoreAllDefaultArgs.
            IgnoreDefaultArgs = options.IgnoreDefaultArgs?.ToList(),
            IgnoreAllDefaultArgs = options.IgnoreAllDefaultArgs == true,
            Env = options.Env != null ? ClientHelper.EnvObjectToArray(options.Env) : null,
            Channel = options.Channel,
            UserDataDir = (Path.IsPathRooted(userDataDir) || string.IsNullOrEmpty(userDataDir)) ? userDataDir : Path.GetFullPath(userDataDir),
        };
        await BrowserContext.PrepareBrowserContextParamsAsync(contextOptions, persistentParams).ConfigureAwait(false);
        // .NET: reading the files of the client certificates ends on another thread.
        await _connection.Dispatcher.SwitchTo();
        _playwright.Selectors.WithSelectorOptions(persistentParams);
        var result = await _channel.LaunchPersistentContextAsync(persistentParams, new TimeoutSettings().LaunchTimeout(options.Timeout)).ConfigureAwait(false);
        var browser = Browser.From(result.Browser);
        // .NET: an options class per method. The browser reads the tracesDir of its launch options.
        browser.ConnectToBrowserType(this, new() { TracesDir = options.TracesDir });
        var context = BrowserContext.From(result.Context);
        await context.InitializeHarFromOptionsAsync(contextOptions).ConfigureAwait(false);
        await _instrumentation.RunAfterCreateBrowserContextAsync(context).ConfigureAwait(false);
        return context;
    });

    // .NET: the endpoint is an argument, there is no overload with "wsEndpoint" in the options.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IBrowser> ConnectAsync(string endpoint, BrowserTypeConnectOptions? options = default) => WrapApiCallAsync<IBrowser>(async () =>
    {
        return await ConnectInternalAsync(new()
        {
            Endpoint = endpoint,
            Headers = options?.Headers,
            ExposeNetwork = options?.ExposeNetwork,
            SlowMo = options?.SlowMo,
            Timeout = options?.Timeout,
        }).ConfigureAwait(false);
    });

    internal async Task<Browser> ConnectInternalAsync(ConnectOptions @params)
    {
        // .NET: the options have no launchOptions, so there is no 'x-playwright-launch-options' header.
        @params.BrowserName ??= Name;
        var browser = await Connect.ConnectToBrowserAsync(_playwright, @params).ConfigureAwait(false);
        browser.ConnectToBrowserType(this, new());
        return browser;
    }

    // .NET: the endpoint is an argument. The overloads with the options alone and with a
    // transport are not in the .NET API, and neither are isWebView and maxPageAttachTime.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IBrowser> ConnectOverCDPAsync(string endpointURL, BrowserTypeConnectOverCDPOptions? options = default) => RunOnDispatcherAsync<IBrowser>(async () =>
    {
        if (!string.IsNullOrEmpty(endpointURL) && Name != "chromium" && Name != "webkit")
        {
            throw new PlaywrightException("Connecting over CDP is only supported in Chromium and WebKit.");
        }

        var result = await _channel.ConnectOverCDPAsync(
            new()
            {
                EndpointURL = endpointURL,
                Headers = options?.Headers != null ? Headers.HeadersObjectToArray(options.Headers) : null,
                SlowMo = options?.SlowMo.ToDouble(),
                IsLocal = options?.IsLocal,
                NoDefaults = options?.NoDefaults,
                ArtifactsDir = options?.ArtifactsDir,
            },
            new TimeoutSettings().Timeout(options?.Timeout)).ConfigureAwait(false);
        return await BrowserFromConnectResultAsync(result).ConfigureAwait(false);
    });

    private async Task<Browser> BrowserFromConnectResultAsync(channels.BrowserTypeConnectOverCDPResult result)
    {
        var browser = Browser.From(result.Browser);
        browser.ConnectToBrowserType(this, new());
        if (result.DefaultContext != null)
        {
            await _instrumentation.RunAfterCreateBrowserContextAsync(BrowserContext.From(result.DefaultContext)).ConfigureAwait(false);
        }
        return browser;
    }

    private static channels.BrowserTypeLaunchParams ToLaunchParams(BrowserTypeLaunchOptions options)
    {
        return new()
        {
            Channel = options.Channel,
            ExecutablePath = options.ExecutablePath,
            Args = options.Args?.ToList(),
            HandleSIGINT = options.HandleSIGINT,
            HandleSIGTERM = options.HandleSIGTERM,
            HandleSIGHUP = options.HandleSIGHUP,
            Headless = options.Headless,
            Proxy = options.Proxy != null ? new channels.LaunchOptionsProxy { Server = options.Proxy.Server, Bypass = options.Proxy.Bypass, Username = options.Proxy.Username, Password = options.Proxy.Password } : null,
            DownloadsPath = options.DownloadsPath,
            TracesDir = options.TracesDir,
            ArtifactsDir = options.ArtifactsDir,
            ChromiumSandbox = options.ChromiumSandbox,
            FirefoxUserPrefs = options.FirefoxUserPrefs?.ToDictionary(pref => pref.Key, pref => pref.Value),
            SlowMo = options.SlowMo.ToDouble(),
            // .NET: ignoreDefaultArgs is two options, IgnoreDefaultArgs and IgnoreAllDefaultArgs.
            IgnoreDefaultArgs = options.IgnoreDefaultArgs?.ToList(),
            IgnoreAllDefaultArgs = options.IgnoreAllDefaultArgs == true,
            Env = options.Env != null ? ClientHelper.EnvObjectToArray(options.Env) : null,
        };
    }

    // .NET: no isConnectionTransport(), a transport is not an argument of ConnectOverCDPAsync().
}
