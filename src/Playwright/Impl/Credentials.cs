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
