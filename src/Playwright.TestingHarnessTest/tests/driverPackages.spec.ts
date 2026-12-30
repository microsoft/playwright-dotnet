import fs from 'fs';
import os from 'os';
import path from 'path';
import childProcess from 'child_process';
import { test as base, expect } from '@playwright/test';

const srcDir = path.join(__dirname, '..', '..');
const playwrightVersion = /<AssemblyVersion>(.*)<\/AssemblyVersion>/.exec(fs.readFileSync(path.join(srcDir, 'Common', 'Version.props'), 'utf8'))![1];

// The packages, and the folders of their binaries in .playwright/node/.
const nodeFolders = {
  'linux-arm64': 'linux-arm64',
  'linux-x64': 'linux-x64',
  'osx-arm64': 'darwin-arm64',
  'osx-x64': 'darwin-x64',
  'win-x64': 'win32_x64',
};
const allPlatforms = Object.keys(nodeFolders);
const currentPlatform = process.platform === 'win32' ? 'win-x64' : `${process.platform === 'darwin' ? 'osx' : 'linux'}-${process.arch}`;
const otherPlatform = currentPlatform === 'linux-x64' ? 'osx-arm64' : 'linux-x64';

// The snippets that the README of the packages gives to the users for Directory.Build.props.
const [keepCurrentPlatform, keepWindowsOnArm, pruneAll] = [...fs.readFileSync(path.join(srcDir, 'Playwright.Driver', 'README.md'), 'utf8').matchAll(/```xml\n(.*?)```/gs)].map(match => match[1]);

type RunResult = { exitCode: number | null, output: string };

function run(command: string, args: string[], options: { cwd: string, env?: NodeJS.ProcessEnv }): RunResult {
  const result = childProcess.spawnSync(command, args, {
    cwd: options.cwd,
    env: { ...process.env, NODE_OPTIONS: undefined, PLAYWRIGHT_NODEJS_PATH: undefined, ...options.env },
    encoding: 'utf8',
    maxBuffer: 100 * 1024 * 1024,
  });
  if (result.error)
    throw result.error;
  return { exitCode: result.status, output: result.stdout + result.stderr };
}

function runOrThrow(...args: Parameters<typeof run>) {
  const { exitCode, output } = run(...args);
  if (exitCode !== 0)
    throw new Error(`${args[0]} ${args[1].join(' ')} failed with exit code ${exitCode}\n${output}`);
  return output;
}

class Project {
  constructor(readonly dir: string, private _env: NodeJS.ProcessEnv) {
  }

  async write(files: Record<string, string>) {
    for (const [name, content] of Object.entries(files)) {
      await fs.promises.mkdir(path.dirname(path.join(this.dir, name)), { recursive: true });
      await fs.promises.writeFile(path.join(this.dir, name), content);
    }
  }

  get packagesDir() {
    return this._env.NUGET_PACKAGES!;
  }

  dotnet(...args: string[]) {
    return runOrThrow('dotnet', args, { cwd: this.dir, env: this._env });
  }

  // Starts the driver in F# Interactive, which loads the assemblies from the folders of the packages, without a build.
  async startInteractive(reference: string, env?: NodeJS.ProcessEnv) {
    await this.write({
      'script.fsx': `
${reference}
let playwright = Microsoft.Playwright.Playwright.CreateAsync().GetAwaiter().GetResult()
printfn "Started %s from %s" playwright.Chromium.Name (typeof<Microsoft.Playwright.IPlaywright>.Assembly.Location)
playwright.Dispose()`,
    });
    return run('dotnet', ['fsi', 'script.fsx'], { cwd: this.dir, env: { ...this._env, ...env } });
  }

  // Starts the driver, which needs Node.js but no browser.
  start(env?: NodeJS.ProcessEnv, outputDir = 'out') {
    return run('dotnet', [path.join(this.dir, outputDir, 'app.dll')], { cwd: this.dir, env: { ...this._env, ...env } });
  }

  // The platforms of the Node.js packages that the restore has downloaded.
  installed() {
    const prefix = 'microsoft.playwright.driver.';
    return fs.readdirSync(this.packagesDir).filter(name => name.startsWith(prefix)).map(name => {
      expect(fs.readdirSync(path.join(this.packagesDir, name))).toEqual([playwrightVersion]);
      return name.substring(prefix.length);
    }).sort();
  }

  // The platforms of the Node.js binaries in the output directory.
  copied(outputDir = 'out') {
    const nodeDir = path.join(this.dir, outputDir, '.playwright', 'node');
    return allPlatforms.filter(platform => fs.existsSync(path.join(nodeDir, nodeFolders[platform], platform === 'win-x64' ? 'node.exe' : 'node')));
  }
}

