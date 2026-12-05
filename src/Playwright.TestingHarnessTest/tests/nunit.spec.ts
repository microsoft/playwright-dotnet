/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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

import fs from 'fs';
import { test, expect } from './baseTest';

test.use({ testMode: 'nunit' });

test('should be able to forward DEBUG=pw:api env var', async ({ runTest }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              await Page.SetContentAsync("<button disabled>Click me</button>");
              try
              {
                  await Page.Locator("button").ClickAsync(new() { Timeout = 1_000 });
              }
              catch
              {
              }
          }
      }`,
    '.runsettings': `
      <?xml version="1.0" encoding="utf-8"?>
      <RunSettings>
        <RunConfiguration>
          <EnvironmentVariables>
            <DEBUG>pw:api</DEBUG>
          </EnvironmentVariables>
        </RunConfiguration>
      </RunSettings>`,
  }, 'dotnet test --settings=.runsettings', {
    // Workaround for https://github.com/nunit/nunit/issues/4144
    PWAPI_TO_STDOUT: '1',
  });
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
  expect(result.stdout).toContain("pw:api")
  expect(result.stdout).toContain("element is not enabled")
  expect(result.stdout).toContain("retrying click action")
});

test('should be able to set the browser via the runsettings file', async ({ runTest }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("BrowserName: " + BrowserName);
              Console.WriteLine("BrowserType: " + BrowserType.Name);
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }
      }`,
    '.runsettings': `
    <?xml version="1.0" encoding="utf-8"?>
    <RunSettings>
      <Playwright>
        <BrowserName>webkit</BrowserName>
      </Playwright>
    </RunSettings>
    `,
  }, 'dotnet test --settings=.runsettings');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
  expect(result.stdout).toContain("BrowserName: webkit")
  expect(result.stdout).toContain("BrowserType: webkit")
  expect(/User-Agent: .*WebKit.*/.test(result.stdout)).toBeTruthy()
});

test.describe('browser from env', () => {
  const files = {
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("BrowserName: " + BrowserName);
              Console.WriteLine("BrowserType: " + BrowserType.Name);
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }
      }`,
    '.runsettings': `
    <?xml version="1.0" encoding="utf-8"?>
    <RunSettings>
      <Playwright>
        <BrowserName>webkit</BrowserName>
      </Playwright>
    </RunSettings>
    `,
  };

  test('should prioritize PLAYWRIGHT_BROWSER over the runsettings file', async ({ runTest }) => {
    const result = await runTest(files, 'dotnet test --settings=.runsettings', {
      PLAYWRIGHT_BROWSER: 'firefox',
    });
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
    expect(result.stdout).toContain("BrowserName: firefox")
    expect(result.stdout).toContain("BrowserType: firefox")
    expect(/User-Agent: .*Firefox.*/.test(result.stdout)).toBeTruthy()
  });

  test('should throw when PLAYWRIGHT_BROWSER is not a browser name', async ({ runTest }) => {
    const result = await runTest(files, 'dotnet test --settings=.runsettings', {
      PLAYWRIGHT_BROWSER: 'wslview',
    });
    expect(result.passed).toBe(0);
    expect(result.failed).toBe(1);
    expect(result.total).toBe(1);
    expect(result.rawStdout).toContain("Invalid browser name from 'PLAYWRIGHT_BROWSER' environment variable")
    expect(result.rawStdout).toContain("Actual browser: 'wslview'")
  });
});

test('should be able to make the browser headed via the env', async ({ runTest }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("BrowserName: " + BrowserName);
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }
      }`,
  }, 'dotnet test', {
    HEADED: '1'
  });
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
  expect(result.stdout).toContain("BrowserName: chromium")
  expect(result.stdout).not.toContain("Headless")
});

