/*
 * Copyright (c) Microsoft Corporation.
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

using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/credentials.ts.</summary>
internal class Credentials : ICredentials
{
    private readonly BrowserContext _browserContext;

    internal Credentials(BrowserContext browserContext)
    {
        _browserContext = browserContext;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task InstallAsync()
    {
        await _browserContext._channel.CredentialsInstallAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<VirtualCredential> CreateAsync(string rpId, CredentialsCreateOptions? options = default)
    {
        var result = await _browserContext._channel.CredentialsCreateAsync(new() { Id = options?.Id, UserHandle = options?.UserHandle, PrivateKey = options?.PrivateKey, PublicKey = options?.PublicKey, SignCount = options?.SignCount, RpId = rpId }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return ToVirtualCredential(result.Credential);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<VirtualCredential>> GetAsync(CredentialsGetOptions? options = default)
    {
        var result = await _browserContext._channel.CredentialsGetAsync(new() { RpId = options?.RpId, Id = options?.Id }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Credentials.Select(ToVirtualCredential).ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DeleteAsync(string id)
    {
        await _browserContext._channel.CredentialsDeleteAsync(new() { Id = id }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    // .NET: upstream returns the channels.VirtualCredential, the one of the API is a class of its own.
    private static VirtualCredential ToVirtualCredential(channels.VirtualCredential credential)
    {
        return new()
        {
            Id = credential.Id,
            RpId = credential.RpId,
            UserHandle = credential.UserHandle,
            PrivateKey = credential.PrivateKey,
            PublicKey = credential.PublicKey,
            SignCount = credential.SignCount,
        };
    }
}
