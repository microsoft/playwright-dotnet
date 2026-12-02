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

/// <summary>Port of packages/playwright-core/src/client/selectors.ts.</summary>
internal class Selectors : ISelectors
{
    // .NET: Selectors is not a channel owner, and its state belongs to the dispatcher thread
    // of the connection. It gets there through the Playwright object that made it.
    private readonly Playwright _playwright;
    private readonly List<channels.SelectorEngine> _selectorEngines = new();
    private string? _testIdAttributeName;
    internal readonly HashSet<BrowserContext> _contextsForSelectors = new();

    internal Selectors(Playwright playwright)
    {
        _playwright = playwright;
    }

    // .NET: the script is a string or a path, the Script and the Path of the options.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task RegisterAsync(string name, SelectorsRegisterOptions? options = default) => _playwright.RunOnDispatcherAsync(async () =>
    {
        if (_selectorEngines.Any(engine => engine.Name == name))
        {
            // .NET: "selectors.register: " upstream, written out there too: nothing wraps this method.
            throw new PlaywrightException($"Selectors.RegisterAsync: \"{name}\" selector engine has been already registered");
        }

        string source = await ClientHelper.EvaluationScriptAsync(options?.Script, options?.Path, false).ConfigureAwait(false);
        await _playwright._connection.Dispatcher.SwitchTo();
        var selectorEngine = new channels.SelectorEngine { ContentScript = options?.ContentScript, Name = name, Source = source };
        // .NET: a HashSet can not change while it is enumerated. A Set of JavaScript can: the
        // loop gets to a context that was added meanwhile, and not to one that was removed.
        var visited = new HashSet<BrowserContext>();
        while (true)
        {
            var context = _contextsForSelectors.FirstOrDefault(c => !visited.Contains(c));
            if (context == null)
            {
                break;
            }
            visited.Add(context);
            await context._channel.RegisterSelectorEngineAsync(new() { SelectorEngine = selectorEngine }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        _selectorEngines.Add(selectorEngine);
    });

    internal async Task RegisterOnContextAsync(BrowserContext context)
    {
        // .NET: a List can not change while it is enumerated. An array of JavaScript can: the
        // loop gets to an engine that was added meanwhile.
        for (int i = 0; i < _selectorEngines.Count; i++)
        {
            await context._channel.RegisterSelectorEngineAsync(new() { SelectorEngine = _selectorEngines[i] }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        if (_testIdAttributeName != null)
        {
            await context._channel.SetTestIdAttributeNameAsync(new() { TestIdAttributeName = _testIdAttributeName }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
    }

    public void SetTestIdAttribute(string attributeName)
    {
        // .NET: a synchronous method runs on the thread of the caller, where GetByTestId() reads
        // the name of the attribute. The rest is state of the dispatcher thread, which gets to
        // it in the order of the calls.
        Locator.SetTestIdAttribute(attributeName);
        _playwright._connection.Dispatcher.RunOrPost(() =>
        {
            _testIdAttributeName = attributeName;
            foreach (var context in _contextsForSelectors)
            {
                context._options.TestIdAttributeName = attributeName;
                context._channel.SetTestIdAttributeNameAsync(new() { TestIdAttributeName = attributeName }, TimeoutSettings.NoTimeout).IgnoreException();
            }
        });
    }

    // .NET: an options class can not get two more properties, so this fills the params that
    // prepareBrowserContextParams() made from the options. They get there through "...options" upstream.
    internal void WithSelectorOptions(channels.IContextOptionsMixin @params)
    {
        @params.SelectorEngines = _selectorEngines;
        @params.TestIdAttributeName = _testIdAttributeName;
    }
}