test('should be able to parse BrowserName and LaunchOptions.Headless from runsettings', async ({ runTest }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("BrowserName: " + BrowserName);
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }
      }`,
      '.runsettings': `
        <?xml version="1.0" encoding="utf-8"?>
        <RunSettings>
          <Playwright>
            <LaunchOptions>
              <Headless>false</Headless>
            </LaunchOptions>
            <!-- Order here is important, so that LaunchOptions comes first -->
            <BrowserName>firefox</BrowserName>
          </Playwright>
        </RunSettings>
      `,
  }, 'dotnet test --settings=.runsettings');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
  expect(result.stdout).toContain("BrowserName: firefox")
  expect(result.stdout).not.toContain("Headless")
});

test('should be able to parse LaunchOptions.Proxy from runsettings', async ({ runTest, proxyServer, server }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
              await Page.GotoAsync("${server.EMPTY_PAGE}");
          }
      }`,
      '.runsettings': `
        <?xml version="1.0" encoding="utf-8"?>
        <RunSettings>
            <Playwright>
                <BrowserName>chromium</BrowserName>
                <LaunchOptions>
                    <Headless>false</Headless>
                    <Proxy>
                        <Server>${proxyServer.listenAddr()}</Server>
                        <Username>user</Username>
                        <Password>pwd</Password>
                    </Proxy>
                </LaunchOptions>
            </Playwright>
        </RunSettings>
      `,
  }, 'dotnet test --settings=.runsettings');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);

  expect(result.stdout).not.toContain("Headless");

  const { url, auth } = proxyServer.requests.find(r => r.url === server.EMPTY_PAGE)!;
  expect(url).toBe(server.EMPTY_PAGE);
  expect(auth).toBe('user:pwd');
});

test('should be able to parse LaunchOptions.Args from runsettings', async ({ runTest }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using NUnit.Framework;
      using Microsoft.Playwright.NUnit;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }
      }`,
      '.runsettings': `
        <?xml version="1.0" encoding="utf-8"?>
        <RunSettings>
            <Playwright>
              <LaunchOptions>
                <Args>['--user-agent=hello']</Args>
              </LaunchOptions>
            </Playwright>
        </RunSettings>
      `,
  }, 'dotnet test --settings=.runsettings');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
  expect(result.stdout).toContain("User-Agent: hello")
});

// See https://github.com/microsoft/playwright-dotnet/issues/3425
test('should hand out a copy of the launch options from runsettings', async ({ runTest }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Linq;
      using NUnit.Framework;
      using Microsoft.Playwright.NUnit;
      using Microsoft.Playwright.TestAdapter;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public void Test()
          {
              var first = PlaywrightSettingsProvider.LaunchOptions;
              first.Args = first.Args.Append("--added-by-a-test");
              first.Channel = "changed-by-a-test";
              var second = PlaywrightSettingsProvider.LaunchOptions;
              Console.WriteLine("Args: " + string.Join(" ", second.Args) + ";");
              Console.WriteLine("Channel: " + (second.Channel ?? "not set") + ";");
          }
      }`,
      '.runsettings': `
        <?xml version="1.0" encoding="utf-8"?>
        <RunSettings>
            <Playwright>
              <LaunchOptions>
                <Args>['--user-agent=hello']</Args>
              </LaunchOptions>
            </Playwright>
        </RunSettings>
      `,
  }, 'dotnet test --settings=.runsettings');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
  expect(result.stdout).toContain("Args: --user-agent=hello;")
  expect(result.stdout).toContain("Channel: not set;")
});

test('should be able to override context options', async ({ runTest, server }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Collections.Generic;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
        [Test]
        public async Task Test()
        {
            await Page.GotoAsync("about:blank");

            Assert.False(await Page.EvaluateAsync<bool>("() => matchMedia('(prefers-color-scheme: light)').matches"));
            Assert.True(await Page.EvaluateAsync<bool>("() => matchMedia('(prefers-color-scheme: dark)').matches"));

            Assert.AreEqual(1920, await Page.EvaluateAsync<int>("() => window.innerWidth"));
            Assert.AreEqual(1080, await Page.EvaluateAsync<int>("() => window.innerHeight"));

            Assert.AreEqual("Foobar", await Page.EvaluateAsync<string>("() => navigator.userAgent"));

            var response = await Page.GotoAsync("${server.EMPTY_PAGE}");
            Assert.AreEqual(await response.Request.HeaderValueAsync("Kekstar"), "KekStarValue");
        }

        public override BrowserNewContextOptions ContextOptions()
        {
            return new BrowserNewContextOptions()
            {
                ColorScheme = ColorScheme.Dark,
                UserAgent = "Foobar",
                ViewportSize = new()
                {
                    Width = 1920,
                    Height = 1080
                },
                ExtraHTTPHeaders = new Dictionary<string, string> {
                    { "Kekstar", "KekStarValue" }
                }
            };
        }
      }`}, 'dotnet test');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
});

test('should be able to override launch options', async ({ runTest }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }
      }`,
    '.runsettings': `
    <?xml version="1.0" encoding="utf-8"?>
    <RunSettings>
      <Playwright>
        <LaunchOptions>
          <Headless>false</Headless>
        </LaunchOptions>
      </Playwright>
    </RunSettings>
    `,
  }, 'dotnet test --settings=.runsettings');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
  expect(result.stdout).not.toContain("Headless");
});

