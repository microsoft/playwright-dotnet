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

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Playwright.Helpers;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/browser.ts.</summary>
internal class Browser : ChannelOwner<channels.BrowserChannel, channels.BrowserInitializer>, IBrowser
{
    internal List<BrowserContext> _contexts = new();
    private volatile bool _isConnected = true;
    private readonly ManualPromise<bool> _closedPromise;
    // .NET: the driver is another process, and its browsers are gone when the connection to it closes.
    private readonly EventHandler<Exception>? _onConnectionClosed;
    internal bool _shouldCloseConnectionOnClose;
    internal BrowserType _browserType = null!;
    private BrowserTypeLaunchOptions _options = new();
    internal readonly string _name;
    internal readonly string _browserName;
    // .NET: no _path, startTracing() and stopTracing() are not in the .NET API.
    internal string? _closeReason;

    internal static Browser From(channels.BrowserChannel browser)
    {
        return (Browser)browser._object!;
    }

    internal Browser(ChannelOwner parent, string type, string guid, channels.BrowserInitializer initializer) : base(parent, type, guid, initializer)
    {
        _name = initializer.Name;
        _browserName = initializer.BrowserName;
        _channel.Context += e => DidCreateContext(BrowserContext.From(e.Context));
        _channel.Close += _ => DidClose();
        _closedPromise = new ManualPromise<bool>(_connection.Dispatcher);
        EventHandler<IBrowser>? onDisconnected = null;
        onDisconnected = (_, _) =>
        {
            Disconnected -= onDisconnected;
            _closedPromise.Resolve(true);
        };
        Disconnected += onDisconnected;
        if (!_connection.IsRemote())
        {
            _onConnectionClosed = (_, _) => DidClose();
            _connection.Closed += _onConnectionClosed;
        }
    }

    public event EventHandler<IBrowserContext>? Context;

    public event EventHandler<IBrowser>? Disconnected;

    public IBrowserType BrowserType => _browserType;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IBrowserContext> NewContextAsync(BrowserNewContextOptions? options = default) => RunOnDispatcherAsync<IBrowserContext>(async () =>
    {
        return await InnerNewContextAsync(options).ConfigureAwait(false);
    });

