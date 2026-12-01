# Playwright .NET

## Building

```bash
./build.sh --build-driver      # build the Playwright driver from .upstream/ (needs git, tar and Node.js/npm on PATH)
dotnet build ./src              # build the entire solution
```

`DriverVersion` in `src/Common/Version.props` is the `microsoft/playwright` commit that the driver, the generated API and the port come from. `.upstream/` (gitignored) is a clone of `microsoft/playwright` at that commit: `./build.sh --build-driver` clones it, checks out the commit and builds the driver from it. Run it again when `DriverVersion` changes, for example after a pull. Read upstream code in `.upstream/`; do not commit, branch or edit in it.

The .NET client talks to the Node.js driver that is built from that commit. When the same calls fail in a Node.js test upstream too, the cause is in the driver or a browser, and the fix lands in `microsoft/playwright`. When Node.js passes, the bug is in the port: compare the method in `src/Playwright/Impl/` with the same method in the JavaScript client, `packages/playwright-core/src/client/`, and fix it here. Before you port code from the JavaScript client, read [docs/porting.md](docs/porting.md): it has the layout and the naming rules of the port, and lists where a faithful copy of the TypeScript goes wrong in .NET (threading, tasks, events, the shape of the API, values, errors). Write and run upstream tests in a separate checkout of `microsoft/playwright` at `main`, `~/code/playwright`. Paths such as `~/code/playwright` in this file assume that you check the repos out in `~/code`.

## Running tests

Follow `.github/workflows/tests.yml` for the canonical sequence.

```bash
# Install browsers (pick one: chromium, firefox, webkit)
pwsh src/Playwright/bin/Debug/netstandard2.0/playwright.ps1 install --with-deps chromium

# Run tests
BROWSER=chromium dotnet test ./src/Playwright.Tests/Playwright.Tests.csproj -c Debug -f net8.0 --logger:"console;verbosity=detailed"
```

Tests take ~8 minutes. Always save output to a file and grep from there:

```bash
BROWSER=chromium dotnet test ./src/Playwright.Tests/Playwright.Tests.csproj \
  -c Debug -f net8.0 --logger:"console;verbosity=detailed" > /tmp/test-results.txt 2>&1
grep "^  Failed" /tmp/test-results.txt        # list failures
tail -5 /tmp/test-results.txt                  # summary
```

- `--filter Playwright.Tests.PageRouteTests` runs one class, and `--filter "FullyQualifiedName=Microsoft.Playwright.Tests.PageRouteTests.ShouldIntercept"` runs one test. `BROWSER` is `chromium`, `firefox` or `webkit`; `HEADED=1` runs headed.
- Each test has a timeout of 30 seconds; `[PlaywrightTest(TestConstants.SlowTestTimeout)]` gives 150. When `CI` is set, a failed test runs up to 3 times; use `env -u CI` to see one run.
- `dotnet test` rebuilds what it needs. Run `dotnet build ./src` before you commit: it builds every project, also the ones that the tests do not reference, and `src/Playwright` treats analyzer warnings as errors.
- The NUnit, MSTest and xUnit packages next to `src/Playwright.NUnit/` are tested from `src/Playwright.TestingHarnessTest/`, a Node suite that writes a small .NET test project per test: `npm ci` there once, then `npx playwright test tests/nunit.spec.ts`.

## Tests

There are three sets of tests in `src/Playwright.Tests/`, and they run together.

`Page/` and `Library/` are the line-by-line ports of upstream `tests/page` and `tests/library` at `DriverVersion`, with the harness in `Fixtures/`. The rules of these ports are in [src/Playwright.Tests/AGENTS.md](src/Playwright.Tests/AGENTS.md): read it before you add or change one. Do not write .NET-only tests there.

`DotNet/` has the tests on the same harness that are not ports, with `[DotNetTest]` in place of `[UpstreamTest]`: a test that only .NET has, or one that upstream has outside of `tests/page` and `tests/library`. Section 9 of that file has their rules. A new .NET-only test goes there, and so does a regression test for a bug that only the port has, in the file that owns the feature. When code that you port has to differ from upstream in a way that matters to a .NET caller, add a test for that difference there too: section 15 of [docs/porting.md](docs/porting.md) lists what counts. `ShouldTransferMessagesLargerThanTheReadBuffer` in `DotNet/PageEvaluateTests.cs` is a good model.

The rest of this section is about the older tests, in `src/Playwright.Tests/*.cs`, `Locator/` and `Assertions/`: NUnit tests, one class per upstream spec file: `PageRouteTests.cs` ports `tests/page/page-route.spec.ts`. Do not add tests there.

