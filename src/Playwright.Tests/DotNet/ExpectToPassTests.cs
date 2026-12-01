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

using System.Diagnostics;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>
/// Tests of <c>Expect(() => ...).ToPassAsync()</c>. Upstream tests <c>toPass()</c> in
/// tests/playwright-test/expect-to-pass.spec.ts, which the registry does not have: a test below that is
/// named after a test of that file does what that test does.
/// </summary>
public class ExpectToPassTests : UpstreamBrowserTest
{
    [DotNetTest]
    public async Task ShouldRetryPredicate()
    {
        var i = 0;
        await Expect(() =>
        {
            Assert.That(++i, Is.EqualTo(3));
        }).ToPassAsync();
        Assert.That(i, Is.EqualTo(3));

        i = 0;
        await Expect(async () =>
        {
            await Task.Delay(50);
            Assert.That(++i, Is.EqualTo(3));
        }).ToPassAsync();
        Assert.That(i, Is.EqualTo(3));
    }

    [DotNetTest]
    public async Task ShouldRespectTimeout()
    {
        var error = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(() =>
        {
            Assert.That(1, Is.EqualTo(2));
        }).ToPassAsync(new() { Timeout = 100 }));
        Assert.That(error.Message, Does.Contain("Timeout 100ms exceeded while waiting on the predicate"));
        Assert.That(error.Message, Does.Contain("But was:  1"));
        Assert.That(error.InnerException, Is.InstanceOf<AssertionException>());
    }

    [DotNetTest]
    public async Task ShouldNotFailWhenUsedWithWebFirstAssertion()
    {
        var page = await PageFixture();
        var i = 0;
        await Expect(async () =>
        {
            if (++i < 3)
            {
                await Expect(page.Locator("body")).ToHaveTextAsync("foo", new() { Timeout = 1 });
            }
        }).ToPassAsync();
        Assert.That(i, Is.EqualTo(3));
    }

    [DotNetTest]
    public async Task ShouldRespectInterval()
    {
        var probes = 0;
        var stopwatch = Stopwatch.StartNew();
        await ThrowsAsync<PlaywrightAssertionException>(() => Expect(() =>
        {
            ++probes;
            Assert.That(1, Is.EqualTo(2));
        }).ToPassAsync(new() { Timeout = 1000, Intervals = [0, 10000] }));
        // Probe at 0 and epsilon.
        Assert.That(probes, Is.EqualTo(2));
        Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(5000));
    }

    [DotNetTest]
    public async Task ShouldUseCustomMessage()
    {
        var error = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(() =>
        {
            Assert.That(1, Is.EqualTo(3));
        }, "Custom message").ToPassAsync(new() { Timeout = 1 }));
        Assert.That(error.Message, Does.StartWith("Custom message\n\n"));

        error = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(async () =>
        {
            await Task.Yield();
            Assert.That(1, Is.EqualTo(3));
        }, "Custom message").ToPassAsync(new() { Timeout = 1 }));
        Assert.That(error.Message, Does.StartWith("Custom message\n\n"));
    }

    [DotNetTest]
    public async Task ShouldUseTheLastIntervalForTheFollowingRetries()
    {
        var probes = 0;
        await Expect(() =>
        {
            Assert.That(++probes, Is.EqualTo(5));
        }).ToPassAsync(new() { Intervals = [1] });
        Assert.That(probes, Is.EqualTo(5));
    }

    [DotNetTest]
    public async Task ShouldRetryWithoutTimeout()
    {
        var i = 0;
        await Expect(async () =>
        {
            await Task.Yield();
            Assert.That(++i, Is.EqualTo(3));
        }).ToPassAsync(new() { Timeout = 0, Intervals = [10] });
        Assert.That(i, Is.EqualTo(3));
    }

    [DotNetTest]
    public async Task ShouldBeAbleToSetDefaultTimeout()
    {
        try
        {
            SetDefaultExpectTimeout(1111);
            SetDefaultExpectToPassTimeout(100);
            var exception = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(() =>
            {
                Assert.That(1, Is.EqualTo(2));
            }).ToPassAsync());
            Assert.That(exception.Message, Does.Contain("Timeout 100ms exceeded while waiting on the predicate"));

            SetDefaultExpectToPassTimeout(30000);
            var i = 0;
            await Expect(async () =>
            {
                await Task.Delay(400);
                Assert.That(++i, Is.EqualTo(4));
            }).ToPassAsync();
        }
        finally
        {
            SetDefaultExpectTimeout(5000);
            SetDefaultExpectToPassTimeout(30000);
        }
    }

    [DotNetTest]
    public async Task ShouldTimeOutWhileTheCallbackIsRunning()
    {
        var stopwatch = Stopwatch.StartNew();
        var exception = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(() => Task.Delay(10000)).ToPassAsync(new() { Timeout = 100 }));
        Assert.That(exception.Message, Is.EqualTo("Timeout 100ms exceeded while waiting on the predicate"));
        Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(5000));

        stopwatch.Restart();
        exception = await ThrowsAsync<PlaywrightAssertionException>(() => Expect(() => Thread.Sleep(10000)).ToPassAsync(new() { Timeout = 100 }));
        Assert.That(exception.Message, Is.EqualTo("Timeout 100ms exceeded while waiting on the predicate"));
        Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(5000));
    }

    [DotNetTest]
    public void ShouldThrowForANullCallback()
    {
        Assert.Throws<ArgumentNullException>(() => Expect((Func<Task>)null));
        Assert.Throws<ArgumentNullException>(() => Expect((Action)null));
    }
}
