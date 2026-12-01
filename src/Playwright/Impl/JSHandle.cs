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
using System.Text.Json;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/jsHandle.ts.</summary>
internal class JSHandle : ChannelOwner<channels.JSHandleChannel, channels.JSHandleInitializer>, IJSHandle
{
    private string _preview;

    internal static JSHandle From(channels.JSHandleChannel handle)
    {
        return (JSHandle)handle._object!;
    }

    internal JSHandle(ChannelOwner parent, string type, string guid, channels.JSHandleInitializer initializer) : base(parent, type, guid, initializer)
    {
        _preview = _initializer.Preview;
        _channel.PreviewUpdated += e => _preview = e.Preview;
    }

    // .NET: no "exposeFunctions" option, so there is no assertEvaluateOptions() and no
    // serializeArgumentWithCallbacks(). A function is never an argument: the expression is a
    // string, and the driver decides whether it is a function, so "isFunction" is not sent.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvaluateAsync<T>(string expression, object? arg = null)
    {
        var serializedArg = SerializeArgument(arg);
        var result = await _channel.EvaluateExpressionAsync(new() { Expression = expression, Arg = serializedArg }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return ParseResult<T>(result.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvaluateAsync(string expression, object? arg = null)
        => EvaluateAsync<JsonElement?>(expression, arg);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IJSHandle> EvaluateHandleAsync(string expression, object? arg = null)
    {
        var serializedArg = SerializeArgument(arg);
        var result = await _channel.EvaluateExpressionHandleAsync(new() { Expression = expression, Arg = serializedArg }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return From(result.Handle);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IJSHandle> GetPropertyAsync(string propertyName)
    {
        var result = await _channel.GetPropertyAsync(new() { Name = propertyName }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return From(result.Handle);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<Dictionary<string, IJSHandle>> GetPropertiesAsync()
    {
        var map = new Dictionary<string, IJSHandle>();
        foreach (var property in (await _channel.GetPropertyListAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Properties)
        {
            map[property.Name] = From(property.Value);
        }
        return map;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> JsonValueAsync<T>()
    {
        return ParseResult<T>((await _channel.JsonValueAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> JsonValueAsync()
        => JsonValueAsync<JsonElement?>();

    public virtual IElementHandle? AsElement()
    {
        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _channel.DisposeAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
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

    public override string ToString()
    {
        return _preview;
    }

    // This function takes care of converting all JSHandles to their channels,
    // so that generic channel serializer converts them to guids.
    // .NET: no registerCallback, a function is never an argument.
    internal static channels.SerializedArgument SerializeArgument(object? arg)
    {
        var handles = new List<channels.Channel>();
        int PushHandle(channels.Channel channel)
        {
            handles.Add(channel);
            return handles.Count - 1;
        }
        var value = Serializers.SerializeValue(arg, value =>
        {
            if (value is JSHandle handle)
            {
                return new() { H = PushHandle(handle._channel) };
            }
            return null;
        });
        return new() { Value = value, Handles = handles };
    }

    // .NET: the type argument is the type that the caller asked for, see ValueConverter.
    internal static T ParseResult<T>(channels.SerializedValue value)
    {
        return ValueConverter.ToExpectedType<T>(Serializers.ParseSerializedValue(value, null));
    }
}