- `[PlaywrightTest("page-route.spec.ts", "should intercept")]` names the upstream spec file and test title that the test ports. Upstream titles carry an ID prefix, so grep for the title. `[PlaywrightTest]` without arguments marks a test that only the port has.
- The base classes are in `BaseTests/`. `PageTestEx` gives `Page`, `Context`, `Browser` and `BrowserName`; `ContextTestEx` and `BrowserTestEx` stop at `Context` and `Browser` and add `NewContext(options)`. All give `Server`, a `SimpleServer` (`TestServer/SimpleServer.cs`) that serves `assets/`, with `Server.Prefix`, `Server.EmptyPage`, `Server.SetRoute(path, context => ...)` on an ASP.NET Core `HttpContext`, `Server.SetRedirect(from, to)` and `Server.WaitForRequest(path)`. Drive the page with `Page.SetContentAsync(...)` or `Page.GotoAsync(Server.Prefix + "/...")`. Do not start a server or a browser of your own. Override `ContextOptions()` when the class needs other context options, as `TapTests.cs` does.

## Architecture

### Generated vs hand-written code
- Public API interfaces (e.g. `src/Playwright/API/Generated/IPage.cs`) are **generated** by `utils/generateDotnetApi.js` from the upstream API docs. Do not hand-edit these — update the generator instead, and commit what it generates with it.
- `./build.sh --generate` generates them again from `.upstream/`, and CI fails when the committed files differ. The generator reads the API docs with the upstream parser, `api_parser.js` and `documentation.js` in `.upstream/utils/doclint/`. A change to the docs lands upstream first, and a roll brings it here. To try it before that, `PW_SRC_DIR=~/code/playwright ./build.sh --generate` generates from another checkout.
- The generator uses `classNameMap` for type mappings (e.g. `Disposable` → `IAsyncDisposable`, `boolean` → `bool`). Add entries there when a Playwright type should map to a different .NET type.
- The generator skips generating interface files for types like `TimeoutException` and `IAsyncDisposable` that map to built-in .NET types.
- The generator adds what .NET needs and the docs do not have: the base interfaces (`dotnetBaseInterfaces`, and `IAsyncDisposable` for a class with `dispose`), and next to every generic `Task<T> XAsync<T>(...)` a twin without the type argument that returns `Task<JsonElement?>`. `PlaywrightAssertions` of the docs is the static partial class `Assertions`: the generator declares its `Expect` methods with their docs, and `API/Assertions.cs` implements them.
- A property that gets no .NET type fails the generator. One that is written by hand in `Supplements/` instead is listed in `handWrittenProperties`.
- The channels in `src/Playwright/Impl/Protocol/Generated/` are generated by `utils/generate_dotnet_channels.js` from the upstream protocol, `packages/protocol/spec/` in `.upstream/`. See "Protocol channels" below.
- Supplements (`src/Playwright/API/Supplements/`) are hand-written partial declarations that extend the generated interfaces and types with .NET-specific members. The rest of `src/Playwright/API/` is the hand-written public API that the docs do not have: the entry points `Playwright.cs` and `Assertions.cs`, the exceptions, and the types in `Types/`.
- Internal implementations live in `src/Playwright/Impl/` (namespace `Microsoft.Playwright.Impl`), the line-by-line port of the JavaScript client, `packages/playwright-core/src/client/`. These implement both the generated and supplement interfaces. [docs/porting.md](docs/porting.md) has the layout and the rules of the port.

### Protocol channels
`src/Playwright/Impl/Protocol/` is the port of the channels layer of the JavaScript client. `utils/generate_dotnet_channels.js` is the port of `utils/generate_channels.js` upstream and generates the same four files. They are in the namespace `Microsoft.Playwright.Protocol`, not in `Microsoft.Playwright.Impl` as the rest of `Impl/`, because of the names below:

| upstream | `src/Playwright/Impl/Protocol/` |
| --- | --- |
| `packages/protocol/src/structs.d.ts` | `Generated/Structs.cs` |
| `packages/playwright-core/src/client/channels.d.ts` | `Generated/Channels.cs` |
| `packages/protocol/src/validator.ts` | `Generated/Validator.cs` |
| `packages/isomorphic/protocolMetainfo.ts` | `Generated/ProtocolMetainfo.cs` |
| `packages/protocol/src/validatorPrimitives.ts` | `ValidatorPrimitives.cs`, hand-written |

