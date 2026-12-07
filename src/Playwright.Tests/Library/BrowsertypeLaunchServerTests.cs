/**
 * Copyright 2017 Google Inc. All rights reserved.
 * Modifications copyright (c) Microsoft Corporation.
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
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/browsertype-launch-server.spec.ts.</summary>
public class BrowsertypeLaunchServerTests
{
    public class LaunchServer : UpstreamPlaywrightTest
    {
        [SetUp]
        public void Skip() => Info.Skip(Mode != "default");

        [UpstreamTest("BT-106 launch-server should exit with an error when startup fails")]
        public async Task LaunchServerShouldExitWithAnErrorWhenStartupFails()
        {
            var configFile = Info.OutputPath("missing.json");
            var server = ChildProcess(new()
            {
                Command = [NodeProcess.ExecPath, "--unhandled-rejections=warn", NodeProcess.CliPath, "launch-server", "--browser", BrowserName, "--config", configFile],
            });
            ExpectToEqual(await server.Exited, new { exitCode = 1, signal = (string)null });
            Assert.That(server.Stderr, Does.Contain("ENOENT"));
            Assert.That(server.Stderr, Does.Contain(configFile));
            Assert.That(server.Stderr, Does.Not.Contain("UnhandledPromiseRejectionWarning"));
            Assert.That(server.Stdout, Is.EqualTo(""));
        }
    }
}
