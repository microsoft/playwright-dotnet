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

/// <summary>Tests of <c>page.waitForNavigation()</c> with an action that upstream does not have.</summary>
public class PageWaitForNavigationTests : UpstreamPageTest
{
    [DotNetTest]
    public async Task ShouldTakeTimeoutIntoAccount()
    {
        await Page.GotoAsync(Server.Prefix + "/frames/one-frame.html");
        Page.SetDefaultNavigationTimeout(1_000);
        await ThrowsAsync<TimeoutException>(async () => await Page.RunAndWaitForNavigationAsync(() => Task.CompletedTask));
    }

    [DotNetTest]
    public async Task ShouldNotFailWithWaitForEvent()
    {
        var failed = false;
        EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (_, _) => failed = true;
        TaskScheduler.UnobservedTaskException += onUnobserved;

        await Page.GotoAsync(Server.EmptyPage);
        await Page.MainFrame.SetContentAsync(@$"
<!DOCTYPE html>
<html>
<body>
<form action='{Server.EmptyPage}'>
  <input type='text' id='fname' name='fname' value='John'><br>
  <input type='submit' value='Submit'>
</form> 
</body>
</html>
");
        await Task.Delay(TimeSpan.FromSeconds(3));
        await Page.RunAndWaitForNavigationAsync(async () =>
        {
            await Page.ClickAsync("text=Submit");
            await Task.Delay(TimeSpan.FromSeconds(3));
        });

        GC.Collect();
        GC.WaitForPendingFinalizers();
        TaskScheduler.UnobservedTaskException -= onUnobserved;
        Assert.That(failed, Is.False);
    }

    [DotNetTest]
    public async Task ShouldNotTimeOutWhenTheActionOutlivesTheTimeout()
    {
        var response = await Page.RunAndWaitForNavigationAsync(async () =>
        {
            await Page.GotoAsync(Server.EmptyPage);
            await Task.Delay(2500);
        }, new() { Timeout = 1500 });
        Assert.That(response.Url, Is.EqualTo(Server.EmptyPage));
    }
}