test.describe('Expect() timeout', () => {
  test('should have 5 seconds by default', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.Collections.Generic;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              await Page.SetContentAsync("<button>Click me</button>");
              await Expect(Page.Locator("button")).ToHaveTextAsync("noooo-wrong-text");
          }
      }`,
    }, 'dotnet test');
    expect(result.passed).toBe(0);
    expect(result.failed).toBe(1);
    expect(result.total).toBe(1);
    expect(result.rawStdout).toContain("Expect \"ToHaveTextAsync\" Locator(\"button\") with timeout 5000ms")
  });

  test('should be able to override it via each Expect() call', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': `
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Microsoft.Playwright;
        using Microsoft.Playwright.NUnit;
        using NUnit.Framework;

        namespace Playwright.TestingHarnessTest.NUnit;

        public class <class-name> : PageTest
        {
            [Test]
            public async Task Test()
            {
                await Page.GotoAsync("about:blank");
                await Page.SetContentAsync("<button>Click me</button>");
                await Expect(Page.Locator("button")).ToHaveTextAsync("noooo-wrong-text", new() { Timeout = 100 });
            }
        }`,
    }, 'dotnet test');
    expect(result.passed).toBe(0);
    expect(result.failed).toBe(1);
    expect(result.total).toBe(1);
    expect(result.rawStdout).toContain("Expect \"ToHaveTextAsync\" Locator(\"button\") with timeout 100ms")
  });
  test('should be able to override it via the global config', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.Collections.Generic;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              await Page.SetContentAsync("<button>Click me</button>");
              await Expect(Page.Locator("button")).ToHaveTextAsync("noooo-wrong-text");
          }
      }`,
      '.runsettings': `
      <?xml version="1.0" encoding="utf-8"?>
      <RunSettings>
        <Playwright>
          <ExpectTimeout>123</ExpectTimeout>
        </Playwright>
      </RunSettings>
      `,
    }, 'dotnet test --settings=.runsettings');
    expect(result.passed).toBe(0);
    expect(result.failed).toBe(1);
    expect(result.total).toBe(1);
    expect(result.rawStdout).toContain("Expect \"ToHaveTextAsync\" Locator(\"button\") with timeout 123ms")
  });
});

