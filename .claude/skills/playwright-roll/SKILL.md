---
name: playwright-roll
description: Roll Playwright .NET to a new microsoft/playwright commit. Pins the commit, builds the driver and generates the API from it, and ports the upstream diff of the client and the tests.
---

# Rolling Playwright

Read [AGENTS.md](../../../AGENTS.md) first. A roll moves `DRIVER_VERSION` to a new upstream
commit and copies the upstream diff of the client and of the tests into their ports, file by
file and hunk by hunk.

## 1. Pin

```sh
./build.sh --roll main      # or a branch, a tag, a commit
old=$(git show HEAD:DRIVER_VERSION)
new=$(git -C .upstream rev-parse HEAD)
```

It sets `DRIVER_VERSION`, builds the driver and generates the API and the protocol channels.
It also sets `NODE_VERSION` to the latest Node.js release of the same major version, and
`NODE_SHA256` to the checksums of its downloads: for a new major version, edit `NODE_VERSION`
by hand and run `./build.sh --roll-node`.
`dotnet build ./src` can fail now, until step 2 ports what the generated code needs.

## 2. Port

```sh
git -C .upstream diff --stat "$old" "$new" -- \
  packages/playwright-core/src/client packages/isomorphic packages/utils packages/protocol/src \
  packages/playwright/src/matchers utils/generate_channels.js \
  tests/page tests/library tests/config
```

For each file in the list, read `git -C .upstream diff "$old" "$new" -- <file>` and make the
same change in its port:

- client code: by [docs/porting.md](../../../docs/porting.md). Section 1 maps a file to its
  port, and section 13 lists what has no port;
- `utils/generate_channels.js`: into `utils/generate_dotnet_channels.js`, then
  `./build.sh --generate`;
- tests and `tests/config`: by [docs/tests.md](../../../docs/tests.md). Add, change and remove
  the same tests as upstream.

Changes in the server, in the docs, in the protocol spec and in the test assets need nothing:
they come with the new driver, with the generated files and with `.upstream/`.

## 3. Check

```sh
dotnet build ./src
pwsh src/Playwright/bin/Debug/netstandard2.0/playwright.ps1 install chromium firefox webkit
BROWSER=chromium dotnet test ./src/Playwright.Tests/Playwright.Tests.csproj -c Debug -f net8.0 \
  --logger:"console;verbosity=detailed" > /tmp/test-results.txt 2>&1
dotnet format ./src/        # last: the roll is done when it changes nothing
```

Run the changed test classes in Firefox and WebKit too. `UpstreamRegistryTests` fails while
a test of the new registry is not ported. A failure in a file that the roll did not change may
be a flake, or older than the roll. Find out which, and say so in the PR.

Title the PR `chore(driver): roll to <version> (<first 9 characters of $new>)`, with the
version from `.upstream/packages/playwright-core/package.json`. In the description, list what
you ported and what is left, and put the output of `./build.sh --changes` in a `<details>`
block.

## When it breaks

- `.upstream/ is not at <commit>`: run `./build.sh --build-driver`.
- `_channel.FooAsync(...)` does not compile, or a result fails validation: the protocol
  changed. See `git -C .upstream diff "$old" "$new" -- packages/protocol/spec`, and port the
  hunk of the client that follows it.
- `No .NET type for the property ...` from the generator: section 7 of docs/porting.md.
