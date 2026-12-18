/**
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;

namespace Microsoft.Playwright.Tests.Library.Webkit;

/// <summary>Port of tests/library/webkit/launcher.spec.ts.</summary>
public class LauncherTests : UpstreamBrowserTest
{
    [SetUp]
    public void Skip() => Info.Skip(IsFrozenWebkit, "Launch settings require a recent WebKit build");

    public override BrowserTypeLaunchOptions LaunchOptions() => new(base.LaunchOptions()) { WebkitSettings = new Dictionary<string, object> { ["TabsToLinks"] = true } };

    [UpstreamTest("BT-109 should ${tabsToLinks ? 'include' : 'skip'} links when tabbing on the initial page of a persistent context")]
    [TestCase(true)]
    [TestCase(false)]
    public async Task ShouldLinksWhenTabbingOnTheInitialPageOfAPersistentContext(bool tabsToLinks)
    {
        var (_, page) = await LaunchPersistent(new() { WebkitSettings = new Dictionary<string, object> { ["TabsToLinks"] = tabsToLinks } });
        await page.SetContentAsync("<input><a href=\"#\">Link</a><input>");

        await page.GetByRole(AriaRole.Textbox).First.FocusAsync();
        await page.Keyboard.PressAsync("Tab");
        await Expect(tabsToLinks ? page.GetByRole(AriaRole.Link) : page.GetByRole(AriaRole.Textbox).Last).ToBeFocusedAsync();
    }

    [UpstreamTest("BT-110 should tab through buttons and links when the browser opts in")]
    public async Task ShouldTabThroughButtonsAndLinksWhenTheBrowserOptsIn()
    {
        var page = await PageFixture();
        await CheckTabFocus(page);
    }

    private static async Task CheckTabFocus(IPage page)
    {
        await page.SetContentAsync(@"
    <button>First</button>
    <button>Second</button>
    <a href=""#"">Link</a>
    <script>
      document.addEventListener('keydown', event => {
        if (event.key === 'Tab')
          document.body.dataset.tabAltKey = String(event.altKey);
      });
    </script>
  ");
        var first = page.GetByRole(AriaRole.Button, new() { Name = "First" });
        var second = page.GetByRole(AriaRole.Button, new() { Name = "Second" });
        var link = page.GetByRole(AriaRole.Link, new() { Name = "Link" });
        await first.FocusAsync();
        await page.Keyboard.PressAsync("Tab");
        await Expect(second).ToBeFocusedAsync();
        await Expect(page.Locator("body")).ToHaveAttributeAsync("data-tab-alt-key", "false");
        await page.Keyboard.PressAsync("Tab");
        await Expect(link).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Expect(second).ToBeFocusedAsync();
    }
}
