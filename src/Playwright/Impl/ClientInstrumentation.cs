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
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/clientInstrumentation.ts.
// .NET: nothing listens to the instrumentation today: it serves the test runner upstream.
// It is ported so that the calls to it stay where upstream has them. The options of a
// context are an object: .NET has an options class per method.

// Instrumentation can mutate the data, for example assign the callId.
internal interface IApiCallData
{
    string? Title { get; set; }

    List<channels.StackFrame> Frames { get; set; }

    object? UserData { get; set; }

    string? CallId { get; set; }

    Exception? Error { get; set; }
}

internal class ApiCallChannel
{
    public required string Type { get; set; }

    public required string Method { get; set; }

    public object? Params { get; set; }
}

internal class WillPauseOptions
{
    public required bool KeepTestTimeout { get; set; }
}

internal interface IClientInstrumentation
{
    void AddListener(ClientInstrumentationListener listener);

    void RemoveListener(ClientInstrumentationListener listener);

    void RemoveAllListeners();

    void OnApiCallBegin(IApiCallData apiCall, ApiCallChannel channel);

    void OnApiCallEnd(IApiCallData apiCall);

    void OnWillPause(WillPauseOptions options);

    void OnPage(Page page);

    Task RunBeforeCreateBrowserContextAsync(object options);

    Task RunBeforeCreateRequestContextAsync(object options);

    Task RunAfterCreateBrowserContextAsync(BrowserContext context);

    Task RunAfterCreateRequestContextAsync(APIRequestContext context);

    Task RunBeforeCloseBrowserContextAsync(BrowserContext context);

    Task RunBeforeCloseRequestContextAsync(APIRequestContext context);
}

// .NET: an interface of upstream with optional members is a class with virtual members here.
internal class ClientInstrumentationListener
{
    public virtual void OnApiCallBegin(IApiCallData apiCall, ApiCallChannel channel)
    {
    }

    public virtual void OnApiCallEnd(IApiCallData apiCall)
    {
    }

    public virtual void OnWillPause(WillPauseOptions options)
    {
    }

    public virtual void OnPage(Page page)
    {
    }

    public virtual Task RunBeforeCreateBrowserContextAsync(object options) => Task.CompletedTask;

    public virtual Task RunBeforeCreateRequestContextAsync(object options) => Task.CompletedTask;

    public virtual Task RunAfterCreateBrowserContextAsync(BrowserContext context) => Task.CompletedTask;

    public virtual Task RunAfterCreateRequestContextAsync(APIRequestContext context) => Task.CompletedTask;

    public virtual Task RunBeforeCloseBrowserContextAsync(BrowserContext context) => Task.CompletedTask;

    public virtual Task RunBeforeCloseRequestContextAsync(APIRequestContext context) => Task.CompletedTask;
}

// .NET: createInstrumentation() returns a Proxy upstream, which calls the member of every
// listener by its name. C# has no Proxy, so every member is written out.
internal class ClientInstrumentation : IClientInstrumentation
{
    private readonly List<ClientInstrumentationListener> _listeners = new();

    internal static IClientInstrumentation CreateInstrumentation() => new ClientInstrumentation();

    public void AddListener(ClientInstrumentationListener listener) => _listeners.Add(listener);

    public void RemoveListener(ClientInstrumentationListener listener) => _listeners.Remove(listener);

    public void RemoveAllListeners() => _listeners.Clear();

    public void OnApiCallBegin(IApiCallData apiCall, ApiCallChannel channel)
    {
        foreach (var listener in _listeners.ToArray())
        {
            listener.OnApiCallBegin(apiCall, channel);
        }
    }

    public void OnApiCallEnd(IApiCallData apiCall)
    {
        foreach (var listener in _listeners.ToArray())
        {
            listener.OnApiCallEnd(apiCall);
        }
    }

    public void OnWillPause(WillPauseOptions options)
    {
        foreach (var listener in _listeners.ToArray())
        {
            listener.OnWillPause(options);
        }
    }

    public void OnPage(Page page)
    {
        foreach (var listener in _listeners.ToArray())
        {
            listener.OnPage(page);
        }
    }

    public async Task RunBeforeCreateBrowserContextAsync(object options)
    {
        foreach (var listener in _listeners.ToArray())
        {
            await listener.RunBeforeCreateBrowserContextAsync(options).ConfigureAwait(false);
        }
    }

    public async Task RunBeforeCreateRequestContextAsync(object options)
    {
        foreach (var listener in _listeners.ToArray())
        {
            await listener.RunBeforeCreateRequestContextAsync(options).ConfigureAwait(false);
        }
    }

    public async Task RunAfterCreateBrowserContextAsync(BrowserContext context)
    {
        foreach (var listener in _listeners.ToArray())
        {
            await listener.RunAfterCreateBrowserContextAsync(context).ConfigureAwait(false);
        }
    }

    public async Task RunAfterCreateRequestContextAsync(APIRequestContext context)
    {
        foreach (var listener in _listeners.ToArray())
        {
            await listener.RunAfterCreateRequestContextAsync(context).ConfigureAwait(false);
        }
    }

    public async Task RunBeforeCloseBrowserContextAsync(BrowserContext context)
    {
        foreach (var listener in _listeners.ToArray())
        {
            await listener.RunBeforeCloseBrowserContextAsync(context).ConfigureAwait(false);
        }
    }

    public async Task RunBeforeCloseRequestContextAsync(APIRequestContext context)
    {
        foreach (var listener in _listeners.ToArray())
        {
            await listener.RunBeforeCloseRequestContextAsync(context).ConfigureAwait(false);
        }
    }
}
