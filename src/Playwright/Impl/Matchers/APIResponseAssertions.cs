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

namespace Microsoft.Playwright.Impl;

/// <summary>Port of toBeOK() in packages/playwright/src/matchers/matchers.ts.</summary>
// .NET: see LocatorAssertions for what a matcher is here.
internal class APIResponseAssertions : IAPIResponseAssertions
{
    private static readonly string[] _receiverTypes = { "APIResponse" };

    private readonly APIResponse _response;
    private readonly ExpectMetaInfo _info;

    public APIResponseAssertions(IAPIResponse response, bool isNot, string? message = null)
    {
        _response = (APIResponse)(response ?? throw new ArgumentNullException(nameof(response)));
        _info = new() { Message = message, IsNot = isNot };
    }

    public IAPIResponseAssertions Not => new APIResponseAssertions(_response, !_info.IsNot, _info.Message);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task ToBeOKAsync() => AssertionsBase.CallMatcherAsStepAsync("ToBeOKAsync", _info, async @this =>
    {
        const string matcherName = "ToBeOKAsync";
        MatcherHint.ExpectTypes(_response, _receiverTypes, matcherName);

        _response.Headers.TryGetValue("content-type", out string? contentType);
        bool isTextEncoding = !string.IsNullOrEmpty(contentType) && MimeType.IsTextualMimeType(contentType!);
        List<string>? log = null;
        string? text = null;
        if (@this.IsNot == _response.Ok)
        {
            // .NET: Promise.all().
            var logPromise = _response.FetchLogAsync();
            var textPromise = isTextEncoding ? _response.TextAsync() : null;
            await Task.WhenAll(textPromise != null ? new Task[] { logPromise, textPromise } : new Task[] { logPromise }).ConfigureAwait(false);
            log = await logPromise.ConfigureAwait(false);
            text = textPromise != null ? await textPromise.ConfigureAwait(false) : null;
        }

        Func<string> message = () => MatcherHint.FormatMatcherMessage(new()
        {
            IsNot = @this.IsNot,
            MatcherName = matcherName,
            Receiver = "response",
            Expectation = string.Empty,
            Log = log,
        }) + (text == null ? string.Empty : $"\nResponse text:\n{(text.Length > 1000 ? text.Substring(0, 1000) : text)}");

        bool pass = _response.Ok;
        return new MatcherResult { Message = message, Pass = pass };
    });
}