test.describe('ActionTimeout and NavigationTimeout', () => {
  // See https://github.com/microsoft/playwright-dotnet/issues/2444
  test('should be able to set them via runsettings', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.Collections.Generic;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.SetContentAsync("<div>No button here</div>");
              try
              {
                  await Page.ClickAsync("button");
                  throw new Exception("Click did not time out");
              }
              catch (TimeoutException e) when (e.Message.Contains("Timeout 123ms exceeded"))
              {
              }
              await Page.RouteAsync("**/hang", route => { });
              try
              {
                  await Page.GotoAsync("http://localhost/hang");
                  throw new Exception("Navigation did not time out");
              }
              catch (TimeoutException e) when (e.Message.Contains("Timeout 456ms exceeded"))
              {
              }
          }
      }`,
      '.runsettings': `
      <?xml version="1.0" encoding="utf-8"?>
      <RunSettings>
        <Playwright>
          <ActionTimeout>123</ActionTimeout>
          <NavigationTimeout>456</NavigationTimeout>
        </Playwright>
      </RunSettings>
      `,
    }, 'dotnet test --settings=.runsettings');
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
  });

  test('should not apply ActionTimeout to navigations', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.Collections.Generic;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.RouteAsync("**/slow", async route =>
              {
                  await Task.Delay(1500);
                  await route.FulfillAsync(new() { ContentType = "text/html", Body = "<div>Slow page</div>" });
              });
              await Page.GotoAsync("http://localhost/slow");
              try
              {
                  await Page.ClickAsync("button");
                  throw new Exception("Click did not time out");
              }
              catch (TimeoutException e) when (e.Message.Contains("Timeout 500ms exceeded"))
              {
              }
          }
      }`,
      '.runsettings': `
      <?xml version="1.0" encoding="utf-8"?>
      <RunSettings>
        <Playwright>
          <ActionTimeout>500</ActionTimeout>
        </Playwright>
      </RunSettings>
      `,
    }, 'dotnet test --settings=.runsettings');
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
  });
});

