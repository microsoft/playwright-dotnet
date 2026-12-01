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

using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of the frames of a page that upstream does not have.</summary>
public class FrameHierarchyTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldAllowAttachingFramesWhileEnumeratingChildFrames()
    {
        // ChildFrames used to hand out the live list, so a frame attached from inside the loop
        // made the next MoveNext throw "Collection was modified".
        await Page.GotoAsync(Server.EmptyPage);
        await AttachFrame(Page, "frame1", Server.EmptyPage);
        foreach (var frame in Page.MainFrame.ChildFrames)
        {
            await AttachFrame(Page, "frame2", Server.EmptyPage);
        }
        Assert.That(Page.MainFrame.ChildFrames.Count, Is.EqualTo(2));
        int next = 3;
        foreach (var frame in Page.Frames)
        {
            await AttachFrame(Page, $"frame{next++}", Server.EmptyPage);
        }
        Assert.That(Page.Frames.Count, Is.EqualTo(6));
    }

    [DotNetTest]
    public void FrameByUrlShouldThrowWithoutAMatcher()
    {
        Assert.Throws<PlaywrightException>(() => Page.FrameByUrl((string)null));
        Assert.Throws<PlaywrightException>(() => Page.FrameByUrl((System.Text.RegularExpressions.Regex)null));
    }
}
