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
using System.Linq;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/playwright.ts.</summary>
internal class Playwright : ChannelOwner<channels.PlaywrightChannel, channels.PlaywrightInitializer>, IPlaywright
{
    // .NET: no _android and no _electron, they are not in the .NET API. No "errors": the
    // TimeoutError of upstream is System.TimeoutException.
    public BrowserType Chromium { get; }

    public BrowserType Firefox { get; }

    public BrowserType Webkit { get; }

    public IReadOnlyDictionary<string, BrowserNewContextOptions> Devices { get; }

    public Selectors Selectors { get; set; }

    public APIRequest APIRequest { get; }

    // Instrumentation.
    internal BrowserTypeLaunchOptions? _defaultLaunchOptions;
    internal float? _defaultContextTimeout;
    internal float? _defaultContextNavigationTimeout;

    internal Playwright(ChannelOwner parent, string type, string guid, channels.PlaywrightInitializer initializer) : base(parent, type, guid, initializer)
    {
        APIRequest = new APIRequest(this);
        Chromium = BrowserType.From(initializer.Chromium);
        Chromium._playwright = this;
        Firefox = BrowserType.From(initializer.Firefox);
        Firefox._playwright = this;
        Webkit = BrowserType.From(initializer.Webkit);
        Webkit._playwright = this;
        Devices = _connection.LocalUtils()?.Devices ?? new Dictionary<string, BrowserNewContextOptions>();
        Selectors = new Selectors(this);
    }

    internal static Playwright From(channels.PlaywrightChannel channel)
    {
        return (Playwright)channel._object!;
    }

    // .NET: the interface has the types of the API.
    IBrowserType IPlaywright.Chromium => Chromium;

    IBrowserType IPlaywright.Firefox => Firefox;

    IBrowserType IPlaywright.Webkit => Webkit;

    ISelectors IPlaywright.Selectors => Selectors;

    IAPIRequest IPlaywright.APIRequest => APIRequest;

    // .NET: "playwright[name]" upstream. The name is matched without regard to case.
    public IBrowserType this[string browserType]
        => browserType?.ToLowerInvariant() switch
        {
            Microsoft.Playwright.BrowserType.Chromium => Chromium,
            Microsoft.Playwright.BrowserType.Firefox => Firefox,
            Microsoft.Playwright.BrowserType.Webkit => Webkit,
            _ => null!,
        };

    private List<BrowserType> BrowserTypes()
    {
        return new() { Chromium, Firefox, Webkit };
    }

    internal Browser PreLaunchedBrowser()
    {
        var browser = Browser.From(_initializer.PreLaunchedBrowser!);
        browser.ConnectToBrowserType((BrowserType)this[browser._name], new());
        return browser;
    }

    internal List<BrowserContext> AllContexts()
    {
        return BrowserTypes().SelectMany(type => type._contexts).ToList();
    }

    internal List<Page> AllPages()
    {
        return AllContexts().SelectMany(context => context._pages).ToList();
    }

    // .NET: IPlaywright is IDisposable. Closing the connection makes the driver exit, see
    // Playwright.CreateAsync().
    public void Dispose()
    {
        _connection.CloseAndWait();
    }
}
