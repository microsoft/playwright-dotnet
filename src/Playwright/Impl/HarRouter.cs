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
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/harRouter.ts.

// .NET: HarNotFoundAction, 'abort' | 'fallback', is the HarNotFound enum of the API.

internal class HarRouter
{
    internal static async Task<Func<IRoute, Task>> CreateHarUpdateHandlerAsync(Tracing tracing, string har, Page? page, RecordIntoHAROptions options)
    {
        options.RecordOnRoute = true;
        var harId = await tracing.RecordIntoHARAsync(har, page, options).ConfigureAwait(false);
        return async route =>
        {
            try
            {
                await tracing._channel.HarRecordRequestAsync(new() { HarId = harId, Request = ((Request)route.Request)._channel }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Upstream ignores recording errors before falling back.
            }
            await route.FallbackAsync().ConfigureAwait(false);
        };
    }

    private readonly LocalUtils _localUtils;
    private readonly string _harId;
    private readonly HarNotFound _notFoundAction;
    private readonly HarRouterOptions _options;

    internal static async Task<HarRouter> CreateAsync(LocalUtils localUtils, string file, HarNotFound notFoundAction, HarRouterOptions options)
    {
        var result = await localUtils.HarOpenAsync(new() { File = Path.GetFullPath(file) }).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(result.Error))
        {
            throw new PlaywrightException(result.Error!);
        }
        return new HarRouter(localUtils, result.HarId!, notFoundAction, options);
    }

    private HarRouter(LocalUtils localUtils, string harId, HarNotFound notFoundAction, HarRouterOptions options)
    {
        _localUtils = localUtils;
        _harId = harId;
        _options = options;
        _notFoundAction = notFoundAction;
    }

    private async Task HandleAsync(Route route)
    {
        var request = route.Request;

        var response = await _localUtils.HarLookupAsync(new()
        {
            HarId = _harId,
            Url = request.Url,
            Method = request.Method,
            Headers = (await request.HeadersArrayAsync().ConfigureAwait(false)).Select(header => new channels.NameValue { Name = header.Name, Value = header.Value }).ToList(),
            PostData = request.PostDataBuffer,
            IsNavigationRequest = request.IsNavigationRequest,
        }).ConfigureAwait(false);

        if (response.Action == "redirect")
        {
            DebugLogger.Log("api", $"HAR: {route.Request.Url} redirected to {response.RedirectURL}");
            await route.RedirectNavigationRequestAsync(response.RedirectURL!).ConfigureAwait(false);
            return;
        }

        if (response.Action == "fulfill")
        {
            // If the response status is -1, the request was canceled or stalled, so we just stall it here.
            // See https://github.com/microsoft/playwright/issues/29311.
            // TODO: it'd be better to abort such requests, but then we likely need to respect the timing,
            // because the request might have been stalled for a long time until the very end of the
            // test when HAR was recorded but we'd abort it immediately.
            if (response.Status == -1)
            {
                return;
            }

            // route.fulfill does not support multiple set-cookie headers. We need to merge them into one.
            var transformedHeaders = new Dictionary<string, string>();
            foreach (var header in response.Headers!)
            {
                if (header.Name.ToLowerInvariant() != "set-cookie")
                {
                    // non-set-cookie header gets set as-is
                    transformedHeaders[header.Name] = header.Value;
                }
                else
                {
                    // first set-cookie header gets included as-is
                    if (!transformedHeaders.TryGetValue("set-cookie", out string? setCookie) || string.IsNullOrEmpty(setCookie))
                    {
                        transformedHeaders["set-cookie"] = header.Value;
                    }
                    else
                    {
                        // subsequent set-cookie headers get appended to existing header
                        transformedHeaders["set-cookie"] = setCookie + $"\n{header.Value}";
                    }
                }
            }

            await route.FulfillAsync(new()
            {
                Status = response.Status,
                Headers = transformedHeaders,
                BodyBytes = response.Body!,
            }).ConfigureAwait(false);
            return;
        }

        if (response.Action == "error")
        {
            DebugLogger.Log("api", "HAR: " + response.Message!);
        }
        // Report the error, but fall through to the default handler.

        if (_notFoundAction == HarNotFound.Abort)
        {
            await route.AbortAsync().ConfigureAwait(false);
            return;
        }

        await route.FallbackAsync().ConfigureAwait(false);
    }

    internal async Task AddContextRouteAsync(BrowserContext context)
    {
        await context.RouteAsync(_options.UrlMatch ?? new URLMatch { Glob = "**/*" }, new Func<IRoute, Task>(route => HandleAsync((Route)route))).ConfigureAwait(false);
    }

    internal async Task AddPageRouteAsync(Page page)
    {
        await page.RouteAsync(_options.UrlMatch ?? new URLMatch { Glob = "**/*" }, new Func<IRoute, Task>(route => HandleAsync((Route)route))).ConfigureAwait(false);
    }

    // .NET: no [Symbol.asyncDispose], nothing disposes a HarRouter with "await using".

    internal void Dispose()
    {
        _localUtils.HarCloseAsync(new() { HarId = _harId }).IgnoreException();
    }
}

// .NET: the options of HarRouter, an inline type upstream. "baseURL" is not used.
internal class HarRouterOptions
{
    public URLMatch? UrlMatch { get; set; }
}
