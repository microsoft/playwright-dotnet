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

namespace Microsoft.Playwright.Tests.Fixtures;

/// <summary><c>TraceViewerPage</c> of <c>tests/config/traceViewerFixtures.ts</c>: what <c>showTraceViewer()</c> and <c>runAndTrace()</c> give.</summary>
public sealed class TraceViewerPage
{
    public TraceViewerPage(IPage page, TestChildProcess process)
    {
        Page = page;
        Process = process;
        ActionTitles = page.Locator(".action-title");
        ActionsTree = page.GetByTestId("actions-tree");
        CallLines = page.Locator(".call-tab .call-line");
        LogLines = page.GetByRole(AriaRole.Listbox, new() { Name = "Log entries" }).GetByRole(AriaRole.Option);
        ConsoleLines = page.GetByRole(AriaRole.Tabpanel, new() { Name = "Console" }).GetByRole(AriaRole.Option);
        ConsoleLineMessages = page.Locator(".console-line-message");
        ErrorMessages = page.Locator(".error-message");
        ConsoleStacks = page.Locator(".console-stack");
        NetworkRequests = page.GetByRole(AriaRole.Listbox, new() { Name = "Network requests" }).GetByRole(AriaRole.Option);
        SnapshotContainer = page.Locator(".snapshot-container iframe.snapshot-visible[name=snapshot]");
        MetadataTab = page.GetByRole(AriaRole.Tabpanel, new() { Name = "Metadata" });
        SourceCodeTab = page.GetByRole(AriaRole.Tabpanel, new() { Name = "Source" });
        NetworkTab = page.GetByRole(AriaRole.Tabpanel, new() { Name = "Network" });

        SettingsDialog = page.GetByTestId("settings-toolbar-dialog");
        ThemeSetting = SettingsDialog.GetByRole(AriaRole.Combobox, new() { Name = "Theme" });
        DisplayCanvasContentSetting = page.Locator(".setting").GetByText("Display canvas content");
        DisplayAriaSetting = page.Locator(".setting").GetByText("Display Aria");
    }

    public IPage Page { get; }

    public TestChildProcess Process { get; }

    public ILocator ActionTitles { get; }

    public ILocator ActionsTree { get; }

    public ILocator CallLines { get; }

    public ILocator ConsoleLines { get; }

    public ILocator LogLines { get; }

    public ILocator ErrorMessages { get; }

    public ILocator ConsoleLineMessages { get; }

    public ILocator ConsoleStacks { get; }

    public ILocator NetworkRequests { get; }

    public ILocator MetadataTab { get; }

    public ILocator SnapshotContainer { get; }

    public ILocator SourceCodeTab { get; }

    public ILocator NetworkTab { get; }

    public ILocator SettingsDialog { get; }

    public ILocator ThemeSetting { get; }

    public ILocator DisplayCanvasContentSetting { get; }

    public ILocator DisplayAriaSetting { get; }

    public async Task ShowAllActions()
    {
        await Page.GetByRole(AriaRole.Button, new() { Name = "Filter actions" }).ClickAsync();
        await Page.Locator(".setting").GetByText("Network routes").ClickAsync();
        await Page.Locator(".setting").GetByText("Getters").ClickAsync();
        await Page.Locator(".setting").GetByText("Configuration").ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Filter actions" }).ClickAsync();
    }

    public ILocator StackFrames(bool? selected = null) =>
        Page.GetByRole(AriaRole.Listbox, new() { Name = "Stack trace" }).GetByRole(AriaRole.Option, new() { Selected = selected });

    public ILocator ActionIconsText(string action)
    {
        var entry = ActionsTree.GetByRole(AriaRole.Treeitem, new() { Name = action });
        return entry.Locator(".action-icon-value").Filter(new() { Visible = true });
    }

    public ILocator ActionIcons(string action) =>
        ActionsTree.GetByRole(AriaRole.Treeitem, new() { Name = action }).Locator(".action-icons").Filter(new() { Visible = true });

    public async Task ExpandAction(string title)
    {
        await ActionsTree.GetByRole(AriaRole.Treeitem, new() { Name = title }).Locator(".codicon-chevron-right").ClickAsync();
    }

    public async Task SelectAction(string title, int ordinal = 0)
    {
        await ActionsTree.GetByTitle(title).Nth(ordinal).ClickAsync();
    }

    public async Task HoverAction(string title, int ordinal = 0)
    {
        await ActionsTree.GetByRole(AriaRole.Treeitem, new() { Name = title }).Nth(ordinal).HoverAsync();
    }

    public async Task SelectSnapshot(string name)
    {
        await Page.GetByRole(AriaRole.Tab, new() { Name = name }).ClickAsync();
    }

    public async Task ShowErrorsTab()
    {
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Errors" }).ClickAsync();
    }

    public async Task ShowConsoleTab()
    {
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Console" }).ClickAsync();
    }

    public async Task ShowSourceTab()
    {
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Source" }).ClickAsync();
    }

    public async Task ShowNetworkTab()
    {
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Network" }).ClickAsync();
    }

    public async Task ShowMetadataTab()
    {
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Metadata" }).ClickAsync();
    }

    public async Task ShowSettings()
    {
        await Page.GetByRole(AriaRole.Button, new() { Name = "Settings" }).ClickAsync();
    }

    public async Task<IFrameLocator> SnapshotFrame(string actionName, int ordinal = 0, bool hasSubframe = false)
    {
        await SelectAction(actionName, ordinal);
        // await this.page.waitForEvent('frameattached') upstream: here a frame can attach between the
        // check and the wait, so the frames are counted again after a while.
        while (Page.Frames.Count < (hasSubframe ? 4 : 3))
        {
            await Task.Delay(50);
        }
        return Page.FrameLocator("iframe.snapshot-visible[name=snapshot]");
    }
}
