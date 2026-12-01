/**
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

using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/selector-generator.spec.ts.</summary>
public class SelectorGeneratorTests
{
    public class SelectorGenerator : UpstreamPageTest
    {
        // it.skip(({ mode }) => mode !== 'default');
        [SetUp]
        public void Skip() => Info.Skip(Mode != "default");

        // .NET: left out, _showRecorder() is of the Node.js client, and the one test that is ported does
        // not need the recorder:
        // it.beforeEach(async ({ context, page }) => { await (context as any)._showRecorder({ language: 'javascript' }); });

        [UpstreamTest("GN-052 should use data-testid in strict errors")]
        public async Task ShouldUseDataTestidInStrictErrors()
        {
            const string content = @"
      <div>
        <div></div>
        <div>
          <div></div>
          <div></div>
        </div>
      </div>
      <div>
        <div class='foo bar:0' data-custom-id='One'>
        </div>
        <div class='foo bar:1' data-custom-id='Two'>
        </div>
      </div>
    ";

            async Task checkPage(IPage page)
            {
                await page.SetContentAsync(content);
                var error = await Catch(() => page.Locator(".foo").HoverAsync());
                Assert.That(error.Message, Does.Contain("strict mode violation"));
                Assert.That(error.Message, Does.Contain("<div class=\"foo bar:0"));
                Assert.That(error.Message, Does.Contain("<div class=\"foo bar:1"));
                Assert.That(error.Message, Does.Contain("aka GetByTestId(\"One\")"));
                Assert.That(error.Message, Does.Contain("aka GetByTestId(\"Two\")"));
            }

            Playwright.Selectors.SetTestIdAttribute("data-custom-id");
            // Check page and context that were created before setting the attribute.
            await checkPage(Page);

            var context2 = await ContextFactory();
            var page2 = await context2.NewPageAsync();
            // Check page and context that were created after setting the attribute.
            await checkPage(page2);
        }
    }
}
