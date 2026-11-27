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

using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Playwright.Helpers;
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
            // .NET: no name of the call in front of the message, "selectors.register: " upstream.
            throw new PlaywrightException($"\"{name}\" selector engine has been already registered");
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
