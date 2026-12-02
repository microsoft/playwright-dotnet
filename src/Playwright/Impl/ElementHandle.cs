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
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/elementHandle.ts.</summary>
internal class ElementHandle : JSHandle, IElementHandle
{
    private readonly Frame _frame;
    internal readonly channels.ElementHandleChannel _elementChannel;

    internal static ElementHandle From(channels.ElementHandleChannel handle)
    {
        return (ElementHandle)handle._object!;
    }

    internal static ElementHandle? FromNullable(channels.ElementHandleChannel? handle)
    {
        return handle != null ? From(handle) : null;
    }

    internal ElementHandle(ChannelOwner parent, string type, string guid, channels.JSHandleInitializer initializer) : base(parent, type, guid, initializer)
    {
        _frame = (Frame)parent;
        _elementChannel = (channels.ElementHandleChannel)_channel;
    }

    public override IElementHandle? AsElement()
    {
        return this;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IFrame?> OwnerFrameAsync()
    {
        return Frame.FromNullable((await _elementChannel.OwnerFrameAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Frame);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IFrame?> ContentFrameAsync()
    {
        return Frame.FromNullable((await _elementChannel.ContentFrameAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Frame);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> GetAttributeAsync(string name)
    {
        return (await _elementChannel.GetAttributeAsync(new() { Name = name }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    // .NET: the Timeout of the options is obsolete and ignored, upstream has no options.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InputValueAsync(ElementHandleInputValueOptions? options = default)
    {
        return (await _elementChannel.InputValueAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string?> TextContentAsync()
    {
        return (await _elementChannel.TextContentAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerTextAsync()
    {
        return (await _elementChannel.InnerTextAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> InnerHTMLAsync()
    {
        return (await _elementChannel.InnerHTMLAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsCheckedAsync()
    {
        return (await _elementChannel.IsCheckedAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsDisabledAsync()
    {
        return (await _elementChannel.IsDisabledAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEditableAsync()
    {
        return (await _elementChannel.IsEditableAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsEnabledAsync()
    {
        return (await _elementChannel.IsEnabledAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsHiddenAsync()
    {
        return (await _elementChannel.IsHiddenAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<bool> IsVisibleAsync()
    {
        return (await _elementChannel.IsVisibleAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DispatchEventAsync(string type, object? eventInit = default)
    {
        // .NET: "eventInit: Object = {}".
        await _elementChannel.DispatchEventAsync(new() { Type = type, EventInit = SerializeArgument(eventInit ?? new Dictionary<string, object?>()) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ScrollIntoViewIfNeededAsync(ElementHandleScrollIntoViewIfNeededOptions? options = default)
    {
        await _elementChannel.ScrollIntoViewIfNeededAsync(new(), _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task HoverAsync(ElementHandleHoverOptions? options = default)
    {
        await _elementChannel.HoverAsync(
            new()
            {
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Modifiers = options?.Modifiers?.Select(modifier => modifier.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClickAsync(ElementHandleClickOptions? options = default)
    {
        await _elementChannel.ClickAsync(
            new()
            {
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
                Modifiers = options?.Modifiers?.Select(modifier => modifier.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Delay = options?.Delay.ToDouble(),
                Button = options?.Button.ToValueString(),
                ClickCount = options?.ClickCount,
                Trial = options?.Trial,
                Steps = options?.Steps,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task DblClickAsync(ElementHandleDblClickOptions? options = default)
    {
        await _elementChannel.DblclickAsync(
            new()
            {
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Modifiers = options?.Modifiers?.Select(modifier => modifier.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Delay = options?.Delay.ToDouble(),
                Button = options?.Button.ToValueString(),
                Trial = options?.Trial,
                Steps = options?.Steps,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TapAsync(ElementHandleTapOptions? options = default)
    {
        await _elementChannel.TapAsync(
            new()
            {
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Modifiers = options?.Modifiers?.Select(modifier => modifier.ToValueString()).ToList(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    // .NET: the union of the values upstream is six overloads. A single value that is null is
    // the null of upstream, which selects nothing.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(string values, ElementHandleSelectOptionOptions? options = default)
        => await SelectOptionAsync(ConvertSelectOptionValues(values == null ? null : new[] { values }), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IElementHandle values, ElementHandleSelectOptionOptions? options = default)
        => await SelectOptionAsync(ConvertSelectOptionValues(values == null ? null : new[] { values }), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(SelectOptionValue values, ElementHandleSelectOptionOptions? options = default)
        => await SelectOptionAsync(ConvertSelectOptionValues(values == null ? null : new[] { values }), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IEnumerable<string> values, ElementHandleSelectOptionOptions? options = default)
        => await SelectOptionAsync(ConvertSelectOptionValues(values), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IEnumerable<IElementHandle> values, ElementHandleSelectOptionOptions? options = default)
        => await SelectOptionAsync(ConvertSelectOptionValues(values), options).ConfigureAwait(false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<string>> SelectOptionAsync(IEnumerable<SelectOptionValue> values, ElementHandleSelectOptionOptions? options = default)
        => await SelectOptionAsync(ConvertSelectOptionValues(values), options).ConfigureAwait(false);

    private async Task<IReadOnlyList<string>> SelectOptionAsync((List<channels.ElementHandleChannel>? Elements, List<channels.ElementHandleSelectOptionParamsOptions>? Options) values, ElementHandleSelectOptionOptions? options)
    {
        var result = await _elementChannel.SelectOptionAsync(new() { Elements = values.Elements, Options = values.Options, Force = options?.Force }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
        return result.Values;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FillAsync(string value, ElementHandleFillOptions? options = default)
    {
        await _elementChannel.FillAsync(new() { Value = value, Force = options?.Force }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SelectTextAsync(ElementHandleSelectTextOptions? options = default)
    {
        await _elementChannel.SelectTextAsync(new() { Force = options?.Force }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    // .NET: the union of the files upstream is four overloads, and two of convertInputFiles().
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(string files, ElementHandleSetInputFilesOptions? options = default)
        => SetInputFilesAsync(context => ConvertInputFilesAsync(new[] { files }, context), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(IEnumerable<string> files, ElementHandleSetInputFilesOptions? options = default)
        => SetInputFilesAsync(context => ConvertInputFilesAsync(files, context), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(FilePayload files, ElementHandleSetInputFilesOptions? options = default)
        => SetInputFilesAsync(context => ConvertInputFilesAsync(new[] { files }, context), options);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task SetInputFilesAsync(IEnumerable<FilePayload> files, ElementHandleSetInputFilesOptions? options = default)
        => SetInputFilesAsync(context => ConvertInputFilesAsync(files, context), options);

    private Task SetInputFilesAsync(Func<BrowserContext, Task<SetInputFilesFiles>> convertInputFiles, ElementHandleSetInputFilesOptions? options) => RunOnDispatcherAsync(async () =>
    {
        var frame = await WrapApiCallAsync(() => OwnerFrameAsync(), new() { Internal = true }).ConfigureAwait(false);
        if (frame == null)
        {
            throw new PlaywrightException("Cannot set input files to detached element");
        }
        var converted = await convertInputFiles((BrowserContext)frame.Page.Context).ConfigureAwait(false);
        await _elementChannel.SetInputFilesAsync(
            new()
            {
                Payloads = converted.Payloads,
                LocalDirectory = converted.LocalDirectory,
                DirectoryStream = converted.DirectoryStream,
                LocalPaths = converted.LocalPaths,
                Streams = converted.Streams,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task FocusAsync()
    {
        await _elementChannel.FocusAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task TypeAsync(string text, ElementHandleTypeOptions? options = default)
    {
        await _elementChannel.TypeAsync(new() { Text = text, Delay = options?.Delay.ToDouble() }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task PressAsync(string key, ElementHandlePressOptions? options = default)
    {
        await _elementChannel.PressAsync(
            new()
            {
                Key = key,
                Delay = options?.Delay.ToDouble(),
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task CheckAsync(ElementHandleCheckOptions? options = default)
    {
        await _elementChannel.CheckAsync(
            new()
            {
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task UncheckAsync(ElementHandleUncheckOptions? options = default)
    {
        await _elementChannel.UncheckAsync(
            new()
            {
                Force = options?.Force,
                Scroll = options?.Scroll.ToValueString(),
                Position = options?.Position != null ? new channels.Point { X = options.Position.X.ToDouble(), Y = options.Position.Y.ToDouble() } : null,
                Trial = options?.Trial,
            },
            _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task SetCheckedAsync(bool checkedState, ElementHandleSetCheckedOptions? options = default)
    {
        if (checkedState)
        {
            await CheckAsync(new()
            {
                Force = options?.Force,
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
                Position = options?.Position,
                Scroll = options?.Scroll,
                Timeout = options?.Timeout,
                Trial = options?.Trial,
            }).ConfigureAwait(false);
        }
        else
        {
            await UncheckAsync(new()
            {
                Force = options?.Force,
#pragma warning disable CS0612, CS0618
                NoWaitAfter = options?.NoWaitAfter,
#pragma warning restore CS0612, CS0618
                Position = options?.Position,
                Scroll = options?.Scroll,
                Timeout = options?.Timeout,
                Trial = options?.Trial,
            }).ConfigureAwait(false);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<ElementHandleBoundingBoxResult?> BoundingBoxAsync()
    {
        var value = (await _elementChannel.BoundingBoxAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false)).Value;
        return value == null ? null : new ElementHandleBoundingBoxResult { X = (float)value.X, Y = (float)value.Y, Width = (float)value.Width, Height = (float)value.Height };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<byte[]> ScreenshotAsync(ElementHandleScreenshotOptions? options = default) => RunOnDispatcherAsync(async () =>
    {
        var mask = options?.Mask?.Cast<Locator>();
        var copy = new channels.ElementHandleScreenshotParams
        {
            Type = options?.Type.ToValueString(),
            Quality = options?.Quality,
            OmitBackground = options?.OmitBackground,
            Caret = options?.Caret.ToValueString(),
            Animations = options?.Animations.ToValueString(),
            Scale = options?.Scale.ToValueString(),
            Mask = null,
            MaskColor = options?.MaskColor,
            Style = options?.Style,
        };
        if (copy.Type == null)
        {
            copy.Type = DetermineScreenshotType(options?.Type, options?.Path);
        }
        if (mask != null)
        {
            copy.Mask = mask.Select(locator => new channels.CommonScreenshotOptionsMask
            {
                Frame = locator._frame._channel,
                Selector = locator.SelectorForQuery(),
            }).ToList();
        }
        var result = await _elementChannel.ScreenshotAsync(copy, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(options?.Path))
        {
            await FileUtils.MkdirIfNeededAsync(options!.Path!).ConfigureAwait(false);
            using (var file = File.Create(options.Path))
            {
                await file.WriteAsync(result.Binary, 0, result.Binary.Length).ConfigureAwait(false);
            }
            await _connection.Dispatcher.SwitchTo();
        }
        return result.Binary;
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle?> QuerySelectorAsync(string selector)
    {
        return FromNullable((await _elementChannel.QuerySelectorAsync(new() { Selector = selector }, TimeoutSettings.NoTimeout).ConfigureAwait(false)).Element);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<IElementHandle>> QuerySelectorAllAsync(string selector)
    {
        var result = await _elementChannel.QuerySelectorAllAsync(new() { Selector = selector }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Elements.Select(h => (IElementHandle)From(h)).ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvalOnSelectorAsync<T>(string selector, string expression, object? arg = default)
    {
        var result = await _elementChannel.EvalOnSelectorAsync(new() { Selector = selector, Expression = expression, Arg = SerializeArgument(arg) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return ParseResult<T>(result.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvalOnSelectorAsync(string selector, string expression, object? arg = null)
        => EvalOnSelectorAsync<JsonElement?>(selector, expression, arg);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T> EvalOnSelectorAllAsync<T>(string selector, string expression, object? arg = default)
    {
        var result = await _elementChannel.EvalOnSelectorAllAsync(new() { Selector = selector, Expression = expression, Arg = SerializeArgument(arg) }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return ParseResult<T>(result.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<JsonElement?> EvalOnSelectorAllAsync(string selector, string expression, object? arg = null)
        => EvalOnSelectorAllAsync<JsonElement?>(selector, expression, arg);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task WaitForElementStateAsync(ElementState state, ElementHandleWaitForElementStateOptions? options = default)
    {
        await _elementChannel.WaitForElementStateAsync(new() { State = state.ToValueString() }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IElementHandle?> WaitForSelectorAsync(string selector, ElementHandleWaitForSelectorOptions? options = default)
    {
        var result = await _elementChannel.WaitForSelectorAsync(new() { Selector = selector, Strict = options?.Strict, State = options?.State.ToValueString() }, _frame.Timeout(options?.Timeout)).ConfigureAwait(false);
        return FromNullable(result.Element);
    }

    // .NET: the union of the values upstream is three overloads, with an array for a single
    // value. The options are the ones of the params of ElementHandle.selectOption.
    internal static (List<channels.ElementHandleChannel>? Elements, List<channels.ElementHandleSelectOptionParamsOptions>? Options) ConvertSelectOptionValues(IEnumerable<IElementHandle>? values)
    {
        var list = SelectOptionValuesToList(values);
        if (list == null)
        {
            return (null, null);
        }
        return (list.Select(v => ((ElementHandle)v)._elementChannel).ToList(), null);
    }

    internal static (List<channels.ElementHandleChannel>? Elements, List<channels.ElementHandleSelectOptionParamsOptions>? Options) ConvertSelectOptionValues(IEnumerable<string>? values)
    {
        var list = SelectOptionValuesToList(values);
        if (list == null)
        {
            return (null, null);
        }
        return (null, list.Select(valueOrLabel => new channels.ElementHandleSelectOptionParamsOptions { ValueOrLabel = valueOrLabel }).ToList());
    }

    internal static (List<channels.ElementHandleChannel>? Elements, List<channels.ElementHandleSelectOptionParamsOptions>? Options) ConvertSelectOptionValues(IEnumerable<SelectOptionValue>? values)
    {
        var list = SelectOptionValuesToList(values);
        if (list == null)
        {
            return (null, null);
        }
        return (null, list.Select(v => new channels.ElementHandleSelectOptionParamsOptions { Value = v.Value, Label = v.Label, Index = v.Index }).ToList());
    }

    // .NET: what the three overloads of convertSelectOptionValues() share. It returns null
    // where upstream returns {}.
    private static List<T>? SelectOptionValuesToList<T>(IEnumerable<T>? values)
    {
        if (values == null)
        {
            return null;
        }
        var list = values.ToList();
        if (list.Count == 0)
        {
            return null;
        }
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == null)
            {
                throw new PlaywrightException($"options[{i.ToJsString()}]: expected object, got null");
            }
        }
        return list;
    }

    private static bool FilePayloadExceedsSizeLimit(List<FilePayload> payloads)
    {
        return payloads.Aggregate(0L, (size, item) => size + (item.Buffer != null ? item.Buffer.Length : 0)) >= FileUtils.FileUploadSizeLimit;
    }

    // .NET: fs.promises.stat() is File.GetAttributes(), which is synchronous and throws the
    // FileNotFoundException of the runtime for a missing file.
    private static (List<string>? LocalPaths, string? LocalDirectory) ResolvePathsAndDirectoryForInputFiles(List<string> items)
    {
        List<string>? localPaths = null;
        string? localDirectory = null;
        foreach (string item in items)
        {
            var stat = File.GetAttributes(item);
            if (stat.HasFlag(FileAttributes.Directory))
            {
                if (localDirectory != null)
                {
                    throw new PlaywrightException("Multiple directories are not supported");
                }
                localDirectory = Path.GetFullPath(item);
                // .NET: path.resolve() drops the separator at the end of "dir/".
                if (localDirectory.Length > Path.GetPathRoot(localDirectory)!.Length)
                {
                    localDirectory = localDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }
            }
            else
            {
                localPaths ??= new();
                localPaths.Add(Path.GetFullPath(item));
            }
        }
        if (localPaths?.Count > 0 && localDirectory != null)
        {
            throw new PlaywrightException("File paths must be all files or a single directory");
        }
        return (localPaths, localDirectory);
    }

    // .NET: the union of the files upstream is two overloads, this one for the paths and the
    // next one for the buffers, so there is no check that the two are not mixed.
    internal static async Task<SetInputFilesFiles> ConvertInputFilesAsync(IEnumerable<string> files, BrowserContext context)
    {
        var items = files.ToList();

        // .NET: "items.some(item => typeof item === 'string')". No items are no buffers upstream.
        if (items.Count > 0)
        {
            var (localPaths, localDirectory) = ResolvePathsAndDirectoryForInputFiles(items);

            if (context._connection.IsRemote())
            {
                // .NET: Directory.GetFiles() gives the files with their paths, in all directories.
                // The files are listed on the thread pool, where upstream awaits readdir() and stat().
                var (filePaths, tempFiles) = await Task.Run(() =>
                {
                    var paths = localDirectory != null ? Directory.GetFiles(localDirectory, "*", SearchOption.AllDirectories).ToList() : localPaths!;
                    var tempFiles = paths.Select(file =>
                    {
                        double lastModifiedMs = (File.GetLastWriteTimeUtc(file) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                        return new channels.BrowserContextCreateTempFilesParamsItems
                        {
                            // .NET: netstandard2.0 has no Path.GetRelativePath(). The file is inside of the directory.
                            Name = localDirectory != null ? file.Substring(localDirectory.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : Path.GetFileName(file),
                            LastModifiedMs = lastModifiedMs,
                        };
                    }).ToList();
                    return (paths, tempFiles);
                }).ConfigureAwait(false);
                await context._connection.Dispatcher.SwitchTo();
                var result = await context.WrapApiCallAsync(
                    () => context._channel.CreateTempFilesAsync(
                        new()
                        {
                            RootDirName = localDirectory != null ? Path.GetFileName(localDirectory) : null,
                            Items = tempFiles,
                        },
                        TimeoutSettings.NoTimeout),
                    new() { Internal = true }).ConfigureAwait(false);
                var writableStreams = result.WritableStreams;
                var rootDir = result.RootDir;
                for (int i = 0; i < filePaths.Count; i++)
                {
                    var writable = WritableStream.From(writableStreams[i]);
                    // .NET: "stream.promises.pipeline()" is a copy and the end of the writable.
                    using (var readStream = File.OpenRead(filePaths[i]))
                    {
                        var writableStream = writable.Stream();
                        await readStream.CopyToAsync(writableStream).ConfigureAwait(false);
                        await writableStream.FinalAsync().ConfigureAwait(false);
                    }
                }
                await context._connection.Dispatcher.SwitchTo();
                return new()
                {
                    DirectoryStream = rootDir,
                    Streams = localDirectory != null ? null : writableStreams,
                };
            }
            return new()
            {
                LocalPaths = localPaths,
                LocalDirectory = localDirectory,
            };
        }

        return await ConvertInputFilesAsync(Array.Empty<FilePayload>(), context).ConfigureAwait(false);
    }

    internal static Task<SetInputFilesFiles> ConvertInputFilesAsync(IEnumerable<FilePayload> files, BrowserContext context)
    {
        var payloads = files.ToList();
        if (FilePayloadExceedsSizeLimit(payloads))
        {
            // .NET: a NotSupportedException, as before the port.
            throw new NotSupportedException("Cannot set buffer larger than 50Mb, please write it to a file and pass its path instead.");
        }
        return Task.FromResult(new SetInputFilesFiles
        {
            Payloads = payloads.Select(payload => new channels.ElementHandleSetInputFilesParamsPayloads { Name = payload.Name, MimeType = payload.MimeType, Buffer = payload.Buffer }).ToList(),
        });
    }

    // .NET: the type and the path of the options, and the string of the protocol as the result.
    internal static string? DetermineScreenshotType(ScreenshotType? type, string? path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            string? mimeType = MimeType.GetMimeTypeForPath(path!);
            if (mimeType == "image/png")
            {
                return "png";
            }
            else if (mimeType == "image/jpeg")
            {
                return "jpeg";
            }
            else if (mimeType == "image/webp")
            {
                return "webp";
            }
            throw new ArgumentException($"path: unsupported mime type \"{mimeType ?? "null"}\"");
        }
        return type.ToValueString();
    }
}

// .NET: Pick<channels.ElementHandleSetInputFilesParams, 'payloads' | 'localPaths' | 'localDirectory' | 'streams' | 'directoryStream'>.
internal class SetInputFilesFiles
{
    public List<channels.ElementHandleSetInputFilesParamsPayloads>? Payloads { get; set; }

    public List<string>? LocalPaths { get; set; }

    public string? LocalDirectory { get; set; }

    public List<channels.WritableStreamChannel>? Streams { get; set; }

    public channels.WritableStreamChannel? DirectoryStream { get; set; }
}
