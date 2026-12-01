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
