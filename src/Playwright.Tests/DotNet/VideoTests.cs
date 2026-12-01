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

/// <summary>Tests of <c>page.video()</c> that upstream does not have.</summary>
public class VideoTests : UpstreamBrowserTest
{
    // See https://github.com/microsoft/playwright-dotnet/pull/2673
    [DotNetTest]
    public async Task VideoPathSaveAsDoesNotHangImmediatelyAfterLaunchPersistentContextAndContextClose()
    {
        var (context, page) = await LaunchPersistent(new() { RecordVideoDir = Info.OutputPath("") });
        await context.CloseAsync();
        await Catch(() => page.Video.PathAsync());
        await Catch(() => page.Video.SaveAsAsync(Info.OutputPath("video.mp4")));
        await Catch(() => page.Video.DeleteAsync());
    }

    [DotNetTest]
    public async Task VideoSizeShouldRequireVideosPath()
    {
        var exception = await ThrowsAsync<PlaywrightException>(() => Browser.NewContextAsync(new()
        {
            RecordVideoSize = new() { Height = 100, Width = 100 }
        }));

        Assert.That(exception.Message, Does.Contain("\"RecordVideoSize\" option requires \"RecordVideoDir\" to be specified"));
    }

    [DotNetTest]
    public async Task VideoFpsShouldRequireVideosPath()
    {
        var exception = await ThrowsAsync<PlaywrightException>(() => Browser.NewContextAsync(new()
        {
            RecordVideoFps = 60
        }));

        Assert.That(exception.Message, Does.Contain("\"RecordVideoFps\" option requires \"RecordVideoDir\" to be specified"));
    }
}
