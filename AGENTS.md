# AGENTS.md

- Use 80% of the way to ASD-STE100 when talking to me and when generating docs.

.NET bindings for Playwright. The client in `src/Playwright/Impl/` talks to the Node.js driver
over a pipe.

Most of this repository is a line-by-line port of `microsoft/playwright`: the client ports the
JavaScript client, and the tests port the upstream tests. A change upstream is the same change
here, in the same file and in the same method. What .NET does in its own way is in `docs/`:

- [docs/porting.md](docs/porting.md): the layout and the names of the port, and where a
  faithful copy of the TypeScript goes wrong in .NET. Read it before you change
  `src/Playwright/Impl/`.
- [docs/threading.md](docs/threading.md): the dispatcher thread that runs the library code.
- [docs/tests.md](docs/tests.md): how an upstream test is ported. Read it before you add or
  change a test.

## Upstream

Everything comes from `microsoft/playwright` at the commit in the `DRIVER_VERSION` file: the
driver, the generated API, the generated protocol channels, and the code and the tests that we
port. `.upstream/` is a full clone of it (gitignored). Read upstream code there. Do not edit,
commit or switch branches in it. The `NODE_VERSION` file has the exact version of the Node.js
that the driver bundles.

```sh
./build.sh --build-driver   # clone .upstream/, or move it to DRIVER_VERSION, and build the driver
./build.sh --changes        # the upstream commits since DRIVER_VERSION at HEAD
```

The client talks to the Node.js driver that is built from `.upstream/`. When the same calls
fail in a Node.js test upstream too, the cause is upstream, and the fix lands in
`microsoft/playwright`: do not work around it in `src/Playwright/Impl/`. When Node.js passes,
the bug is in the .NET client: compare the method with the same method of the JavaScript
client. Write and run an upstream test in another checkout of `microsoft/playwright`, not in
`.upstream/`.

## Build and test

You need the .NET SDK 8 and 10, git, tar, and Node.js with npm.

```sh
./build.sh --build-driver      # once, and again when DRIVER_VERSION or NODE_VERSION changes, for example after a pull
dotnet build ./src             # every project; src/Playwright treats analyzer warnings as errors
pwsh src/Playwright/bin/Debug/netstandard2.0/playwright.ps1 install --with-deps chromium
BROWSER=chromium dotnet test ./src/Playwright.Tests/Playwright.Tests.csproj -c Debug -f net8.0 \
  --logger:"console;verbosity=detailed" > /tmp/test-results.txt 2>&1
grep "^  Failed" /tmp/test-results.txt   # the failures
tail -5 /tmp/test-results.txt            # the summary
dotnet format ./src/                     # the code style job of CI checks it; run it before you commit
```

- The whole suite takes minutes: save the output to a file and read it from there.
  `.github/workflows/tests.yml` has the sequence of CI.
- `--filter "FullyQualifiedName~Microsoft.Playwright.Tests.Page.PageRouteTests"` runs one
  class, and `--filter "TestCategory=RO-001"` runs one ported test by its identifier.
  `BROWSER` is `chromium`, `firefox` or `webkit`; `HEADED=1` runs headed. Section 8 of
  [docs/tests.md](docs/tests.md) has the other filters and variables.
- The timeout of a test is 30 s, as upstream; `Info.Slow()` triples it. When `CI` is set, a
  failed test runs up to 3 times: use `env -u CI` to see one run.
- `dotnet test` builds what it needs. `dotnet build ./src` builds every project, also the
  ones that the tests do not reference: run it before you commit.
- The NUnit, MSTest and xUnit packages next to `src/Playwright.NUnit/` have tests of their
  own in `src/Playwright.TestingHarnessTest/`, a Node.js suite that writes a small .NET test
  project per test: `npm ci` there once, then `npx playwright test tests/nunit.spec.ts`.
- The Node.js binaries ship in the packages of `src/Playwright.Node/`, one per platform, with
  the version in `NODE_VERSION`. `Microsoft.Playwright` depends on all of them through
  `Microsoft.Playwright.Node`, and the README there says how a project skips some.
  `tests/nodePackages.spec.ts` of `src/Playwright.TestingHarnessTest/` installs the packages
  and checks that.

## The port

`src/Playwright/Impl/` is a line-by-line port of the JavaScript client,
`packages/playwright-core/src/client/*.ts`. `Impl/Isomorphic/`, `Impl/Utils/`,
`Impl/Protocol/` and `Impl/Matchers/` port the parts of `packages/isomorphic`,
`packages/utils`, `packages/protocol` and `packages/playwright/src/matchers` that the client
uses. The rules are in [docs/porting.md](docs/porting.md).

- One file per upstream file, with the types and the members in the upstream order:
  `client/page.ts` is `Impl/Page.cs`. A change to `page.ts` is a change to `Page.cs`, in the
  same method, also when it changes no API.