const test = base.extend<{ project: Project }, { workerDir: string }>({
  // Has the packages of this checkout in "feed", and the NuGet cache of the tests in "packages".
  workerDir: [async ({}, use) => {
    const workerDir = await fs.promises.mkdtemp(path.join(os.tmpdir(), 'playwright-driver-packages-'));
    const feed = path.join(workerDir, 'feed');
    const driverProjects = allPlatforms.map(platform => path.join('Playwright.Driver', `Playwright.Driver.${platform}.csproj`));
    for (const name of [...driverProjects, 'Playwright', 'Playwright.TestAdapter', 'Playwright.NUnit'])
      runOrThrow('dotnet', ['pack', path.join(srcDir, name), '-o', feed], { cwd: srcDir });

    // The packages of Playwright come only from the feed: nuget.org can have the same versions.
    const sources = runOrThrow('dotnet', ['nuget', 'list', 'source', '--format', 'short'], { cwd: srcDir })
        .split('\n').filter(line => line.startsWith('E ')).map(line => line.substring(2).trim());
    await fs.promises.writeFile(path.join(workerDir, 'nuget.config'), `
      <configuration>
        <packageSources>
          <clear />
          <add key="feed" value="${feed}" />
          ${sources.map((source, index) => `<add key="source${index}" value="${source}" />`).join('\n')}
        </packageSources>
        <packageSourceMapping>
          <clear />
          <packageSource key="feed"><package pattern="Microsoft.Playwright" /><package pattern="Microsoft.Playwright.*" /></packageSource>
          ${sources.map((_, index) => `<packageSource key="source${index}"><package pattern="*" /></packageSource>`).join('\n')}
        </packageSourceMapping>
      </configuration>`);
    await use(workerDir);
    await fs.promises.rm(workerDir, { recursive: true, force: true, maxRetries: 10 });
  }, { scope: 'worker', timeout: 10 * 60 * 1000 }],

  project: async ({ workerDir }, use) => {
    // The other packages stay in the cache from test to test.
    const packages = path.join(workerDir, 'packages');
    for (const name of fs.existsSync(packages) ? fs.readdirSync(packages) : []) {
      if (name.startsWith('microsoft.playwright'))
        await fs.promises.rm(path.join(packages, name), { recursive: true, maxRetries: 10 });
    }
    const dir = path.join(workerDir, 'project');
    // DOTNET_ROLL_FORWARD runs the net8.0 projects also when there is only a newer .NET.
    const project = new Project(dir, { NUGET_PACKAGES: packages, DOTNET_ROLL_FORWARD: 'Major' });
    await project.write({
      'app.csproj': csproj({ packages: ['Microsoft.Playwright'] }),
      'Program.cs': `
        using var playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        System.Console.WriteLine("Started " + playwright.Chromium.Name);`,
    });
    await use(project);
    await fs.promises.rm(dir, { recursive: true, force: true, maxRetries: 10 });
  },
});

function csproj(options: { packages?: string[], projects?: string[], targetFramework?: string, outputType?: string }) {
  return `
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <OutputType>${options.outputType ?? 'Exe'}</OutputType>
        <TargetFramework>${options.targetFramework ?? 'net10.0'}</TargetFramework>
      </PropertyGroup>
      <ItemGroup>
        ${(options.packages ?? []).map(name => `<PackageReference Include="${name}" Version="${playwrightVersion}" />`).join('\n')}
        ${(options.projects ?? []).map(name => `<ProjectReference Include="${name}" />`).join('\n')}
      </ItemGroup>
    </Project>`;
}

test('should install the packages of all platforms by default', async ({ project }) => {
  project.dotnet('build', '-o', 'out');
  expect(project.installed()).toEqual(allPlatforms);
  expect(project.copied()).toEqual([currentPlatform]);
  expect(project.start()).toEqual({ exitCode: 0, output: expect.stringContaining('Started chromium') });
});

for (const targetFramework of ['net8.0', 'net10.0']) {
  test(`should install only the package of the current platform with ${targetFramework}`, async ({ project }) => {
    await project.write({
      'app.csproj': csproj({ packages: ['Microsoft.Playwright'], targetFramework }),
      'Directory.Build.props': keepCurrentPlatform,
    });
    project.dotnet('build', '-o', 'out');
    expect(project.installed()).toEqual([currentPlatform]);
    expect(project.copied()).toEqual([currentPlatform]);
    expect(project.start()).toEqual({ exitCode: 0, output: expect.stringContaining('Started chromium') });
  });
}

test('should install the win-x64 package on Windows on Arm', async ({ project }) => {
  const restore = ['restore', '-p:NETCoreSdkPortableRuntimeIdentifier=win-arm64'];
  await project.write({ 'Directory.Build.props': keepCurrentPlatform });
  project.dotnet(...restore);
  expect(project.installed()).toEqual([]);

  await project.write({ 'Directory.Build.props': keepCurrentPlatform.replace('</ItemGroup>', `${keepWindowsOnArm}</ItemGroup>`) });
  project.dotnet(...restore);
  expect(project.installed()).toEqual(['win-x64']);
});

test('should install no package and use PLAYWRIGHT_NODEJS_PATH', async ({ project }) => {
  await project.write({ 'Directory.Build.props': pruneAll });
  project.dotnet('build', '-o', 'out');
  expect(project.installed()).toEqual([]);
  expect(project.copied()).toEqual([]);
  expect(project.start({ PLAYWRIGHT_NODEJS_PATH: process.execPath })).toEqual({ exitCode: 0, output: expect.stringContaining('Started chromium') });

  const result = project.start();
  expect(result.exitCode).not.toBe(0);
  expect(result.output).toContain(`Install the NuGet package Microsoft.Playwright.Driver.${currentPlatform}, or set PLAYWRIGHT_NODEJS_PATH`);
});

