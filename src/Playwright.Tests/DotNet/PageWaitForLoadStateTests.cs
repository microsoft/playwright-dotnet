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

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>page.waitForLoadState()</c> that upstream does not have.</summary>
public class PageWaitForLoadStateTests : UpstreamPageTest
{
    // See https://github.com/microsoft/playwright-dotnet/issues/3399
    [DotNetTest]
    public async Task ShouldObserveLoadStateFiredWhileTheWaitIsBeingSetUp()
    {
        // The `load` state arrives while another thread is calling WaitForLoadStateAsync, a
        // random moment later each time. The wait checks the recorded states and subscribes to
        // the next one in one step, so the state lands either before the check or after the
        // subscription, never in between, where it used to be lost until the timeout.
        var frame = (Impl.Frame)Page.MainFrame;
        var dispatcher = frame._connection.Dispatcher;
        await Page.GotoAsync(Server.EmptyPage);

        var random = new Random(3399);
        for (int i = 0; i < 200; i++)
        {
            // Forget the recorded state, so that the wait has to observe the event.
            dispatcher.Post(() => frame._channel.Emit("loadstate", new Protocol.FrameLoadstateEvent { Remove = "load" }));
            int spin = random.Next(0, 20000);
            var fire = Task.Run(() =>
            {
                Thread.SpinWait(spin);
                dispatcher.Post(() => frame._channel.Emit("loadstate", new Protocol.FrameLoadstateEvent { Add = "load" }));
            });
            await frame.WaitForLoadStateAsync(LoadState.Load, new() { Timeout = 5000 });
            await fire;
        }
    }
}