    // .NET: no _newContextForReuse() and no _disconnectFromReusedContext(), they are for the
    // test runner. So _innerNewContext() has no forReuse.
    internal async Task<BrowserContext> InnerNewContextAsync(BrowserNewContextOptions? userOptions)
    {
        // .NET: "_withSelectorOptions(userOptions)" makes a copy of the options with the options
        // of the selectors. An options class can not get more properties, so the copy is made
        // here, and the options of the selectors go into the params below.
        var options = new BrowserNewContextOptions(userOptions!);
        await _instrumentation.RunBeforeCreateBrowserContextAsync(options).ConfigureAwait(false);
        var contextOptions = new channels.BrowserNewContextParams();
        await BrowserContext.PrepareBrowserContextParamsAsync(options, contextOptions).ConfigureAwait(false);
        // .NET: reading the files of the storage state and of the client certificates ends on
        // another thread.
        await _connection.Dispatcher.SwitchTo();
        _browserType._playwright.Selectors.WithSelectorOptions(contextOptions);
        var response = await _channel.NewContextAsync(contextOptions, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        var context = BrowserContext.From(response.Context);
        await context.InitializeHarFromOptionsAsync(options).ConfigureAwait(false);
        await _instrumentation.RunAfterCreateBrowserContextAsync(context).ConfigureAwait(false);
        await _connection.Dispatcher.SwitchTo();
        return context;
    }

    // .NET: an options class per method, so the launch options are BrowserTypeLaunchOptions
    // for every caller. No logger.
    internal void ConnectToBrowserType(BrowserType browserType, BrowserTypeLaunchOptions browserOptions)
    {
        // Note: when using connect(), `browserType` is different from `this._parent`.
        // This is why browser type is not wired up in the constructor,
        // and instead this separate method is called later on.
        _browserType = browserType;
        _options = browserOptions;
        foreach (var context in _contexts)
        {
            SetupBrowserContext(context);
        }
    }

    private void DidCreateContext(BrowserContext context)
    {
        context._browser = this;
        CopyOnWrite.Add(ref _contexts, context);
        // Note: when connecting to a browser, initial contexts arrive before `browserType` is set,
        // and will be configured later in `_connectToBrowserType`.
        if (_browserType != null)
        {
            SetupBrowserContext(context);
        }
        Context?.Invoke(this, context);
    }

    private void SetupBrowserContext(BrowserContext context)
    {
        context.Tracing._tracesDir = _options.TracesDir;
        context.APIRequest._tracing._tracesDir = _options.TracesDir;
        _browserType._contexts.Add(context);
        _browserType._playwright.Selectors._contextsForSelectors.Add(context);
        // .NET: SetDefaultTimeout() of the API takes a float, and these can be undefined.
        context._timeoutSettings.SetDefaultTimeout(_browserType._playwright._defaultContextTimeout);
        context._timeoutSettings.SetDefaultNavigationTimeout(_browserType._playwright._defaultContextNavigationTimeout);
    }

    // .NET: an array, as before.
    public IReadOnlyList<IBrowserContext> Contexts => _contexts.ToArray();

    public string Version => _initializer.Version;

    // .NET: the options have no metadata.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<BrowserBindResult> BindAsync(string title, BrowserBindOptions? options = default)
    {
        var result = await _channel.StartServerAsync(new() { Title = title, WorkspaceDir = options?.WorkspaceDir, Host = options?.Host, Port = options?.Port }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return new() { Endpoint = result.Endpoint };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task UnbindAsync()
    {
        await _channel.StopServerAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IPage> NewPageAsync(BrowserNewPageOptions? options = default) => WrapApiCallAsync<IPage>(
        async () =>
        {
            // .NET: an options class per method.
            var context = (BrowserContext)await NewContextAsync(new()
            {
                AcceptDownloads = options?.AcceptDownloads,
                BaseURL = options?.BaseURL,
                BypassCSP = options?.BypassCSP,
                ClientCertificates = options?.ClientCertificates,
                ColorScheme = options?.ColorScheme,
                Contrast = options?.Contrast,
                DeviceScaleFactor = options?.DeviceScaleFactor,
                ExtraHTTPHeaders = options?.ExtraHTTPHeaders,
                ForcedColors = options?.ForcedColors,
                Geolocation = options?.Geolocation,
                HasTouch = options?.HasTouch,
                HttpCredentials = options?.HttpCredentials,
                HttpCredentialsList = options?.HttpCredentialsList,
                IgnoreHTTPSErrors = options?.IgnoreHTTPSErrors,
                IsMobile = options?.IsMobile,
                JavaScriptEnabled = options?.JavaScriptEnabled,
                Locale = options?.Locale,
                Offline = options?.Offline,
                Permissions = options?.Permissions,
                Proxy = options?.Proxy,
                RecordHarContent = options?.RecordHarContent,
                RecordHarMode = options?.RecordHarMode,
                RecordHarOmitContent = options?.RecordHarOmitContent,
                RecordHarPath = options?.RecordHarPath,
                RecordHarUrlFilter = options?.RecordHarUrlFilter,
                RecordHarUrlFilterRegex = options?.RecordHarUrlFilterRegex,
                RecordHarUrlFilterString = options?.RecordHarUrlFilterString,
                RecordVideoDir = options?.RecordVideoDir,
                RecordVideoFps = options?.RecordVideoFps,
                RecordVideoSize = options?.RecordVideoSize,
                ReducedMotion = options?.ReducedMotion,
                ScreenSize = options?.ScreenSize,
                ServiceWorkers = options?.ServiceWorkers,
                StorageState = options?.StorageState,
                StorageStatePath = options?.StorageStatePath,
                StrictSelectors = options?.StrictSelectors,
                TimezoneId = options?.TimezoneId,
                UserAgent = options?.UserAgent,
                ViewportSize = options?.ViewportSize,
            }).ConfigureAwait(false);
            var page = (Page)await context.NewPageAsync().ConfigureAwait(false);
            page._ownedContext = context;
            context._ownerPage = page;
            return page;
        },
        new() { Title = "Create page" });

    public bool IsConnected => _isConnected;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ICDPSession> NewBrowserCDPSessionAsync()
    {
        return CDPSession.From((await _channel.NewBrowserCDPSessionAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Session);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task CloseAsync(BrowserCloseOptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        _closeReason = options?.Reason;
        try
        {
            if (_shouldCloseConnectionOnClose)
            {
                _connection.Close();
            }
            else
            {
                await _channel.CloseAsync(new() { Reason = options?.Reason }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            }
            await _closedPromise.Task.ConfigureAwait(false);
        }
        catch (Exception e)
        {
            if (Errors.IsTargetClosedError(e))
            {
                return;
            }
            throw;
        }
    });

    internal void DidClose()
    {
        if (_onConnectionClosed != null)
        {
            if (!_isConnected)
            {
                return;
            }
            _connection.Closed -= _onConnectionClosed;
        }
        _isConnected = false;
        Disconnected?.Invoke(this, this);
    }
}
