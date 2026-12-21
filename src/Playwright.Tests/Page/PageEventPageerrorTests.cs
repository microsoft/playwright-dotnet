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

using System.Globalization;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Page;

/// <summary>Port of tests/page/page-event-pageerror.spec.ts.</summary>
public class PageEventPageerrorTests : UpstreamPageTest
{
    [UpstreamTest("ER-001 should fire")]
    public async Task ShouldFire()
    {
        var url = Server.Prefix + "/error.html";
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.GotoAsync(url));
        // .NET: the page error is a string, the stack of the error: error.stack is the string
        // itself, and its first line has error.name and error.message.
        Assert.That(error.Split('\n')[0], Is.EqualTo("Error: Fancy error!"));
        if (BrowserName == "chromium" || (BrowserName == "firefox" && IsBidi))
        {
            Assert.That(error, Is.EqualTo(@"Error: Fancy error!
    at c (myscript.js:14:11)
    at b (myscript.js:10:5)
    at a (myscript.js:6:5)
    at myscript.js:3:1"));
        }
        else if (BrowserName == "webkit")
        {
            Assert.That(error, Is.EqualTo($@"Error: Fancy error!
    at c ({url}:14:36)
    at b ({url}:10:6)
    at a ({url}:6:6)
    at global code ({url}:3:2)"));
        }
        else if (BrowserName == "firefox")
        {
            Assert.That(error, Is.EqualTo(@"Error: Fancy error!
    at c (myscript.js:14:11)
    at b (myscript.js:10:5)
    at a (myscript.js:6:5)
    at  (myscript.js:3:1)"));
        }

        // The same script from another origin: Chromium reports it without an exception object,
        // so the stack is built from the CDP call frames, which are zero-based.
        var crossOriginUrl = Server.CrossProcessPrefix + "/error.js";
        Server.SetRoute("/error.js", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/javascript");
            // Same lines as error.html, so the stack has the same locations.
            res.End(@"
console.error('Not a JS error');
a();

function a() {
    b();
}

function b() {
    c();
}

function c() {
    throw new Error('Fancy error!');
}
");
        });
        Server.SetRoute("/cross-origin-error.html", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End($"<script src=\"{crossOriginUrl}\"></script>");
        });
        var (crossOriginError, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.GotoAsync(Server.Prefix + "/cross-origin-error.html"));
        // .NET: the first line of the page error, as above. Chromium starts it with 'Uncaught '
        // for this error.
        Assert.That(crossOriginError.Split('\n')[0], Does.EndWith("Error: Fancy error!"));
        if (BrowserName == "chromium" && BrowserMajorVersion >= 155)
        {
            Assert.That(crossOriginError, Is.EqualTo($@"Uncaught Error: Fancy error!
    at c ({crossOriginUrl}:14:11)
    at b ({crossOriginUrl}:10:5)
    at a ({crossOriginUrl}:6:5)
    at <anonymous> ({crossOriginUrl}:3:1)"));
        }
        else if (BrowserName == "webkit")
        {
            Assert.That(crossOriginError, Is.EqualTo($@"Error: Fancy error!
    at c ({crossOriginUrl}:14:36)
    at b ({crossOriginUrl}:10:6)
    at a ({crossOriginUrl}:6:6)
    at global code ({crossOriginUrl}:3:2)"));
        }
        else if (BrowserName == "firefox" && !IsBidi)
        {
            Assert.That(crossOriginError, Is.EqualTo($@"Error: Fancy error!
    at c ({crossOriginUrl}:14:11)
    at b ({crossOriginUrl}:10:5)
    at a ({crossOriginUrl}:6:5)
    at  ({crossOriginUrl}:3:1)"));
        }
    }

    [UpstreamTest("ER-002 should not receive console message for pageError")]
    public async Task ShouldNotReceiveConsoleMessageForPageError()
    {
        var messages = new List<IConsoleMessage>();
        Page.Console += (_, e) => messages.Add(e);
        await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.GotoAsync(Server.Prefix + "/error.html"));
        Assert.That(messages.Count, Is.EqualTo(1));
    }

    [UpstreamTest("ER-003 should contain sourceURL")]
    public async Task ShouldContainSourceURL()
    {
        Info.Fixme(BrowserName == "webkit");

        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.GotoAsync(Server.Prefix + "/error.html"));
        // .NET: error.stack is the page error itself, a string.
        Assert.That(error, Does.Contain("myscript.js"));
    }

    [UpstreamTest("ER-004 should contain the Error.name property")]
    public async Task ShouldContainTheErrorNameProperty()
    {
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.EvaluateAsync(@"() => {
      window.builtins.setTimeout(() => {
        const error = new Error('my-message');
        error.name = 'my-name';
        throw error;
      }, 0);
    }"));
        // .NET: the page error is a string, the stack of the error. Its first line has error.name
        // and error.message.
        Assert.That(error.Split('\n')[0], Is.EqualTo("my-name: my-message"));
    }

    [UpstreamTest("ER-005 should support an empty Error.name property")]
    public async Task ShouldSupportAnEmptyErrorNameProperty()
    {
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.EvaluateAsync(@"() => {
      window.builtins.setTimeout(() => {
        const error = new Error('my-message');
        error.name = '';
        throw error;
      }, 0);
    }"));
        // .NET: expect(error.name).toBe('') is left out: the page error is a string, error.name is not in the API.
        // .NET: the page error is the stack of the error. Its first line ends with error.message,
        // after the name that the browser gives the stack: 'Error: ', ': ' or none.
        Assert.That(error.Split('\n')[0], Does.EndWith("my-message"));
    }

    [UpstreamTest("ER-006 should handle odd values")]
    public async Task ShouldHandleOddValues()
    {
        // .NET: the case [undefined, 'undefined'] is left out: a null argument of EvaluateAsync is null in the page, and .NET has no undefined.
        var cases = new (object, string)[]
        {
            (null, "null"),
            (0, "0"),
            ("", ""),
        };
        foreach (var (value, message) in cases)
        {
            var (error, _) = await PromiseAll(
                Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
                Page.EvaluateAsync(@"value => {
        window.builtins.setTimeout(() => { throw value; }, 0);
      }", value));
            // .NET: the page error is a string, the stack that the browser gives the value or
            // ': ' and the value without one. Its first line ends with error.message.
            Assert.That(error.Split('\n')[0], Does.EndWith(message));
        }
    }

    [UpstreamTest("ER-007 should handle object")]
    public async Task ShouldHandleObject()
    {
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.EvaluateAsync(@"() => {
      window.builtins.setTimeout(() => { throw {}; }, 0);
    }"));
        // .NET: the page error is a string, the stack that the browser gives the value or
        // ': ' and the value without one. Its first line ends with error.message.
        Assert.That(error.Split('\n')[0], Does.EndWith(BrowserName == "chromium" ? "Object" : "[object Object]"));
    }

    [UpstreamTest("ER-008 should handle window")]
    public async Task ShouldHandleWindow()
    {
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.EvaluateAsync(@"() => {
      window.builtins.setTimeout(() => { throw window; }, 0);
    }"));
        // .NET: the page error is a string, the stack that the browser gives the value or
        // ': ' and the value without one. Its first line ends with error.message.
        Assert.That(error.Split('\n')[0], Does.EndWith(BrowserName == "chromium" ? "Window" : "[object Window]"));
    }

    [UpstreamTest("ER-009 should remove a listener of a non-existing event handler")]
    public async Task ShouldRemoveAListenerOfANonExistingEventHandler()
    {
        Page.PageError -= (_, _) => { };
    }

    [UpstreamTest("ER-010 should emit error from unhandled rejects")]
    public async Task ShouldEmitErrorFromUnhandledRejects()
    {
        var error = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.SetContentAsync(@"
        <script>
          Promise.reject(new Error('sad :('));
        </script>
    "));
        // .NET: error.message is the page error itself, a string.
        Assert.That(error, Does.Contain("sad :("));
    }

    [UpstreamTest("ER-011 pageErrors should work")]
    public async Task PageErrorsShouldWork()
    {
        await Page.EvaluateAsync(@"async () => {
    for (let i = 0; i < 301; i++)
      window.builtins.setTimeout(() => { throw new Error('error' + i); }, 0);
    await new Promise(f => window.builtins.setTimeout(f, 2000));
  }");

        var errors = await Page.PageErrorsAsync();
        // .NET: a page error is a string, the stack of the error. Its first line has error.name
        // and error.message, 'Error: error201'.
        var messages = errors.Select(e => e.Split('\n')[0]).ToArray();

        var expected = new List<string>();
        for (var i = 201; i < 301; i++)
        {
            expected.Add("Error: error" + i.ToString(CultureInfo.InvariantCulture));
        }

        Assert.That(messages.Length, Is.GreaterThanOrEqualTo(100), "should be at least 100 errors");
        Assert.That(messages[(messages.Length - expected.Count)..], Is.EqualTo(expected), "should return last errors");
    }

    [UpstreamTest("ER-012 clearPageErrors should work")]
    public async Task ClearPageErrorsShouldWork()
    {
        await Page.EvaluateAsync(@"() => {
    window.builtins.setTimeout(() => { throw new Error('error1'); }, 0);
    window.builtins.setTimeout(() => { throw new Error('error2'); }, 0);
  }");
        await Page.WaitForTimeoutAsync(1000);

        var errors = await Page.PageErrorsAsync();
        // .NET: a page error is a string, the stack of the error. Its first line has error.name
        // and error.message.
        Assert.That(errors.Select(e => e.Split('\n')[0]), Does.Contain("Error: error1"));
        Assert.That(errors.Select(e => e.Split('\n')[0]), Does.Contain("Error: error2"));

        await Page.ClearPageErrorsAsync();

        errors = await Page.PageErrorsAsync();
        Assert.That(errors, Is.EqualTo(Array.Empty<string>()));

        await Page.EvaluateAsync(@"() => {
    window.builtins.setTimeout(() => { throw new Error('error3'); }, 0);
  }");
        await Page.WaitForTimeoutAsync(1000);

        errors = await Page.PageErrorsAsync();
        Assert.That(errors.Count, Is.EqualTo(1));
        Assert.That(errors[0], Does.Contain("error3"));
    }

    [UpstreamTest("ER-013 should fire illegal character error")]
    public async Task ShouldFireIllegalCharacterError()
    {
        Server.SetRoute("/error.html", (req, res) =>
        {
            res.End(@"
      <!doctype html>
      <html lang=""en"">
        <head>
          <meta charset=""UTF-8"" />
          <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"" />
          <title>vite-project</title>
        </head>
        <body>
          <div id=""app""></div>
          <script >
            let a=10；//   !!!note: ； not ;
          </script>
        </body>
      </html>
    ");
        });
        var url = Server.Prefix + "/error.html";
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.GotoAsync(url));
        // .NET: error.message is the page error itself, a string.
        if (BrowserName == "chromium")
        {
            Assert.That(error, Does.Contain("Invalid or unexpected token"));
        }
        else if (BrowserName == "webkit" && IsWindows && Channel != "webkit-wsl")
        {
            Assert.That(error, Does.Contain("No identifiers allowed directly after numeric literal"));
        }
        else if (BrowserName == "webkit")
        {
            Assert.That(error, Does.Contain("Invalid character"));
        }
        else
        {
            Assert.That(error, Does.Contain("illegal character"));
        }
    }

    [UpstreamTest("ER-022 should not fire for a caught fetch rejected by a pending navigation")]
    public async Task ShouldNotFireForACaughtFetchRejectedByAPendingNavigation()
    {
        await Page.GotoAsync(Server.EmptyPage);
        var errors = new List<string>();
        // .NET: the page error is a string, the stack of the error. Its first line has error.name
        // and error.message.
        Page.PageError += (_, error) => errors.Add(error.Split('\n')[0]);
        var waitResponse = new TaskCompletionSource<ServerResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        Server.SetRoute("/wait", (req, res) => waitResponse.TrySetResult(res));
        var replacementResponse = new TaskCompletionSource<ServerResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        Server.SetRoute("/replacement", (req, res) => replacementResponse.TrySetResult(res));
        var fetchDone = Page.WaitForConsoleMessageAsync(new() { Predicate = message => message.Text == "fetch done" });
        // Chromium does not run evaluate during a pending navigation, so the page starts the second fetch.
        await Page.EvaluateAsync(@"() => {
    void fetch('/wait').catch(() => {}).then(() => fetch('/empty.html')).catch(() => {}).then(() => console.log('fetch done'));
  }");
        var navigation = Page.GotoAsync(Server.Prefix + "/replacement");
        var response = await replacementResponse.Task;
        // WebKit rejects the second fetch, because the document is about to go away.
        (await waitResponse.Task).End();
        await fetchDone;
        response.End("replacement");
        await navigation;
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.EvaluateAsync("() => window.builtins.setTimeout(() => { throw new Error('genuine error'); }, 0)"));
        // .NET: the first line of the page error, as above.
        Assert.That(error.Split('\n')[0], Is.EqualTo("Error: genuine error"));
        Assert.That(errors, Is.EqualTo(new[] { "Error: genuine error" }));
    }

    [UpstreamTest("ER-025 should capture ten frames for cross-origin errors")]
    public async Task ShouldCaptureTenFramesForCrossOriginErrors()
    {
        Info.Skip(BrowserName != "chromium" || BrowserMajorVersion < 155, "Chromium reports cross-origin errors without an exception object.");

        var scriptUrl = Server.CrossProcessPrefix + "/deep-error.js";
        Server.SetRoute("/deep-error.js", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/javascript");
            res.End(@"function recurse(depth) {
  if (depth)
    recurse(depth - 1);
  else
    throw new Error('Deep error');
}
recurse(20);");
        });
        Server.SetRoute("/deep-error.html", (req, res) =>
        {
            res.SetHeader("Content-Type", "text/html");
            res.End($"<script src=\"{scriptUrl}\"></script>");
        });
        var (error, _) = await PromiseAll(
            Once<string>(h => Page.PageError += h, h => Page.PageError -= h),
            Page.GotoAsync(Server.Prefix + "/deep-error.html"));
        // .NET: the page error is the stack as a string.
        Assert.That(error, Is.EqualTo(string.Join("\n", new[]
        {
            "Uncaught Error: Deep error",
            $"    at recurse ({scriptUrl}:5:11)",
        }.Concat(Enumerable.Repeat($"    at recurse ({scriptUrl}:3:5)", 9)))));
    }
}
