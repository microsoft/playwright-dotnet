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
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/tracing.ts.

internal class Tracing : ChannelOwner<channels.TracingChannel, channels.TracingInitializer>, ITracing
{
    private bool _includeSources;
    private readonly HashSet<string> _additionalSources = new();
    private bool _isLive;
    internal string? _tracesDir;
    internal string? _stacksId;
    private bool _isTracing;
    private string? _harId;
    private readonly Dictionary<string, (string Path, string? ResourcesDir)> _harRecorders = new();

    internal static Tracing From(channels.TracingChannel channel)
    {
        return (Tracing)channel._object!;
    }

    internal Tracing(ChannelOwner parent, string type, string guid, channels.TracingInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> StartAsync(TracingStartOptions? options = default) => WrapApiCallAsync<IAsyncDisposable>(async () =>
    {
        _includeSources = options?.Sources == true;
        _isLive = options?.Live == true;
        // .NET: the "snapshots" object of upstream is flat: Snapshots, AriaSnapshots and
        // ScreenSnapshots. There is no "_coverage" option.
        await _channel.TracingStartAsync(
            new()
            {
                Name = options?.Name,
                SnapshotDom = options?.Snapshots,
                SnapshotAria = options?.AriaSnapshots,
                SnapshotScreen = options?.ScreenSnapshots,
                Screencast = options?.Screenshots,
                Live = options?.Live,
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
        var result = await _channel.TracingStartChunkAsync(new() { Name = options?.Name, Title = options?.Title }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        await StartCollectingStacksAsync(result.TraceName, _isLive).ConfigureAwait(false);
        return new DisposableStub(() => StopAsync());
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> StartChunkAsync(TracingStartChunkOptions? options = default) => WrapApiCallAsync<IAsyncDisposable>(async () =>
    {
        var result = await _channel.TracingStartChunkAsync(new() { Name = options?.Name, Title = options?.Title }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        await StartCollectingStacksAsync(result.TraceName, _isLive).ConfigureAwait(false);
        return new DisposableStub(() => StopChunkAsync());
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> GroupAsync(string name, TracingGroupOptions? options = default) => RunOnDispatcherAsync<IAsyncDisposable>(async () =>
    {
        if (options?.Location != null)
        {
            _additionalSources.Add(options.Location.File);
        }
        await _channel.TracingGroupAsync(
            new()
            {
                Name = name,
                Location = options?.Location != null ? new() { File = options.Location.File, Line = options.Location.Line, Column = options.Location.Column } : null,
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return new DisposableStub(() => GroupEndAsync());
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task GroupEndAsync()
    {
        await _channel.TracingGroupEndAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    private async Task StartCollectingStacksAsync(string traceName, bool live)
    {
        if (!_isTracing)
        {
            _isTracing = true;
            _connection.SetIsTracing(true);
        }
        var localUtils = _connection.LocalUtils();
        var result = localUtils != null ? await localUtils.TracingStartedAsync(new() { TracesDir = _tracesDir, TraceName = traceName, Live = live }).ConfigureAwait(false) : null;
        _stacksId = result?.StacksId;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task StopChunkAsync(TracingStopChunkOptions? options = default) => WrapApiCallAsync(async () =>
    {
        await DoStopChunkAsync(options?.Path).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task StopAsync(TracingStopOptions? options = default) => WrapApiCallAsync(async () =>
    {
        ExceptionDispatchInfo? error = null;
        try
        {
            await DoStopChunkAsync(options?.Path).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            error = ExceptionDispatchInfo.Capture(e);
        }
        await _channel.TracingStopAsync(new(), TimeoutSettings.NoTimeout).ConfigureAwait(false);
        error?.Throw();
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAsyncDisposable> StartHarAsync(string path, TracingStartHarOptions? options = default) => WrapApiCallAsync<IAsyncDisposable>(async () =>
    {
        if (!string.IsNullOrEmpty(_harId))
        {
            throw new PlaywrightException("HAR recording has already been started");
        }
        if (!string.IsNullOrEmpty(options?.ResourcesDir) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new PlaywrightException("ResourcesDir option is not compatible with a .zip har file");
        }
        string defaultContent = path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? "attach" : "embed";
        var harOptions = new RecordIntoHAROptions
        {
            UrlString = options?.UrlFilterString ?? options?.UrlFilter,
            UrlRegex = options?.UrlFilterRegex,
            UpdateContent = options?.Content.ToValueString() ?? defaultContent,
            UpdateMode = options?.Mode.ToValueString() ?? "full",
            ResourcesDir = options?.ResourcesDir,
        };
        _harId = await RecordIntoHARAsync(path, null, harOptions).ConfigureAwait(false);
        return new DisposableStub(() => StopHarAsync());
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task StopHarAsync() => WrapApiCallAsync(async () =>
    {
        string? harId = _harId;
        if (string.IsNullOrEmpty(harId))
        {
            throw new PlaywrightException("HAR recording has not been started");
        }
        _harId = null;
        await ExportHARAsync(harId!).ConfigureAwait(false);
    });

    internal async Task<string> RecordIntoHARAsync(string har, Page? page, RecordIntoHAROptions? options = null)
    {
        har = Path.GetFullPath(har);
        string? resourcesDir = !string.IsNullOrEmpty(options?.ResourcesDir) ? Path.GetFullPath(options!.ResourcesDir!) : null;
        bool isZip = har.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        var result = await _channel.HarStartAsync(
            new()
            {
                Page = page?._channel,
                Options = new()
                {
                    Content = options?.UpdateContent ?? "attach",
                    UrlGlob = options?.UrlString,
                    UrlRegexSource = options?.UrlRegex?.GetSourceAndFlags().Source,
                    UrlRegexFlags = options?.UrlRegex?.GetSourceAndFlags().Flags,
                    Mode = options?.UpdateMode ?? "minimal",
                    HarPath = isZip ? null : har,
                    ResourcesDir = resourcesDir,
                },
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
        _harRecorders[result.HarId] = (har, resourcesDir);
        return result.HarId;
    }

    // .NET: upstream passes the options of routeFromHAR() on. Here they are a class of the
    // API for the context and another one for the page.
    internal Task<string> RecordIntoHARAsync(string har, Page? page, BrowserContextRouteFromHAROptions? options)
        => RecordIntoHARAsync(har, page, new RecordIntoHAROptions { UrlString = options?.UrlString ?? options?.Url, UrlRegex = options?.UrlRegex, UpdateContent = options?.UpdateContent.ToValueString(), UpdateMode = options?.UpdateMode.ToValueString() });

    internal Task<string> RecordIntoHARAsync(string har, Page? page, PageRouteFromHAROptions? options)
        => RecordIntoHARAsync(har, page, new RecordIntoHAROptions { UrlString = options?.UrlString ?? options?.Url, UrlRegex = options?.UrlRegex, UpdateContent = options?.UpdateContent.ToValueString(), UpdateMode = options?.UpdateMode.ToValueString() });

    internal async Task ExportHARAsync(string harId)
    {
        if (!_harRecorders.TryGetValue(harId, out var harParams))
        {
            return;
        }
        _harRecorders.Remove(harId);
        string harPath = harParams.Path;
        bool isLocal = !_connection.IsRemote();
        bool isZip = harPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

        if (isLocal)
        {
            var entriesResult = await _channel.HarExportAsync(new() { HarId = harId, Mode = "entries" }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            if (!isZip)
            {
                // Server wrote HAR and resources to the user's chosen paths.
                return;
            }
            var zipLocalUtils = _connection.LocalUtils();
            if (zipLocalUtils == null)
            {
                throw new PlaywrightException("Cannot save zipped HAR in thin clients");
            }
            await zipLocalUtils.ZipAsync(new() { ZipFile = harPath, Entries = entriesResult.Entries!, Mode = "write", IncludeSources = false, AdditionalSources = new() }).ConfigureAwait(false);
            return;
        }

        var archiveResult = await _channel.HarExportAsync(new() { HarId = harId, Mode = "archive" }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        var artifact = Artifact.From(archiveResult.Artifact!);
        if (isZip)
        {
            await artifact.SaveAsAsync(harPath).ConfigureAwait(false);
            await artifact.DeleteAsync().ConfigureAwait(false);
            return;
        }
        var localUtils = _connection.LocalUtils();
        if (localUtils == null)
        {
            throw new PlaywrightException("Uncompressed har is not supported in thin clients");
        }
        await artifact.SaveAsAsync(harPath + ".tmp").ConfigureAwait(false);
        await localUtils.HarUnzipAsync(new() { ZipFile = harPath + ".tmp", HarFile = harPath, ResourcesDir = harParams.ResourcesDir }).ConfigureAwait(false);
        await artifact.DeleteAsync().ConfigureAwait(false);
    }

    internal Task ExportAllHarsAsync() => WrapApiCallAsync(
        async () =>
        {
            await Task.WhenAll(_harRecorders.Keys.ToList().Select(harId => ExportHARAsync(harId)).ToList()).ConfigureAwait(false);
        },
        new() { Internal = true });

    private async Task DoStopChunkAsync(string? filePath)
    {
        ResetStackCounter();

        var additionalSources = _additionalSources.ToList();
        _additionalSources.Clear();
        string? stacksId = _stacksId;
        _stacksId = null;

        try
        {
            await SaveChunkAsync(filePath, stacksId, additionalSources).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Release the stack session even on failure, otherwise later traces keep appending to it.
            if (!string.IsNullOrEmpty(stacksId))
            {
                var localUtils = _connection.LocalUtils();
                if (localUtils != null)
                {
                    try
                    {
                        await localUtils.TraceDiscardedAsync(new() { StacksId = stacksId! }).ConfigureAwait(false);
                    }
                    catch (Exception)
                    {
                    }
                }
            }
            throw;
        }
    }

    private async Task SaveChunkAsync(string? filePath, string? stacksId, List<string> additionalSources)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            // Not interested in artifacts.
            await _channel.TracingStopChunkAsync(new() { Mode = "discard" }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(stacksId))
            {
                await _connection.LocalUtils()!.TraceDiscardedAsync(new() { StacksId = stacksId! }).ConfigureAwait(false);
            }
            return;
        }

        var localUtils = _connection.LocalUtils();
        if (localUtils == null)
        {
            throw new PlaywrightException("Cannot save trace in thin clients");
        }

        filePath = Path.GetFullPath(filePath!);
        bool isLocal = !_connection.IsRemote();

        if (isLocal)
        {
            var entriesResult = await _channel.TracingStopChunkAsync(new() { Mode = "entries" }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
            await localUtils.ZipAsync(new() { ZipFile = filePath!, Entries = entriesResult.Entries!, Mode = "write", StacksId = stacksId, IncludeSources = _includeSources, AdditionalSources = additionalSources }).ConfigureAwait(false);
            return;
        }

        var result = await _channel.TracingStopChunkAsync(new() { Mode = "archive" }, TimeoutSettings.NoTimeout).ConfigureAwait(false);

        // The artifact may be missing if the browser closed while stopping tracing.
        if (result.Artifact == null)
        {
            if (!string.IsNullOrEmpty(stacksId))
            {
                await localUtils.TraceDiscardedAsync(new() { StacksId = stacksId! }).ConfigureAwait(false);
            }
            return;
        }

        // Save trace to the final local file.
        var artifact = Artifact.From(result.Artifact);
        try
        {
            await artifact.SaveAsAsync(filePath!).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Delete the artifact best-effort, the save error is the one to surface.
            try
            {
                await artifact.DeleteAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
            throw;
        }
        await artifact.DeleteAsync().ConfigureAwait(false);

        await localUtils.ZipAsync(new() { ZipFile = filePath!, Entries = new(), Mode = "append", StacksId = stacksId, IncludeSources = _includeSources, AdditionalSources = additionalSources }).ConfigureAwait(false);
    }

    internal void ResetStackCounter()
    {
        if (_isTracing)
        {
            _isTracing = false;
            _connection.SetIsTracing(false);
        }
    }
}

// .NET: the options of _recordIntoHAR(), an inline type upstream. The union
// "string | RegExp" of "url" is UrlString and UrlRegex.
internal class RecordIntoHAROptions
{
    public string? UrlString { get; set; }

    public Regex? UrlRegex { get; set; }

    // 'attach' | 'embed' | 'omit'
    public string? UpdateContent { get; set; }

    // 'minimal' | 'full'
    public string? UpdateMode { get; set; }

    public string? ResourcesDir { get; set; }
}
