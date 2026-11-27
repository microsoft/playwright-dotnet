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

using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/dialog.ts.</summary>
internal class Dialog : ChannelOwner<channels.DialogChannel, channels.DialogInitializer>, IDialog
{
    internal static Dialog From(channels.DialogChannel dialog)
    {
        return (Dialog)dialog._object!;
    }

    private readonly Page? _page;

    internal Dialog(ChannelOwner parent, string type, string guid, channels.DialogInitializer initializer) : base(parent, type, guid, initializer)
    {
        // Note: dialogs that open early during page initialization block it.
        // Therefore, we must report the dialog without a page to be able to handle it.
        // .NET: "Page" alone is the property below.
        _page = Impl.Page.FromNullable(initializer.Page);
    }

    public IPage? Page => _page;

    public string Type => _initializer.Type;

    public string Message => _initializer.Message;

    public string DefaultValue => _initializer.DefaultValue;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task AcceptAsync(string? promptText = default)
    {
        await _channel.AcceptAsync(new() { PromptText = promptText }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DismissAsync()
    {
        try
        {
            await _channel.DismissAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            if (Errors.IsTargetClosedError(e))
            {
                return;
            }
            throw;
        }
    }
}
