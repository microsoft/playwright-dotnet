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

using System.Xml;
using Microsoft.Playwright.TestAdapter;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>
/// The parser of the Playwright section of a .runsettings file. These tests give it the XML
/// directly; the adapters are tested end to end in Playwright.TestingHarnessTest.
/// </summary>
// See https://github.com/microsoft/playwright-dotnet/issues/3431
public class PlaywrightSettingsXmlTests
{
    private static PlaywrightSettingsXml Parse(string playwrightSection)
    {
        using var reader = XmlReader.Create(new StringReader(playwrightSection));
        return new PlaywrightSettingsXml(reader);
    }

    [DotNetTest]
    public void ShouldParseTheShorthandWithSingleQuotes()
    {
        var settings = Parse(@"
            <Playwright>
              <LaunchOptions>
                <Args>['--first', '--second']</Args>
              </LaunchOptions>
              <ContextOptions>
                <ExtraHTTPHeaders>{'X-Owner': 'me'}</ExtraHTTPHeaders>
              </ContextOptions>
            </Playwright>");
        Assert.That(settings.LaunchOptions.Args, Is.EqualTo(new[] { "--first", "--second" }));
        Assert.That(settings.ContextOptions.ExtraHTTPHeaders.Single(header => header.Key == "X-Owner").Value, Is.EqualTo("me"));
    }

    [DotNetTest]
    public void ShouldKeepApostrophesInJsonValues()
    {
        var settings = Parse(@"
            <Playwright>
              <LaunchOptions>
                <Args>[""--user-agent=Bob's bot""]</Args>
              </LaunchOptions>
              <ContextOptions>
                <ExtraHTTPHeaders>{""X-Owner"": ""O'Brien""}</ExtraHTTPHeaders>
              </ContextOptions>
            </Playwright>");
        Assert.That(settings.LaunchOptions.Args, Is.EqualTo(new[] { "--user-agent=Bob's bot" }));
        Assert.That(settings.ContextOptions.ExtraHTTPHeaders.Single(header => header.Key == "X-Owner").Value, Is.EqualTo("O'Brien"));
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3423
    [DotNetTest]
    public void ShouldParseMaxBrowsersPerWorker()
    {
        Assert.That(Parse("<Playwright><MaxBrowsersPerWorker>3</MaxBrowsersPerWorker></Playwright>").MaxBrowsersPerWorker, Is.EqualTo(3));
        Assert.That(Parse("<Playwright></Playwright>").MaxBrowsersPerWorker, Is.Null);
    }

    [DotNetTest]
    public void ShouldAcceptEnumValuesByTheirCSharpName()
    {
        Assert.That(Parse("<Playwright><ContextOptions><ColorScheme>dark</ColorScheme></ContextOptions></Playwright>").ContextOptions.ColorScheme, Is.EqualTo(ColorScheme.Dark));
        Assert.That(Parse("<Playwright><ContextOptions><ColorScheme>Dark</ColorScheme></ContextOptions></Playwright>").ContextOptions.ColorScheme, Is.EqualTo(ColorScheme.Dark));
        Assert.That(Parse("<Playwright><ContextOptions><ColorScheme>no-preference</ColorScheme></ContextOptions></Playwright>").ContextOptions.ColorScheme, Is.EqualTo(ColorScheme.NoPreference));
        Assert.That(Parse("<Playwright><ContextOptions><ColorScheme>nopreference</ColorScheme></ContextOptions></Playwright>").ContextOptions.ColorScheme, Is.EqualTo(ColorScheme.NoPreference));
        Assert.Throws<ArgumentException>(() => Parse("<Playwright><ContextOptions><ColorScheme>purple</ColorScheme></ContextOptions></Playwright>"));
    }

    [DotNetTest]
    public void ShouldNotReadTheChildrenOfAnUnknownElementAsSettings()
    {
        // No whitespace between the elements, so that skipping one element too far would show.
        var settings = Parse(
            "<Playwright>" +
            "<Unknown><BrowserName>webkit</BrowserName><ExpectTimeout>1</ExpectTimeout></Unknown>" +
            "<BrowserName>firefox</BrowserName>" +
            "<LaunchOptions><Unknown><Channel>msedge</Channel></Unknown><Headless>false</Headless><Empty/><SlowMo>100</SlowMo></LaunchOptions>" +
            "<ExpectTimeout>2000</ExpectTimeout>" +
            "</Playwright>");
        Assert.That(settings.BrowserName, Is.EqualTo("firefox"));
        Assert.That(settings.ExpectTimeout, Is.EqualTo(2000));
        Assert.That(settings.LaunchOptions.Channel, Is.Null);
        Assert.That(settings.LaunchOptions.Headless, Is.EqualTo(false));
        Assert.That(settings.LaunchOptions.SlowMo, Is.EqualTo(100));
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3539
    [DotNetTest]
    public void ShouldReadTheSettingAfterAnEmptyElement()
    {
        // No whitespace between the elements, so that skipping the next element would show.
        var settings = Parse(
            "<Playwright>" +
            "<BrowserName/><ExpectTimeout>1000</ExpectTimeout>" +
            "<ActionTimeout></ActionTimeout><NavigationTimeout>3000</NavigationTimeout>" +
            "<TestIdAttribute/><MaxBrowsersPerWorker>2</MaxBrowsersPerWorker>" +
            "<LaunchOptions><Headless/><Channel>msedge</Channel><SlowMo></SlowMo><Timeout>5000</Timeout></LaunchOptions>" +
            "<ContextOptions/><BrowserName>webkit</BrowserName>" +
            "</Playwright>");
        Assert.That(settings.ExpectTimeout, Is.EqualTo(1000));
        Assert.That(settings.ActionTimeout, Is.Null);
        Assert.That(settings.NavigationTimeout, Is.EqualTo(3000));
        Assert.That(settings.TestIdAttribute, Is.Null);
        Assert.That(settings.MaxBrowsersPerWorker, Is.EqualTo(2));
        Assert.That(settings.LaunchOptions.Headless, Is.Null);
        Assert.That(settings.LaunchOptions.Channel, Is.EqualTo("msedge"));
        Assert.That(settings.LaunchOptions.SlowMo, Is.Null);
        Assert.That(settings.LaunchOptions.Timeout, Is.EqualTo(5000));
        Assert.That(settings.ContextOptions, Is.Not.Null);
        Assert.That(settings.BrowserName, Is.EqualTo("webkit"));
    }
}
