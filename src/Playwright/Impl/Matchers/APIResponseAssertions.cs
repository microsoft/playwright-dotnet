/*
 * Copyright Microsoft Corporation. All rights reserved.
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
        _response = (APIResponse)response;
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