- A type has its upstream name: `channels.FrameChannel` is `FrameChannel`, `channels.FrameClickParams` is `FrameClickParams`. Some names are also types of the API or of `Impl/`, `ElementHandleBoundingBoxResult`, `HttpCredentials` and `APIResponse` among them, and inside `Microsoft.Playwright.*` the other type wins over a `using`. Write `using channels = Microsoft.Playwright.Protocol;` and `channels.HttpCredentials`, as upstream does. A property has its upstream name in PascalCase. An optional property is nullable, and any other one is `required`: an object initializer that omits it does not compile. A `json` property is the exception: it is an `object?` that is never `required`, because its value can be null.
- `string` is `string`, `boolean` is `bool`, `int` is `int`, `float` is `double`, `binary` is `byte[]`, `json` is `object?`, an array is `List<T>` and a channel is its channel class. An enum is a `string`, with its literals in a comment above the property; the validator rejects other values.
- An inline object is a class named after its parent and its property: `viewportSize` of `PageInitializer` is `PageInitializerViewportSize`. A mixin is an interface, `IContextOptionsMixin`, that every class with the mixin implements, and its inline objects are named after the mixin: `ContextOptionsViewport`.
- `FrameChannel` has one method per command, `ClickAsync(FrameClickParams, TimeoutOptions)`, and one C# event per protocol event: `this._channel.on('navigated', event => ...)` is `_channel.Navigated += e => ...`. A command without `returns` returns a `Task`. There are no `FrameClickOptions`: the options of the .NET API are classes of their own, so copy them into the params property by property.
- A channel does not send by itself. Its owner makes it with `Channel.Create(type)`, because an `ElementHandle` needs an `ElementHandleChannel` where its base class asks for a `JSHandleChannel`, and sets `Channel._object` and `Channel._call`, which is what the Proxy of `ChannelOwner._createChannel()` does upstream, and passes events to `Channel.Emit`.
- A `Validator` converts as it validates. To the wire it takes a protocol object and returns dictionaries, lists and primitives for the JSON serializer, with a channel as its guid and `byte[]` as base64. From the wire it takes a `JsonElement` and returns the protocol object. `null` is JavaScript's `undefined`.
- `DotNet/ProtocolValidatorTests.cs` tests the validators and the generated classes without a driver. Against a driver every test is a test of the channels: the client validates the params of each call, and each result, event and initializer.

### Key patterns
- All Playwright objects extend `ChannelOwner<TChannel, TInitializer>` and call the driver through their generated channel: `_channel.ClickAsync(new() { ... }, timeout)`.
- `Connection.cs` has a table of factories by the name of the protocol type (`RegisterObjectFactories`), which creates the right `ChannelOwner` subclass.
- A new channel object type requires an entry in that table and a class in `Impl/`. Its channel and its initializer are generated.
- Public APIs should use .NET standard types (e.g. `IAsyncDisposable`) not custom Playwright types. Internal helpers (e.g. the `DisposableObject` class in `Impl/`) stay internal.

### Threading model
The client mirrors the JS event loop: each connection has one dispatcher thread (`Impl/DotNet/Dispatcher.cs`) that handles driver messages and runs all library code, one item at a time. Read [docs/threading.md](docs/threading.md) before changing code in `Impl/`; it has the model and the rules of thumb. The short version:
- A public async method is one channel call plus the reading of its result, or wraps its whole body in `WrapApiCallAsync(async () => ...)` or `RunOnDispatcherAsync(async () => ...)`.
- State is touched only on the dispatcher thread. A `TaskCompletionSource` is completed with `Dispatcher.Complete`/`Fail`, and code that awaited something else (a user callback, a timeout, I/O) calls `await _connection.Dispatcher.SwitchTo()` before it touches state.
- Lists that getters hand out are copy-on-write (`Impl/DotNet/CopyOnWrite.cs`), and nothing blocks on the dispatcher thread.
- `DotNet/ThreadingModelTests.cs` and `DotNet/DispatcherTests.cs` pin the rules.

## Commit Convention

Before committing, run `dotnet format ./src/ -v:diag` and fix style issues.

Semantic commit messages: `label(scope): description`

Labels: `fix`, `feat`, `chore`, `docs`, `test`, `devops`

```bash
git checkout -b fix-39562
# ... make changes ...
git add <changed-files>
git commit -m "$(cat <<'EOF'
fix(proxy): handle SOCKS proxy authentication

Fixes: https://github.com/microsoft/playwright/issues/39562
EOF
)"
git push origin fix-39562
gh pr create --repo microsoft/playwright --head username:fix-39562 \
  --title "fix(proxy): handle SOCKS proxy authentication" \
  --body "$(cat <<'EOF'
## Summary
- <describe the change very! briefly>

Fixes https://github.com/microsoft/playwright/issues/39562
EOF
)"
```

Never add Co-Authored-By agents in commit message.
Never add "Generated with" in commit message.
Never add test plan to PR description. Keep PR description short — a few bullet points at most.
Branch naming for issue fixes: `fix-<issue-number>`

## Commits
- Do not include "co-authored" block in the commit message.

## Rolling to a new Playwright version
See [.claude/skills/playwright-roll/SKILL.md](.claude/skills/playwright-roll/SKILL.md).

## Releasing
See [.claude/skills/playwright-dotnet-release/SKILL.md](.claude/skills/playwright-dotnet-release/SKILL.md).