test.describe('TestIdAttribute', () => {
  test('should be able to configure TestIdAttribute via runsettings', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.SetContentAsync("<div data-my-custom-testid=\\"Hello\\">Hello world</div>");
              await Expect(Page.GetByTestId("Hello")).ToHaveTextAsync("Hello world");
          }
      }`,
      '.runsettings': `
      <?xml version="1.0" encoding="utf-8"?>
      <RunSettings>
        <Playwright>
          <TestIdAttribute>data-my-custom-testid</TestIdAttribute>
        </Playwright>
      </RunSettings>
      `,
    }, 'dotnet test --settings=.runsettings');
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
  });
});

test.describe('ConnectOptions', () => {
  const ExampleTestWithConnectOptions = `
    using System;
    using System.Threading.Tasks;
    using Microsoft.Playwright;
    using Microsoft.Playwright.NUnit;
    using NUnit.Framework;

    namespace Playwright.TestingHarnessTest.NUnit;

    public class <class-name> : PageTest
    {
        [Test]
        public async Task Test()
        {
            await Page.GotoAsync("about:blank");
        }

        public override async Task<(string, BrowserTypeConnectOptions)?> ConnectOptionsAsync()
        {
            return ("http://127.0.0.1:1234", null);
        }
  }`;

  test('should fail when the server is not reachable', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': ExampleTestWithConnectOptions,
    }, 'dotnet test');
    expect(result.passed).toBe(0);
    expect(result.failed).toBe(1);
    expect(result.total).toBe(1);
    expect(result.rawStdout).toContain('connect ECONNREFUSED 127.0.0.1:1234')
  });

  test('should pass when the server is reachable', async ({ runTest, launchServer }) => {
    await launchServer({ port: 1234 });
    const result = await runTest({
      'ExampleTests.cs': ExampleTestWithConnectOptions,
    }, 'dotnet test');
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
  });

  // See https://github.com/microsoft/playwright-dotnet/issues/2475
  test('should close the browser when the test run ends', async ({ runTest, launchServer }, testInfo) => {
    await launchServer({ port: 1234 });
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.IO;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              var marker = Path.Combine(Environment.GetEnvironmentVariable("PWTEST_TEST_DIR"), "browser-closed.txt");
              Browser.Disconnected += (_, _) => File.WriteAllText(marker, "closed");
              await Page.GotoAsync("about:blank");
          }

          public override async Task<(string, BrowserTypeConnectOptions)?> ConnectOptionsAsync()
          {
              return ("http://127.0.0.1:1234", null);
          }
      }`,
    }, 'dotnet test', {
      // VSTest kills the test host 100ms after the run, which is not always enough on a slow machine.
      VSTEST_TESTHOST_SHUTDOWN_TIMEOUT: '10000',
    });
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
    expect(fs.existsSync(testInfo.outputPath('browser-closed.txt'))).toBe(true);
  });

  // See https://github.com/microsoft/playwright-dotnet/issues/3424
  test('should send the launch options of the test class to the server', async ({ runTest, runServer }) => {
    await runServer({ port: 1234 });
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }

          public override async Task<(string, BrowserTypeConnectOptions)?> ConnectOptionsAsync()
          {
              return ("ws://127.0.0.1:1234", null);
          }

          public override Task<BrowserTypeLaunchOptions?> LaunchOptionsAsync()
          {
              return Task.FromResult<BrowserTypeLaunchOptions?>(new BrowserTypeLaunchOptions
              {
                  Args = new[] { "--user-agent=hello" },
              });
          }
      }`,
    }, 'dotnet test');
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
    expect(result.stdout).toContain("User-Agent: hello");
  });

  // See https://github.com/microsoft/playwright-dotnet/issues/3424
  test('should keep the launch options header that the test class sets itself', async ({ runTest, runServer }) => {
    await runServer({ port: 1234 });
    const result = await runTest({
      'ExampleTests.cs': `
      using System;
      using System.Collections.Generic;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
          }

          public override async Task<(string, BrowserTypeConnectOptions)?> ConnectOptionsAsync()
          {
              return ("ws://127.0.0.1:1234", new BrowserTypeConnectOptions
              {
                  Headers = new Dictionary<string, string>
                  {
                      ["x-playwright-launch-options"] = "{\\"args\\":[\\"--user-agent=from-the-header\\"]}",
                  },
              });
          }
      }`,
    }, 'dotnet test');
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
    expect(result.stdout).toContain("User-Agent: from-the-header");
  });
});

test.describe('LaunchOptions', () => {
  test('should be able to override launch options via LaunchOptionsAsync', async ({ runTest }) => {
    const result = await runTest({
      'ExampleTests.cs': `
        using System;
        using System.Threading.Tasks;
        using Microsoft.Playwright;
        using Microsoft.Playwright.NUnit;
        using NUnit.Framework;

        namespace Playwright.TestingHarnessTest.NUnit;

        public class <class-name> : PageTest
        {
            [Test]
            public async Task Test()
            {
                await Page.GotoAsync("about:blank");
                Console.WriteLine("User-Agent: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
            }

            public override Task<BrowserTypeLaunchOptions?> LaunchOptionsAsync()
            {
                return Task.FromResult<BrowserTypeLaunchOptions?>(new BrowserTypeLaunchOptions
                {
                    Args = new[] { "--user-agent=hello" },
                });
            }
        }`,
    }, 'dotnet test');
    expect(result.passed).toBe(1);
    expect(result.failed).toBe(0);
    expect(result.total).toBe(1);
    expect(result.stdout).toContain("User-Agent: hello");
  });

  // See https://github.com/microsoft/playwright-dotnet/issues/3423
  test.describe('classes with different launch options', () => {
    const files = {
      'ExampleTests.cs': `
      using System;
      using System.Collections.Generic;
      using System.Linq;
      using System.Threading.Tasks;
      using Microsoft.Playwright;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public static class <class-name>Browsers
      {
          private static readonly HashSet<IBrowser> _browsers = new();

          public static int CountOpen(IBrowser browser)
          {
              lock (_browsers)
              {
                  _browsers.Add(browser);
                  return _browsers.Count(b => b.IsConnected);
              }
          }
      }

      public class <class-name>A : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("User-Agent of A: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
              Console.WriteLine("Open browsers: " + <class-name>Browsers.CountOpen(Browser));
          }
      }

      public class <class-name>B : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("User-Agent of B: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
              Console.WriteLine("Open browsers: " + <class-name>Browsers.CountOpen(Browser));
          }

          public override Task<BrowserTypeLaunchOptions?> LaunchOptionsAsync()
          {
              return Task.FromResult<BrowserTypeLaunchOptions?>(new BrowserTypeLaunchOptions
              {
                  Args = new[] { "--user-agent=hello" },
              });
          }
      }

      public class <class-name>C : PageTest
      {
          [Test]
          public async Task Test()
          {
              await Page.GotoAsync("about:blank");
              Console.WriteLine("User-Agent of C: " + await Page.EvaluateAsync<string>("() => navigator.userAgent"));
              Console.WriteLine("Open browsers: " + <class-name>Browsers.CountOpen(Browser));
          }

          public override Task<BrowserTypeLaunchOptions?> LaunchOptionsAsync()
          {
              return Task.FromResult<BrowserTypeLaunchOptions?>(new BrowserTypeLaunchOptions
              {
                  Args = new[] { "--user-agent=world" },
              });
          }
      }`,
    };
    const openBrowsers = (stdout: string) => [...stdout.matchAll(/Open browsers: (\d+)/g)].map(match => +match[1]).sort();

    test('should give each class a browser with its launch options and keep 1 browser per worker', async ({ runTest }) => {
      const result = await runTest(files, 'dotnet test');
      expect(result.passed).toBe(3);
      expect(result.failed).toBe(0);
      expect(result.total).toBe(3);
      expect(result.stdout).toContain("User-Agent of A: Mozilla");
      expect(result.stdout).toContain("User-Agent of B: hello");
      expect(result.stdout).toContain("User-Agent of C: world");
      expect(openBrowsers(result.stdout)).toEqual([1, 1, 1]);
    });

    test('should be able to set the number of browsers per worker via runsettings', async ({ runTest }) => {
      const result = await runTest({
        ...files,
        '.runsettings': `
        <?xml version="1.0" encoding="utf-8"?>
        <RunSettings>
          <Playwright>
            <MaxBrowsersPerWorker>2</MaxBrowsersPerWorker>
          </Playwright>
        </RunSettings>
        `,
      }, 'dotnet test --settings=.runsettings');
      expect(result.passed).toBe(3);
      expect(result.failed).toBe(0);
      expect(result.total).toBe(3);
      expect(result.stdout).toContain("User-Agent of A: Mozilla");
      expect(result.stdout).toContain("User-Agent of B: hello");
      expect(result.stdout).toContain("User-Agent of C: world");
      expect(openBrowsers(result.stdout)).toEqual([1, 2, 2]);
    });
  });
});

test('should be able to parse ContextOptions from runsettings', async ({ runTest, server }) => {
  const result = await runTest({
    'ExampleTests.cs': `
      using System;
      using System.Threading.Tasks;
      using Microsoft.Playwright.NUnit;
      using NUnit.Framework;

      namespace Playwright.TestingHarnessTest.NUnit;

      public class <class-name> : PageTest
      {
          [Test]
          public async Task Test()
          {
              // BaseURL from the runsettings makes the relative path work.
              var response = await Page.GotoAsync("/empty.html");
              Assert.AreEqual("${server.EMPTY_PAGE}", Page.Url);
              Assert.AreEqual("KekStarValue", await response.Request.HeaderValueAsync("Kekstar"));

              Assert.True(await Page.EvaluateAsync<bool>("() => matchMedia('(prefers-color-scheme: dark)').matches"));
              Assert.AreEqual("de-DE", await Page.EvaluateAsync<string>("() => navigator.language"));
              Assert.AreEqual("Foobar", await Page.EvaluateAsync<string>("() => navigator.userAgent"));
              Assert.AreEqual(1920, await Page.EvaluateAsync<int>("() => window.innerWidth"));
              Assert.AreEqual(1080, await Page.EvaluateAsync<int>("() => window.innerHeight"));
          }
      }`,
      '.runsettings': `
        <?xml version="1.0" encoding="utf-8"?>
        <RunSettings>
          <Playwright>
            <ContextOptions>
              <BaseURL>${server.EMPTY_PAGE.replace("/empty.html", "")}</BaseURL>
              <ColorScheme>dark</ColorScheme>
              <Locale>de-DE</Locale>
              <UserAgent>Foobar</UserAgent>
              <ViewportSize>
                <Width>1920</Width>
                <Height>1080</Height>
              </ViewportSize>
              <ExtraHTTPHeaders>{'Kekstar': 'KekStarValue'}</ExtraHTTPHeaders>
            </ContextOptions>
          </Playwright>
        </RunSettings>
      `,
  }, 'dotnet test --settings=.runsettings');
  expect(result.passed).toBe(1);
  expect(result.failed).toBe(0);
  expect(result.total).toBe(1);
});
