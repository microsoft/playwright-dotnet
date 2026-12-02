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

/// <summary>
/// The driver of the tests runs as the one of the upstream tests, with <c>PWTEST_UNDER_TEST</c>: it gives
/// the pages <c>window.builtins</c>, among other things.
/// </summary>
[SetUpFixture]
#pragma warning disable CA1050 // A [SetUpFixture] outside of a namespace applies to the whole assembly.
public class DriverEnvironment
#pragma warning restore CA1050
{
    [OneTimeSetUp]
    public void SetDriverEnvironment()
    {
        Environment.SetEnvironmentVariable("PWTEST_UNDER_TEST", "1");
        Environment.SetEnvironmentVariable("PWTEST_SERVER_REGISTRY", Env.ServerRegistry);
        // .NET: crashTestFixtures of tests/config/commonFixtures.ts, a worker fixture of the crash tests
        // upstream. A worker here can have its driver before a class of tests starts, so the whole
        // test process sets the filter.
        if (Env.Platform == "linux")
        {
            // Large renderer core dumps delay crash events. Piped core handlers ignore RLIMIT_CORE.
            // This filter is inherited by child processes and leaves the browser sandbox enabled.
            File.WriteAllText("/proc/self/coredump_filter", "0");
        }
    }
}