test('should install the package of another platform', async ({ project }) => {
  await project.write({
    'Directory.Build.props': keepCurrentPlatform.replace('</ItemGroup>', `<PrunePackageReference Remove="Microsoft.Playwright.Driver.${otherPlatform}" /></ItemGroup>`),
  });
  project.dotnet('build', '-o', 'out');
  expect(project.installed()).toEqual([currentPlatform, otherPlatform].sort());
  expect(project.copied()).toEqual([currentPlatform]);

  project.dotnet('build', '-o', 'other', `-p:PlaywrightPlatform=${otherPlatform}`);
  expect(project.copied('other')).toEqual([otherPlatform]);

  project.dotnet('build', '-o', 'all', '-p:PlaywrightPlatform=all');
  expect(project.copied('all')).toEqual([currentPlatform, otherPlatform].sort());
});

test('should install only the package of the current platform with a test framework and a project reference', async ({ project }) => {
  await project.write({
    'Directory.Build.props': keepCurrentPlatform,
    'app.csproj': csproj({ projects: ['lib/lib.csproj'] }).replace('<OutputType>', '<EnableDefaultCompileItems>false</EnableDefaultCompileItems><OutputType>').replace('<ItemGroup>', '<ItemGroup><Compile Include="Program.cs" />'),
    'lib/lib.csproj': csproj({ packages: ['Microsoft.Playwright.NUnit'], outputType: 'Library' }),
  });
  project.dotnet('build', 'app.csproj', '-o', 'out');
  expect(project.installed()).toEqual([currentPlatform]);
  expect(project.copied()).toEqual([currentPlatform]);
});

test('should publish with the package of the current platform', async ({ project }) => {
  await project.write({ 'Directory.Build.props': keepCurrentPlatform });
  project.dotnet('publish', '-o', 'out');
  expect(project.installed()).toEqual([currentPlatform]);
  expect(project.copied()).toEqual([currentPlatform]);
  expect(project.start()).toEqual({ exitCode: 0, output: expect.stringContaining('Started chromium') });
});

test.describe('without a build', () => {
  const started = (dir: string) => ({ exitCode: 0, output: expect.stringContaining(`Started chromium from ${path.join(dir, 'lib', 'netstandard2.0')}`) });

  test.beforeEach(async ({ project }) => {
    project.dotnet('restore');
  });

  test('should find Node.js in the NuGet cache', async ({ project }) => {
    const packageDir = path.join(project.packagesDir, 'microsoft.playwright', playwrightVersion);
    expect(await project.startInteractive(`#r "nuget: Microsoft.Playwright, ${playwrightVersion}"`)).toEqual(started(packageDir));
  });

  test('should use PLAYWRIGHT_NODEJS_PATH', async ({ project }) => {
    const packageDir = path.join(project.packagesDir, 'microsoft.playwright', playwrightVersion);
    const reference = `#r "nuget: Microsoft.Playwright, ${playwrightVersion}"`;
    expect(await project.startInteractive(reference, { PLAYWRIGHT_NODEJS_PATH: process.execPath })).toEqual(started(packageDir));

    const missing = path.join(project.dir, 'missing');
    const result = await project.startInteractive(reference, { PLAYWRIGHT_NODEJS_PATH: missing });
    expect(result.exitCode).not.toBe(0);
    expect(result.output).toContain(`Node.js not found: ${missing}`);
  });

  // See https://github.com/microsoft/playwright-dotnet/issues/3534
  test('should find Node.js in the folder of nuget.exe', async ({ project }) => {
    // `nuget.exe install` makes one folder for each package, with the version in its name.
    const packageDir = path.join(project.dir, 'flat', `Microsoft.Playwright.${playwrightVersion}`);
    await fs.promises.cp(path.join(project.packagesDir, 'microsoft.playwright', playwrightVersion), packageDir, { recursive: true });
    await fs.promises.cp(
        path.join(project.packagesDir, `microsoft.playwright.driver.${currentPlatform}`, playwrightVersion),
        path.join(project.dir, 'flat', `Microsoft.Playwright.Driver.${currentPlatform}.${playwrightVersion}`), { recursive: true });
    const wrongNode = path.join(project.dir, `microsoft.playwright.driver.${currentPlatform}`, `Microsoft.Playwright.${playwrightVersion}`,
        '.playwright', 'node', nodeFolders[currentPlatform], process.platform === 'win32' ? 'node.exe' : 'node');
    await fs.promises.mkdir(path.dirname(wrongNode), { recursive: true });
    await fs.promises.writeFile(wrongNode, '');
    const result = await project.startInteractive(`
#r "nuget: Microsoft.Bcl.AsyncInterfaces, 6.0.0"
#r @"${path.join(packageDir, 'lib', 'netstandard2.0', 'Microsoft.Playwright.dll')}"`);
    expect(result).toEqual(started(packageDir));
  });
});
