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

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/browsercontext-locale.spec.ts.</summary>
public class BrowsercontextLocaleTests : UpstreamBrowserTest
{
    [UpstreamTest("LC-001 should affect accept-language header @smoke")]
    public async Task ShouldAffectAcceptLanguageHeader()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "fr-CH" });
        var page = await context.NewPageAsync();
        var (request, _) = await PromiseAll(
            Server.WaitForRequest("/empty.html"),
            page.GotoAsync(Server.EmptyPage));
        // WebKit on macOS reduces the language in the same way as Safari.
        var expected = BrowserName == "webkit" && IsMac && !IsFrozenWebkit ? "fr-FR" : "fr-CH";
        Assert.That(request.Headers["accept-language"].Substring(0, 5), Is.EqualTo(expected));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-002 should affect navigator.language")]
    public async Task ShouldAffectNavigatorLanguage()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "fr-FR" });
        var page = await context.NewPageAsync();
        Assert.That(await page.EvaluateAsync<string>("() => navigator.language"), Is.EqualTo("fr-FR"));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-003 should format number")]
    public async Task ShouldFormatNumber()
    {
        {
            var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "en-US" });
            var page = await context.NewPageAsync();
            await page.GotoAsync(Server.EmptyPage);
            Assert.That(await page.EvaluateAsync<string>("() => (1000000.50).toLocaleString()"), Is.EqualTo("1,000,000.5"));
            await context.CloseAsync();
        }
        {
            var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "fr-FR" });
            var page = await context.NewPageAsync();
            await page.GotoAsync(Server.EmptyPage);
            Assert.That(await page.EvaluateAsync<string>(@"() => (1000000.50).toLocaleString().replace(/\s/g, ' ')"), Is.EqualTo("1 000 000,5"));
            await context.CloseAsync();
        }
    }

    [UpstreamTest("LC-004 should format date")]
    public async Task ShouldFormatDate()
    {
        {
            var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "en-US", TimezoneId = "America/Los_Angeles" });
            var page = await context.NewPageAsync();
            await page.GotoAsync(Server.EmptyPage);
            var formatted = "Sat Nov 19 2016 10:12:34 GMT-0800 (Pacific Standard Time)";
            Assert.That(await page.EvaluateAsync<string>("() => new Date(1479579154987).toString()"), Is.EqualTo(formatted));
            await context.CloseAsync();
        }
        {
            var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "de-DE", TimezoneId = "Europe/Berlin" });
            var page = await context.NewPageAsync();
            await page.GotoAsync(Server.EmptyPage);
            var formatted = "Sat Nov 19 2016 19:12:34 GMT+0100 (Mitteleuropäische Normalzeit)";
            Assert.That(await page.EvaluateAsync<string>("() => new Date(1479579154987).toString()"), Is.EqualTo(formatted));
            await context.CloseAsync();
        }
    }

    [UpstreamTest("LC-005 should format number in popups")]
    public async Task ShouldFormatNumberInPopups()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "fr-FR" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);

        var (popup, _) = await PromiseAll(
            page.WaitForPopupAsync(),
            page.EvaluateAsync("url => window.open(url)", Server.Prefix + "/formatted-number.html"));
        await popup.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        var result = await popup.EvaluateAsync<string>("window[\"result\"]");
        Assert.That(result, Is.EqualTo("1 000 000,5"));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-006 should affect navigator.language in popups")]
    public async Task ShouldAffectNavigatorLanguageInPopups()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "fr-FR" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        var (popup, _) = await PromiseAll(
            page.WaitForPopupAsync(),
            page.EvaluateAsync("url => window.open(url)", Server.Prefix + "/formatted-number.html"));
        await popup.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
        var result = await popup.EvaluateAsync<string>("window.initialNavigatorLanguage");
        Assert.That(result, Is.EqualTo("fr-FR"));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-007 should work for multiple pages sharing same process")]
    public async Task ShouldWorkForMultiplePagesSharingSameProcess()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "ru-RU" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        var (popup, _) = await PromiseAll(
            page.WaitForPopupAsync(),
            page.EvaluateAsync("url => { window.open(url); }", Server.EmptyPage));
        (popup, _) = await PromiseAll(
            popup.WaitForPopupAsync(),
            popup.EvaluateAsync("url => { window.open(url); }", Server.EmptyPage));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-008 should be isolated between contexts")]
    public async Task ShouldBeIsolatedBetweenContexts()
    {
        Info.Slow();

        var context1 = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "en-US" });
        var promises = new List<Task<IPage>>();
        // By default firefox limits number of child web processes to 8.
        for (var i = 0; i < 8; i++)
        {
            promises.Add(context1.NewPageAsync());
        }
        await PromiseAll(promises);

        var context2 = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "ru-RU" });
        var page2 = await context2.NewPageAsync();

        const string localeNumber = "() => (1000000.50).toLocaleString()";
        var numbers = await PromiseAll(context1.Pages.Select(page => page.EvaluateAsync<string>(localeNumber)));

        foreach (var value in numbers)
        {
            Assert.That(value, Is.EqualTo("1,000,000.5"));
        }
        Assert.That(await page2.EvaluateAsync<string>(localeNumber), Is.EqualTo("1 000 000,5"));

        await PromiseAll(
            context1.CloseAsync(),
            context2.CloseAsync());
    }

    [UpstreamTest("LC-009 should not change default locale in another context")]
    public async Task ShouldNotChangeDefaultLocaleInAnotherContext()
    {
        async Task<string> getContextLocale(IBrowserContext context)
        {
            var page = await context.NewPageAsync();
            return await page.EvaluateAsync<string>("() => (new Intl.NumberFormat()).resolvedOptions().locale");
        }

        string defaultLocale;
        {
            var context = await Browser.NewContextAsync(ContextOptions());
            defaultLocale = await getContextLocale(context);
            await context.CloseAsync();
        }
        var localeOverride = defaultLocale == "es-MX" ? "de-DE" : "es-MX";
        {
            var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = localeOverride });
            Assert.That(await getContextLocale(context), Is.EqualTo(localeOverride));
            await context.CloseAsync();
        }
        {
            var context = await Browser.NewContextAsync(ContextOptions());
            Assert.That(await getContextLocale(context), Is.EqualTo(defaultLocale));
            await context.CloseAsync();
        }
    }

    [UpstreamTest("LC-010 should propagate locale to workers")]
    public async Task ShouldPropagateLocaleToWorkers()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "ru-RU" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        // .NET: Promise.all of four promises is a PromiseAll of the first three, inside a PromiseAll with the fourth.
        var ((msg, languages, request), _) = await PromiseAll(
            PromiseAll(
                page.WaitForConsoleMessageAsync(new() { Predicate = e => e.Text.StartsWith("locale:", StringComparison.Ordinal) }),
                page.WaitForConsoleMessageAsync(new() { Predicate = e => e.Text.StartsWith("languages:", StringComparison.Ordinal) }),
                Server.WaitForRequest("/title.html")),
            page.EvaluateAsync(@"url => new Worker(URL.createObjectURL(new Blob([`
      console.log(""locale:"" + Intl.NumberFormat().resolvedOptions().locale);
      console.log(""languages:"" + navigator.languages);
      fetch(${JSON.stringify(url)});
    `], { type: 'application/javascript' })))", Server.Prefix + "/title.html"));
        if (BrowserName == "webkit")
        {
            // Webkit on Ubuntu is "ru-RU", and on other platforms is "ru"
            Assert.That(msg.Text, Does.Contain("locale:ru"));
            Assert.That(languages.Text, Does.Contain("languages:ru"));
        }
        else
        {
            Assert.That(msg.Text, Is.EqualTo("locale:ru-RU"));
            Assert.That(languages.Text, Is.EqualTo("languages:ru-RU"));
        }
        // WebKit on macOS reduces the language in the same way as Safari.
        if (BrowserName == "webkit" && IsMac && !IsFrozenWebkit)
        {
            Assert.That(request.Headers["accept-language"], Is.EqualTo("ru"));
        }
        else
        {
            Assert.That(request.Headers["accept-language"], Does.Contain("ru-RU"));
        }
        await context.CloseAsync();
    }

    [UpstreamTest("LC-011 should affect Intl.DateTimeFormat().resolvedOptions().locale")]
    public async Task ShouldAffectIntlDateTimeFormatResolvedOptionsLocale()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "en-GB" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        Assert.That(await page.EvaluateAsync<string>("() => (new Intl.DateTimeFormat()).resolvedOptions().locale"), Is.EqualTo("en-GB"));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-012 should send user Accept-Language header")]
    public async Task ShouldSendUserAcceptLanguageHeader()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "en-GB" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        {
            var reqPromise = Server.WaitForRequest("/empty.html");
            await page.EvaluateAsync(@"async url => {
      await fetch(url, {
        headers: {
          'Content-Type': 'application/json',
          'Accept-Language': 'de'
        },
      });
    }", Server.EmptyPage);
            var req = await reqPromise;
            Assert.That(req.Headers["accept-language"], Is.EqualTo("de"));
        }
        {
            var reqPromise = Server.WaitForRequest("/empty.html");
            await page.EvaluateAsync(@"async url => {
      await fetch(url, {
        headers: {
          'Content-Type': 'application/json'
        },
      });
    }", Server.EmptyPage);
            var req = await reqPromise;
            Assert.That(req.Headers["accept-language"], Does.Contain("en-GB"));
        }
        await context.CloseAsync();
    }

    [UpstreamTest("LC-013 should send Accept-Language header on WebSocket handshake")]
    public async Task ShouldSendAcceptLanguageHeaderOnWebSocketHandshake()
    {
        Info.Fixme(BrowserName == "chromium" && BrowserMajorVersion < 151, "Chromium before 151 sends the browser Accept-Language instead of the emulated locale on WebSocket handshake");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "en-GB" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        var reqPromise = Server.WaitForWebSocketConnectionRequest();
        await page.EvaluateAsync("port => { new WebSocket(`ws://localhost:${port}/ws`); }", Server.Port);
        var req = await reqPromise;
        Assert.That(req.Headers["accept-language"], Does.Contain("en-GB"));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-014 should send Accept-Language header on WebSocket handshake from a worker")]
    public async Task ShouldSendAcceptLanguageHeaderOnWebSocketHandshakeFromAWorker()
    {
        Info.Fixme(BrowserName == "chromium" && BrowserMajorVersion < 151, "Chromium before 151 sends the browser Accept-Language instead of the emulated locale on WebSocket handshake");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = "en-GB" });
        var page = await context.NewPageAsync();
        await page.GotoAsync(Server.EmptyPage);
        var reqPromise = Server.WaitForWebSocketConnectionRequest();
        await page.EvaluateAsync(@"port => {
    const code = `new WebSocket(${JSON.stringify(`ws://localhost:${port}/ws`)});`;
    new Worker(URL.createObjectURL(new Blob([code], { type: 'text/javascript' })));
  }", Server.Port);
        var req = await reqPromise;
        Assert.That(req.Headers["accept-language"], Does.Contain("en-GB"));
        await context.CloseAsync();
    }

    public record BrowserLocale(string Header, string Language, string Intl, string Formatted);

    public record StockLocale(string Locale, string Currency, BrowserLocale Chromium, BrowserLocale Firefox, BrowserLocale Webkit)
    {
        public BrowserLocale this[string browserName] => browserName switch
        {
            "chromium" => Chromium,
            "firefox" => Firefox,
            "webkit" => Webkit,
            _ => throw new ArgumentException($"Unknown browser: {browserName}", nameof(browserName)),
        };
    }

    // What the stock browsers use when the operating system language is `locale`:
    // - Chrome: IDS_ACCEPT_LANGUAGES in components/strings/components_locale_settings_*.xtb, Intl uses the UI language.
    // - Firefox: locale_service_default_accept_languages() in intl/locale/rust/locale_service_glue, Intl uses the OS region
    //   and SpiderMonkey maps zh-CN to zh-Hans-CN, see oldStyleLanguageTagMappings.
    // - WebKit: measured in Safari 27.2 on macOS.
    private static readonly StockLocale[] StockLocales =
    [
        new("en-US", "USD",
            new("en-US,en;q=0.9", "en-US", "en-US", "$1,234,567.89"),
            new("en-US,en;q=0.9", "en-US", "en-US", "$1,234,567.89"),
            new("en-US,en;q=0.9", "en-US", "en-US", "$1,234,567.89")),
        new("en-GB", "GBP",
            new("en-GB,en-US;q=0.9,en;q=0.8", "en-GB", "en-GB", "£1,234,567.89"),
            new("en-GB,en;q=0.9", "en-GB", "en-GB", "£1,234,567.89"),
            new("en-GB,en;q=0.9", "en-GB", "en-GB", "£1,234,567.89")),
        new("de-CH", "CHF",
            new("de-DE,de;q=0.9,en-US;q=0.8,en;q=0.7", "de-DE", "de", "1.234.567,89 CHF"),
            new("de,en-US;q=0.9,en;q=0.8", "de", "de-CH", "CHF 1'234'567.89"),
            new("de-DE,de;q=0.9", "de-DE", "de-DE", "1.234.567,89 CHF")),
        new("fr-CA", "CAD",
            new("fr-FR,fr;q=0.9,en-US;q=0.8,en;q=0.7", "fr-FR", "fr", "1 234 567,89 $CA"),
            new("fr,fr-FR;q=0.9,en-US;q=0.8,en;q=0.7", "fr", "fr-CA", "1 234 567,89 $"),
            new("fr-CA,fr;q=0.9", "fr-CA", "fr-CA", "1 234 567,89 $")),
        new("pt-BR", "BRL",
            new("pt-BR,pt;q=0.9,en-US;q=0.8,en;q=0.7", "pt-BR", "pt-BR", "R$ 1.234.567,89"),
            new("pt-BR,pt;q=0.9,en-US;q=0.8,en;q=0.7", "pt-BR", "pt-BR", "R$ 1.234.567,89"),
            new("pt-BR,pt;q=0.9", "pt-BR", "pt-BR", "R$ 1.234.567,89")),
        new("ru-RU", "RUB",
            new("ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7", "ru-RU", "ru", "1 234 567,89 ₽"),
            new("ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7", "ru-RU", "ru-RU", "1 234 567,89 ₽"),
            new("ru", "ru", "ru", "1 234 567,89 ₽")),
        new("ja-JP", "JPY",
            new("ja,en-US;q=0.9,en;q=0.8", "ja", "ja", "¥1,234,568"),
            new("ja,en-US;q=0.9,en;q=0.8", "ja", "ja-JP", "¥1,234,568"),
            new("ja", "ja", "ja", "¥1,234,568")),
        new("zh-CN", "CNY",
            new("zh-CN,zh;q=0.9", "zh-CN", "zh-CN", "¥1,234,567.89"),
            new("zh-CN,zh;q=0.9,zh-TW;q=0.8,zh-HK;q=0.7,en-US;q=0.6,en;q=0.5", "zh-CN", "zh-Hans-CN", "¥1,234,567.89"),
            new("zh-CN,zh-Hans;q=0.9", "zh-CN", "zh-CN", "¥1,234,567.89")),
        new("zh-Hans-CN", "CNY",
            new("zh-CN,zh;q=0.9", "zh-CN", "zh-CN", "¥1,234,567.89"),
            new("zh-CN,zh;q=0.9,zh-TW;q=0.8,zh-HK;q=0.7,en-US;q=0.6,en;q=0.5", "zh-CN", "zh-Hans-CN", "¥1,234,567.89"),
            new("zh-CN,zh-Hans;q=0.9", "zh-CN", "zh-CN", "¥1,234,567.89")),
        new("ar-EG", "EGP",
            new("ar,en-US;q=0.9,en;q=0.8", "ar", "ar", "1,234,567.89 ج.م."),
            new("ar,en-US;q=0.9,en;q=0.8", "ar", "ar-EG", "١٬٢٣٤٬٥٦٧٫٨٩ ج.م."),
            new("ar", "ar", "ar", "1,234,567.89 ج.م.")),
    ];

    // ICU versions differ in space characters, bidi marks, apostrophes and yen sign width.
    private static string NormalizeCurrency(string text) =>
        Regex.Replace(Regex.Replace(text, "[\u00a0\u202f]", " "), "[\u061c\u200e\u200f]", "").Replace('\u2019', '\'').Replace('\uffe5', '\u00a5');

    [UpstreamTest("LC-015 should send the same Accept-Language header as the stock browser for ${locale}")]
    [TestCaseSource(nameof(StockLocales))]
    public async Task ShouldSendTheSameAcceptLanguageHeaderAsTheStockBrowserFor(StockLocale stock)
    {
        var locale = stock.Locale;
        Info.Skip(IsFrozenWebkit);
        Info.Fixme(BrowserName == "webkit", "Only the emulated locale is sent, Safari reduces it and adds the fallback languages");
        Info.Fixme(BrowserName == "chromium" || BrowserName == "firefox", "Only the emulated locale is sent, without the fallback languages");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = locale });
        var page = await context.NewPageAsync();
        var (request, _) = await PromiseAll(
            Server.WaitForRequest("/empty.html"),
            page.GotoAsync(Server.EmptyPage));
        Assert.That(request.Headers["accept-language"], Is.EqualTo(stock[BrowserName].Header));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-016 should have the same navigator.language as the stock browser for ${locale}")]
    [TestCaseSource(nameof(StockLocales))]
    public async Task ShouldHaveTheSameNavigatorLanguageAsTheStockBrowserFor(StockLocale stock)
    {
        var locale = stock.Locale;
        Info.Skip(IsFrozenWebkit);
        Info.Fixme(BrowserName == "webkit" && !IsMac, "The emulated locale is not reduced in the same way as in Safari");
        Info.Fixme((BrowserName == "chromium" || BrowserName == "firefox") && new[] { "de-CH", "fr-CA", "ja-JP", "zh-Hans-CN", "ar-EG" }.Contains(locale), "The emulated locale is used as is");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = locale });
        var page = await context.NewPageAsync();
        Assert.That(await page.EvaluateAsync<string>("() => navigator.language"), Is.EqualTo(stock[BrowserName].Language));
        await context.CloseAsync();
    }

    [UpstreamTest("LC-017 should have the same default Intl locale as the stock browser for ${locale}")]
    [TestCaseSource(nameof(StockLocales))]
    public async Task ShouldHaveTheSameDefaultIntlLocaleAsTheStockBrowserFor(StockLocale stock)
    {
        var locale = stock.Locale;
        var currency = stock.Currency;
        Info.Skip(IsFrozenWebkit);
        Info.Fixme(BrowserName == "webkit" && !IsMac, "The emulated locale is not reduced in the same way as in Safari");
        Info.Fixme(BrowserName == "chromium" && new[] { "de-CH", "fr-CA", "ru-RU", "ja-JP", "zh-Hans-CN", "ar-EG" }.Contains(locale), "Chrome uses its UI language");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { Locale = locale });
        var page = await context.NewPageAsync();
        var result = await page.EvaluateAsync<JsonElement>(@"currency => ({
      intl: new Intl.NumberFormat().resolvedOptions().locale,
      // No explicit locale, so that the default one is used.
      formatted: new Intl.NumberFormat(undefined, { style: 'currency', currency }).format(1234567.891),
    })", currency);
        ExpectToEqual(new { intl = result.GetProperty("intl").GetString(), formatted = NormalizeCurrency(result.GetProperty("formatted").GetString()) }, new
        {
            intl = stock[BrowserName].Intl,
            formatted = stock[BrowserName].Formatted,
        });
        await context.CloseAsync();
    }
}