- A difference from the upstream text that the rules do not explain has a `// .NET:` comment
  that says why.
- `Impl/DotNet/` has the code that only .NET needs: the dispatcher, the transport, the
  driver process, the conversion of values.
- A new channel owner needs its class in `Impl/` and an entry in the table of factories in
  `Connection.cs`. Its channel and its initializer are generated.
- A call goes through the generated channel, with every param written out:
  `await _channel.ClickAsync(new() { Selector = selector, ... }, timeout)`. Nothing spreads,
  and a param that the port forgets is not sent.
- The library code runs on one dispatcher thread per connection, as the JavaScript client
  runs on its event loop. A public async method is one channel call, or its whole body is in
  `WrapApiCallAsync` or `RunOnDispatcherAsync`. Read
  [docs/threading.md](docs/threading.md) before you change code in `Impl/`.
- The public API is frozen, and it uses the types of .NET (`IAsyncDisposable`), not types of
  Playwright. A port changes what is `internal`.

## The API comes from the upstream docs

`./build.sh --generate` generates these files from `.upstream/`, and they are committed. CI
fails when they differ. Never edit them by hand.

- `src/Playwright/API/Generated/`, the public interfaces and option classes, from
  `docs/src/api`, by `utils/generateDotnetApi.js`;
- `src/Playwright/Impl/Protocol/Generated/`, the channels and their validators, from
  `packages/protocol/spec`, by `utils/generate_dotnet_channels.js`.

After a change of the docs or of the protocol, the errors of `dotnet build ./src` show what
`Impl/` is missing.

- `* langs:` in the docs alone decides if a member is for .NET. No `langs` means every
  language. Do not judge by the name of an API.
- A change to the docs lands in `microsoft/playwright` first, and a roll brings it here.
  `PW_SRC_DIR=<another checkout> ./build.sh --generate` tries it before that.
- `src/Playwright/API/Supplements/` has the hand-written members that only .NET has. The rest
  of `src/Playwright/API/` is hand-written too: the entry points, the exceptions, `Types/`.
- Section 7 of [docs/porting.md](docs/porting.md) has the generator of the API and the shape
  of the API, and section 3 has the generated channels.

## Tests

`src/Playwright.Tests/Page/` and `Library/` port upstream's `tests/page/` and
`tests/library/` test for test, with the harness in `Fixtures/`, the port of `tests/config/`.
[docs/tests.md](docs/tests.md) has the rules. `UpstreamRegistryTests` checks that each test
of the upstream registry, `.upstream/tests/registry.md`, is ported, or listed in
`src/Playwright.Tests/upstream_not_ported.txt` with the reason. The assets and the snapshots
are read from `.upstream/tests/`.

- Port with zero deviations. Never change a port to make it pass: fix the client, the driver
  or the environment. The only allowed mark is `[LocalFixme("dotnet: ...")]`, for a known bug
  of the client.
- Tests that are not ports go in `src/Playwright.Tests/DotNet/`, with `[DotNetTest]` in place
  of `[UpstreamTest]`: a test of what only .NET has, and a regression test for a bug that only
  the port has, in the file that owns the feature. Do not write them in `Page/` or `Library/`.
  Section 15 of [docs/porting.md](docs/porting.md) has their rules, and says which difference
  from upstream needs such a test.
- Run the test classes that a change touches, with `--filter`, in the three browsers. The
  whole suite is for the point where a change is ready for a PR.

## Rolls

Use the `playwright-roll` skill. On CI, `.github/workflows/agent-roll.yml` runs it and opens
the PR, on Mon, Wed and Fri at night unless a roll PR is open. To roll at another time, start
the workflow by hand. Its `branch` input is the branch to roll, in both repositories: `main`
rolls to the tip of upstream `main`, and `release-1.xx` rolls to the tip of upstream
`release-1.xx`. The PR goes to that branch. The `ref` input rolls to another upstream branch,
tag or commit.

## Releases

The `playwright-dotnet-release` skill prepares a release after the roll PR has merged: it
marks the version, cuts the release branch, adds the .NET changes to the release notes and
drafts the GitHub release. Only a maintainer publishes it.

## Commits and PRs

- Never push without "push", "upload", "create PR" or "ship it" in my message, also not to an
  open PR. Commit locally and tell me.
- Never post comments or reviews on GitHub as me. Write the text and wait for my OK.
- Before a commit, run `dotnet format ./src/` and `dotnet build ./src`.
- Commit message: `label(scope): description`, with `fix`, `feat`, `chore`, `docs`, `test` or
  `devops`. No Co-Authored-By, no "Generated with".
- Branch for an issue: `fix-<number>`. PR description: a few bullets, no test plan,
  `Fixes https://github.com/microsoft/playwright-dotnet/issues/<number>`.
