/**
 * Copyright 2017 Google Inc. All rights reserved.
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

using System.Collections;
using System.Text.RegularExpressions;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/channels.spec.ts.</summary>
public class ChannelsTests : UpstreamBrowserTest
{
    // Use something worker-scoped (e.g. expectScopeState) forces a new worker for this file.
    // Otherwise, a browser launched for other tests in this worker will affect the expectations.
    // .NET: the worker of the harness serves the whole run, with its driver and its browser. So every test
    // of this file has a driver of its own, and 'browserType' and 'page' are fixtures on that driver.
    private IPlaywright _playwright;
    private Task<IPage> _page;

    private new IBrowserType BrowserType => _playwright[BrowserName];

    private new Task<IPage> PageFixture()
    {
        return _page ??= NewPage();

        async Task<IPage> NewPage()
        {
            var browser = await BrowserType.LaunchAsync(LaunchOptions());
            var context = await browser.NewContextAsync(ContextOptions());
            return await context.NewPageAsync();
        }
    }

    private async Task ExpectScopeState(object @object, object golden)
    {
        golden = TrimGuids(golden);
        // .NET: left out, toImplInWorkerScope() is not available, so the objects of the server are not compared:
        // const remoteRoot = toImplInWorkerScope();
        // const remoteState = trimGuids(remoteRoot._debugScopeState());
        // .NET: object._connection._rootObject upstream. _rootObject is private in the .NET client, and
        // ParentOfType() gives the same object. The objects of the client are read on its dispatcher thread,
        // so this fixture is async.
        var localRoot = ((Microsoft.Playwright.Impl.ChannelOwner)@object).ParentOfType("Root");
        object localState = null;
        await localRoot.RunOnDispatcherAsync(() =>
        {
            localState = TrimGuids(localRoot.DebugScopeState());
            return Task.CompletedTask;
        });
        ExpectToEqual(localState, golden);
        // expect(remoteState).toEqual(golden);
    }

    // it.skip(({ mode }) => mode !== 'default');
    [SetUp]
    public void Skip() => Info.Skip(Mode != "default");

    // it.skip(({ video }) => video === 'on', 'Extra video artifacts in the objects list');
    [SetUp]
    public void Skip2() => Info.Skip(Video == "on", "Extra video artifacts in the objects list");

    [SetUp]
    public async Task PlaywrightSetUp() => _playwright = await Microsoft.Playwright.Playwright.CreateAsync();

    [TearDown]
    public void PlaywrightTearDown()
    {
        _playwright?.Dispose();
        _playwright = null;
        _page = null;
    }

    [UpstreamTest("CN-001 should scope context handles")]
    public async Task ShouldScopeContextHandles()
    {
        var browser = await BrowserType.LaunchAsync(LaunchOptions());
        var GOLDEN_PRECONDITION = new
        {
            _guid = "",
            objects = new object[]
            {
                new { _guid = "android", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new
                {
                    _guid = "browser-type",
                    objects = new object[]
                    {
                        new { _guid = "browser", objects = new object[] { } },
                    },
                },
                new { _guid = "electron", objects = new object[] { } },
                new { _guid = "localUtils", objects = new object[] { } },
                new { _guid = "Playwright", objects = new object[] { } },
            },
        };
        await ExpectScopeState(browser, GOLDEN_PRECONDITION);

        var context = await browser.NewContextAsync(ContextOptions());
        var page = await context.NewPageAsync();
        // Firefox Beta 96 yields a console warning for the pages that
        // don't use `<!DOCTYPE HTML> tag.
        await page.GotoAsync(Server.Prefix + "/empty-standard-mode.html");
        await ExpectScopeState(browser, new
        {
            _guid = "",
            objects = new object[]
            {
                new { _guid = "android", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new
                {
                    _guid = "browser-type",
                    objects = new object[]
                    {
                        new
                        {
                            _guid = "browser",
                            objects = new object[]
                            {
                                new
                                {
                                    _guid = "browser-context",
                                    objects = new object[]
                                    {
                                        new
                                        {
                                            _guid = "page",
                                            objects = new object[]
                                            {
                                                new { _guid = "frame", objects = new object[] { } },
                                                new
                                                {
                                                    _guid = "request",
                                                    objects = new object[]
                                                    {
                                                        new { _guid = "response", objects = new object[] { } },
                                                    },
                                                },
                                            },
                                        },
                                        new { _guid = "debugger", objects = new object[] { } },
                                        new
                                        {
                                            _guid = "request-context",
                                            objects = new object[]
                                            {
                                                new { _guid = "tracing", objects = new object[] { } },
                                            },
                                        },
                                        new { _guid = "tracing", objects = new object[] { } },
                                    },
                                },
                            },
                        },
                    },
                },
                new { _guid = "electron", objects = new object[] { } },
                new { _guid = "localUtils", objects = new object[] { } },
                new { _guid = "Playwright", objects = new object[] { } },
            },
        });

        await context.CloseAsync();
        await ExpectScopeState(browser, GOLDEN_PRECONDITION);
        await browser.CloseAsync();
    }

    [UpstreamTest("CN-002 should scope CDPSession handles")]
    public async Task ShouldScopeCDPSessionHandles()
    {
        Info.Skip(BrowserName != "chromium");

        var browser = await BrowserType.LaunchAsync(LaunchOptions());
        var GOLDEN_PRECONDITION = new
        {
            _guid = "",
            objects = new object[]
            {
                new { _guid = "android", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new
                {
                    _guid = "browser-type",
                    objects = new object[]
                    {
                        new { _guid = "browser", objects = new object[] { } },
                    },
                },
                new { _guid = "electron", objects = new object[] { } },
                new { _guid = "localUtils", objects = new object[] { } },
                new { _guid = "Playwright", objects = new object[] { } },
            },
        };
        await ExpectScopeState(BrowserType, GOLDEN_PRECONDITION);

        var session = await browser.NewBrowserCDPSessionAsync();
        await ExpectScopeState(BrowserType, new
        {
            _guid = "",
            objects = new object[]
            {
                new { _guid = "android", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new
                {
                    _guid = "browser-type",
                    objects = new object[]
                    {
                        new
                        {
                            _guid = "browser",
                            objects = new object[]
                            {
                                new { _guid = "cdp-session", objects = new object[] { } },
                            },
                        },
                    },
                },
                new { _guid = "electron", objects = new object[] { } },
                new { _guid = "localUtils", objects = new object[] { } },
                new { _guid = "Playwright", objects = new object[] { } },
            },
        });

        await session.DetachAsync();
        await ExpectScopeState(BrowserType, GOLDEN_PRECONDITION);

        await browser.CloseAsync();
    }

    [UpstreamTest("CN-003 should scope browser handles")]
    public async Task ShouldScopeBrowserHandles()
    {
        var GOLDEN_PRECONDITION = new
        {
            _guid = "",
            objects = new object[]
            {
                new { _guid = "android", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "electron", objects = new object[] { } },
                new { _guid = "localUtils", objects = new object[] { } },
                new { _guid = "Playwright", objects = new object[] { } },
            },
        };
        await ExpectScopeState(BrowserType, GOLDEN_PRECONDITION);

        var browser = await BrowserType.LaunchAsync(LaunchOptions());
        await browser.NewContextAsync(ContextOptions());
        await ExpectScopeState(BrowserType, new
        {
            _guid = "",
            objects = new object[]
            {
                new { _guid = "android", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new
                {
                    _guid = "browser-type",
                    objects = new object[]
                    {
                        new
                        {
                            _guid = "browser",
                            objects = new object[]
                            {
                                new
                                {
                                    _guid = "browser-context",
                                    objects = new object[]
                                    {
                                        new { _guid = "debugger", objects = new object[] { } },
                                        new
                                        {
                                            _guid = "request-context",
                                            objects = new object[]
                                            {
                                                new { _guid = "tracing", objects = new object[] { } },
                                            },
                                        },
                                        new { _guid = "tracing", objects = new object[] { } },
                                    },
                                },
                            },
                        },
                    },
                },
                new { _guid = "electron", objects = new object[] { } },
                new { _guid = "localUtils", objects = new object[] { } },
                new { _guid = "Playwright", objects = new object[] { } },
            },
        });

        await browser.CloseAsync();
        await ExpectScopeState(BrowserType, GOLDEN_PRECONDITION);
    }

    [UpstreamTest("CN-004 should not generate dispatchers for subresources w/o listeners")]
    public async Task ShouldNotGenerateDispatchersForSubresourcesWOListeners()
    {
        var page = await PageFixture();
        Server.SetRedirect("/one-style.css", "/two-style.css");
        Server.SetRedirect("/two-style.css", "/three-style.css");
        Server.SetRedirect("/three-style.css", "/four-style.css");
        Server.SetRoute("/four-style.css", (req, res) => res.End("body {box-sizing: border-box; }"));

        await page.GotoAsync(Server.Prefix + "/one-style.html");

        await ExpectScopeState(BrowserType, new
        {
            _guid = "",
            objects = new object[]
            {
                new { _guid = "android", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new { _guid = "browser-type", objects = new object[] { } },
                new
                {
                    _guid = "browser-type",
                    objects = new object[]
                    {
                        new
                        {
                            _guid = "browser",
                            objects = new object[]
                            {
                                new
                                {
                                    _guid = "browser-context",
                                    objects = new object[]
                                    {
                                        new
                                        {
                                            _guid = "page",
                                            objects = new object[]
                                            {
                                                new { _guid = "frame", objects = new object[] { } },
                                                new
                                                {
                                                    _guid = "request",
                                                    objects = new object[]
                                                    {
                                                        new { _guid = "response", objects = new object[] { } },
                                                    },
                                                },
                                            },
                                        },
                                        new { _guid = "debugger", objects = new object[] { } },
                                        new
                                        {
                                            _guid = "request-context",
                                            objects = new object[]
                                            {
                                                new { _guid = "tracing", objects = new object[] { } },
                                            },
                                        },
                                        new { _guid = "tracing", objects = new object[] { } },
                                    },
                                },
                            },
                        },
                    },
                },
                new { _guid = "electron", objects = new object[] { } },
                new { _guid = "localUtils", objects = new object[] { } },
                new { _guid = "Playwright", objects = new object[] { } },
            },
        });
    }

    [UpstreamTest("CN-006 exposeFunction should not leak")]
    public async Task ExposeFunctionShouldNotLeak()
    {
        var page = await PageFixture();
        await page.GotoAsync(Server.EmptyPage);
        var called = 0;
        await page.ExposeFunctionAsync("myFunction", () => ++called);
        for (var i = 0; i < 10; ++i)
        {
            await page.EvaluateAsync("() => window.myFunction({ foo: 'bar' })");
        }
        Assert.That(called, Is.EqualTo(10));
        await ExpectScopeState(page, new
        {
            _guid = "",
            objects = new object[]
            {
                new
                {
                    _guid = "android",
                    objects = new object[] { },
                },
                new
                {
                    _guid = "browser-type",
                    objects = new object[] { },
                },
                new
                {
                    _guid = "browser-type",
                    objects = new object[] { },
                },
                new
                {
                    _guid = "browser-type",
                    objects = new object[]
                    {
                        new
                        {
                            _guid = "browser",
                            objects = new object[]
                            {
                                new
                                {
                                    _guid = "browser-context",
                                    objects = new object[]
                                    {
                                        new
                                        {
                                            _guid = "page",
                                            objects = new object[]
                                            {
                                                new
                                                {
                                                    _guid = "disposable",
                                                    objects = new object[] { },
                                                },
                                                new
                                                {
                                                    _guid = "frame",
                                                    objects = new object[] { },
                                                },
                                                new
                                                {
                                                    _guid = "request",
                                                    objects = new object[]
                                                    {
                                                        new
                                                        {
                                                            _guid = "response",
                                                            objects = new object[] { },
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                        new
                                        {
                                            _guid = "debugger",
                                            objects = new object[] { },
                                        },
                                        new
                                        {
                                            _guid = "request-context",
                                            objects = new object[]
                                            {
                                                new
                                                {
                                                    _guid = "tracing",
                                                    objects = new object[] { },
                                                },
                                            },
                                        },
                                        new
                                        {
                                            _guid = "tracing",
                                            objects = new object[] { },
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                new
                {
                    _guid = "electron",
                    objects = new object[] { },
                },
                new
                {
                    _guid = "localUtils",
                    objects = new object[] { },
                },
                new
                {
                    _guid = "Playwright",
                    objects = new object[] { },
                },
            },
        });
    }

    private static int CompareObjects(object a, object b)
    {
        var (x, y) = ((Dictionary<string, object>)a, (Dictionary<string, object>)b);
        if ((string)x["_guid"] != (string)y["_guid"])
        {
            return string.Compare((string)x["_guid"], (string)y["_guid"], StringComparison.InvariantCulture);
        }
        return ((object[])x["objects"]).Length - ((object[])y["objects"]).Length;
    }

    private static object TrimGuids(object @object)
    {
        if (@object is string text)
        {
            return text.Length > 0 ? Regex.Match(text, "[^@]+").Value : "";
        }
        // .NET: an object is a dictionary in the state of the client and an anonymous object in a golden.
        if (@object is IDictionary dictionary)
        {
            var result = new Dictionary<string, object>();
            foreach (DictionaryEntry entry in dictionary)
            {
                result[(string)entry.Key] = TrimGuids(entry.Value);
            }
            return result;
        }
        if (@object is IEnumerable array)
        {
            return array.Cast<object>().Select(TrimGuids).Order(Comparer<object>.Create(CompareObjects)).ToArray();
        }
        if (@object != null && !@object.GetType().IsPrimitive)
        {
            var result = new Dictionary<string, object>();
            foreach (var property in @object.GetType().GetProperties())
            {
                result[property.Name] = TrimGuids(property.GetValue(@object));
            }
            return result;
        }
        return @object;
    }
}
