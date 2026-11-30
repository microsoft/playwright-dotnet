# Decisions of the `Impl/` port

`src/Playwright/Impl/` is the line-by-line port of `packages/playwright-core/src/client/` at
`DriverVersion`, in the namespace `Microsoft.Playwright.Impl`. It replaces `Core/` and the old
`Transport/Connection.cs`. This file records what was decided while writing it, and the rules
that every file of the port follows. [rewrite.md](rewrite.md) has the notes from before the
port, and [docs/porting.md](docs/porting.md) what is .NET-specific.

## Decided by the user

- **`Impl/`, not `Core/`.** The port is a new directory and a new namespace, so that it can be
  reviewed next to upstream.
- **C# events only.** There is no port of `eventEmitter.ts`. `this.emit(Events.Page.Close, this)`
  is `Close?.Invoke(this, this)`, and `Waiter` finds an event by its .NET name with reflection.
- **The instrumentation is ported as a no-op.** `ClientInstrumentation.cs` has the interface
  and a list of listeners that is empty today. The calls to it are where upstream has them.
- **The three public types of the 1.52.0 baseline outside of the root namespace are gone**:
  `Core.ResponseData`, `Helpers.URLMatch` and `Transport.Protocol.InputFilesList`. They were
  public by accident. `CompatibilitySuppressions.xml` has a `CP0001` entry for each.
- **The class files were ported by parallel agents** on top of the base, then built and
  reviewed against upstream.

## Layout

| Upstream | Here |
|---|---|
| `packages/playwright-core/src/client/x.ts` | `Impl/X.cs`: one file per upstream file, with the types of that file in the upstream order (`Network.cs` has `Request`, `Response`, `Route`, ...) |
| `packages/isomorphic/x.ts` | `Impl/Isomorphic/X.cs` |
| `packages/utils/x.ts` | `Impl/Utils/X.cs` |
| `packages/protocol/src/serializers.ts` | `Impl/Protocol/Serializers.cs` |
| `packages/playwright/src/matchers/` | `Impl/Matchers/` |
| nothing | `Impl/DotNet/`: code that only .NET needs (`Conversions.cs`, `ValueConverter.cs`, `FormData.cs`, `Dispatcher.cs`, `StdIOTransport.cs`, `Driver.cs`, `TaskHelper.cs`, `TaskQueue.cs`, `CopyOnWrite.cs`, the attributes that `netstandard2.0` lacks) |

- Every file is in the namespace `Microsoft.Playwright.Impl`, whatever its directory. The
  exception is the channels layer in `Impl/Protocol/`: the generated files, `Channel.cs`,
  `IProtocolObject.cs` and `ValidatorPrimitives.cs` are in `Microsoft.Playwright.Protocol`,
  because some of its types have the name of a type of the API or of `Impl/`. The attributes
  in `Impl/DotNet/` that `netstandard2.0` lacks (`RequiredMemberAttribute` and the like) are in
  the `System` namespaces where the compiler looks for them.
- A file starts with the MIT header of this repository, not with the license header of its
  upstream file, as a `/* */` comment: `/**` is a documentation comment in C#. A file with
  the name of a file of the old client (`Core/Page.cs`, `Transport/Connection.cs`) has the
  header of that file, with its copyright lines. Any other file has the header of
  `Impl/DotNet/Dispatcher.cs`.
- The functions of an upstream module are static methods. When the file has a class of its
  own name, they are methods of that class: `verifyLoadState()` of `frame.ts` is
  `Frame.VerifyLoadState()`. Otherwise they are methods of a static class named after the
  file: `urlMatches()` of `urlMatch.ts` is `UrlMatch.UrlMatches()`, `validateHeaders()` of
  `network.ts` is `Network.ValidateHeaders()`.
- `src/.editorconfig` turns the ordering rules of StyleCop off for `Playwright/Impl/`
  (`SA1201`, `SA1203`, `SA1204`, `SA1214`) and the rule that a file is named after its first
  type (`SA1649`), so that a file keeps the order of upstream. It also turns off `SA1117`,
  so that `f(a, async () => { ... }, options)` keeps its shape, and `RCS1155`, so that
  `name.toLowerCase() === 'set-cookie'` stays `name.ToLowerInvariant() == "set-cookie"`.
- `Transport/` is gone. `Dispatcher.cs` and `StdIOTransport.cs` are in `Impl/DotNet/`, and
  `Transport/Connection.cs` and `Transport/PlaywrightServerMessage.cs` are deleted.
  `API/Playwright.cs` connects the transport to `Impl.Connection`. `Helpers/` is gone too: its
  files are in `Impl/DotNet/`, in `Microsoft.Playwright.Impl`.

## Names

- A class has its upstream name: `Page`, `BrowserContext`, `DisposableObject`. Inside
  `Microsoft.Playwright.Impl` such a name wins over a type of another namespace, so
  `Stream` is the channel owner and `System.IO.Stream` is written in full, and
  `Microsoft.Playwright.BrowserType` (the static class with the browser names) too.
- A type of the protocol is always `channels.X`, with
  `using channels = Microsoft.Playwright.Protocol;`. A type of the API is unqualified.
- A field keeps its upstream name, underscore included: `_timeoutSettings`, `_routes`,
  `_closedOrCrashedScope`. It is `internal` when another class reads it, as upstream reads
  `page._routes`. A public field of upstream that is a member of the .NET interface is that
  member.
- A method is the upstream name in PascalCase without the underscore, with `Async` at the end
  when it returns a task: `_onRoute()` is `OnRouteAsync()`, `_closeErrorWithReason()` is
  `CloseErrorWithReason()`, `Frame._expect()` is `Frame.ExpectAsync()`. When `_foo()` and
  `foo()` both exist and give the same .NET name, the internal one is `FooInternalAsync()`.
- A member of the .NET interface has the shape of the interface: `page.url()` is the property
  `Url`. Any other accessor of upstream stays a method: `connection.isRemote()` is
  `IsRemote()`, `connection.localUtils()` is `LocalUtils()`.
- `static from(channel)` is `internal static X From(channels.XChannel channel)`, and
  `fromNullable` is `FromNullable`.
- The constructor of a channel owner is `(ChannelOwner parent, string type, string guid, channels.XInitializer initializer)`.
- A class can not have a member with its own name, so `locator.locator()` inside the library
  is `Locator.LocatorInternal()`, and `ILocator.Locator()` and `IFrameLocator.FrameLocator()` are
  explicit interface members.
- A class that has a member named like another class (`Page.Frame()`, the event `Page.Worker`,
  the property `Dialog.Page`, `Request.Headers`) writes that class as `Impl.Frame`,
  `Impl.Worker`, `Impl.Page`, `Impl.Headers`.
- A property of the API whose class the library needs is typed as the class, with an explicit
  interface member next to it: `BrowserContext.Tracing` is a `Tracing`, and
  `IBrowserContext.Tracing` returns it. The same for `APIRequest`, `Clock`, `Debugger`,
  `Credentials`, `Playwright.Chromium`, `Playwright.Selectors`.

## Channel owners and calls

- `ChannelOwner<TChannel, TInitializer>` has two type parameters: C# has no conditional type
  to get the initializer from the channel. The non-generic `ChannelOwner` is what the
  connection holds.
- `_channel.on('navigated', e => ...)` is `_channel.Navigated += e => ...`.
- `await this._channel.click({ selector, ...options }, this._timeout(options))` is
  `await _channel.ClickAsync(new() { Selector = selector, Force = options?.Force, ... }, _timeoutSettings.Timeout(options?.Timeout))`.
  Nothing spreads: every property of the params that the .NET options have is written out.
  Check the list against the params class in `Impl/Protocol/Generated/Channels.cs`, not against
  the upstream call.
- `kNoTimeout` is `TimeoutSettings.NoTimeout`. `TimeoutSettings.Timeout(float? timeout)` takes
  the `Timeout` of the options and returns the `channels.TimeoutOptions`.
- `ChannelOwner.WrapApiCallAsync` is `_wrapApiCall` plus the hop onto the dispatcher thread
  and off it (docs/threading.md). It is used where upstream has a wrap, and nowhere else: the
  decorators `@apiCall({ title })` and `@internal` are
  `=> WrapApiCallAsync(async () => { ... }, new() { Title = "..." })` and
  `new() { Internal = true }`.
- `ChannelOwner.RunOnDispatcherAsync` is the hop alone, for a public method that upstream
  does not wrap and whose body touches state or makes more than one call:
  `=> RunOnDispatcherAsync(async () => { ... })`. It makes no API zone. Every channel call in
  the body is a call of its own, with the frames of the caller of the method, as upstream:
  `elementHandle.setInputFiles()` is "Get owner frame" and then "Set input files" in a trace.
  A wrap in its place would report the first call only and send the others as internal.
- A public async method has `[MethodImpl(MethodImplOptions.NoInlining)]`. It is one channel
  call plus the reading of its result, or its whole body is in one of the two.
- User code never runs with the zone or the scope set: a predicate, a handler, an action.
  The code that calls it clears `Connection.ApiZone` around the call.
- A result is validated in `Connection.Dispatch`, with the type and the method of the
  callback, as upstream. An event is validated there too.
- The API zone is the `AsyncLocal<ApiZone?>` of the dispatcher. `emptyZone.run()` around the
  send has no counterpart: the message goes to another process.
- `apiName` is `Page.ClickAsync`, from the stack. It is in the log of `DEBUG=pw:api` and in the
  instrumentation, not in the message of an error.
- There is no cancellation: `TimeoutOptions.Signal` is always `null`, and the `AbortError`
  and `__abort__` paths are left out.
- The `logger` option is not in .NET: there is no `_logger`.

## The connection and the flows that a message starts

- A flow that a message starts and that upstream does not await (`_onRoute`, `_onBinding`,
  `_onWebSocketRoute`, the locator handlers) is `_ = OnRouteAsync(route);`. A failure of it is
  a task that nobody observes, as an unhandled rejection upstream.
- `Selectors` gets the `Playwright` object in its constructor, which upstream does not need: it
  is not a channel owner, and `RegisterAsync` and `SetTestIdAttribute` need the dispatcher.
- `JsonPipe` has no events of its own, as upstream: `Connect.cs` listens to the
  `channels.JsonPipeChannel` that `LocalUtils` returns.
- `Connection.Dispatch(message)` is upstream `dispatch()`, and runs on the dispatcher thread.
  `Connection.PostMessage(message)` is what the transport calls from its thread. A connection
  over a pipe gets its messages in an event of the first connection, on the dispatcher thread
  that the two share, and dispatches them there, as upstream. It closes when the first
  connection closes: the driver is another process and can go away with the pipe open.

## Events

- A C# event of the API is declared in the class that upstream emits it from.
- An event that the server sends only on request has a backing field and accessors:

  ```csharp
  private EventHandler<IRequest>? _requestImpl;
  public event EventHandler<IRequest> Request
  {
      add => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, true);
      remove => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, false);
  }
  ```

  `ChannelOwner.UpdateEventHandler` is the `on`/`off` overrides of upstream plus
  `_updateSubscription`: it swaps the handlers on the thread of the caller and has the
  dispatcher thread tell the server. Such an event is raised with
  `_requestImpl?.Invoke(this, request)`.
- `otherObject.emit(Events.BrowserContext.Download, download)` needs a method, because only the
  declaring class can raise a C# event: `_browserContext.EmitDownload(download)`, declared as
  `internal void EmitDownload(IDownload download) => Download?.Invoke(this, download);`.
- `this.once(event, handler)` is `Event += handler`. A handler of an event that can be raised
  more than once removes itself first.
- `Events.Page.Request` is a `PlaywrightEvent<IRequest>` whose `Name` is the name of the C#
  event, `"Request"`. That name is what `Waiter` looks up, what the subscription mapping has
  as its key, and what a message shows: `while waiting for event "Request"`.
- An emitter that is not part of the API (`Frame._eventEmitter`) is a pair of internal C#
  events of the type `EventHandler<T>` on the class, with a `PlaywrightEvent<T>` for each.
- `Waiter.WaitForEventAsync(emitter, event, predicate, action)` has one more parameter than
  upstream, the action of `RunAndWaitForXxxAsync(action, options)`. The action starts when the
  waiter listens, runs on the thread pool outside of the API zone, and fails the wait when it
  fails. The call ends when the event has come and the action is done; once the event has
  come, the timeout does not end the action.

## Values and conversions

- `Impl/DotNet/Conversions.cs`: `float.ToDouble()` (through the text of the float),
  `enum.ToValueString()` and `string.ToEnum<T>()` (the `[EnumMember]` values),
  `regex.GetSourceAndFlags()`, `number.ToJsString()` and `bool.ToJsString()` for a value inside
  a message.
- `Serializers.SerializeValue()` walks a .NET value, `Serializers.ParseSerializedValue()` makes
  an `ExpandoObject`, `object[]`, `double`, ..., and `ValueConverter.ToExpectedType<T>()` turns
  that into the type argument. `JSHandle.SerializeArgument(arg)` and
  `JSHandle.ParseResult<T>(value)` are what the classes call.
- A result of the type `JsonElement` is written with the reference handling of
  System.Text.Json, as before: an object has an `$id`.
- A union of upstream is a small class with one property per alternative when it is kept in a
  field or passed on (`URLMatch`: `Glob`, `RegExp`, `Function`).
- A storage state is a JSON string in the API. It becomes the protocol object through the
  validator of the params (`Browser.newContext`, `Playwright.newRequest`), and the string
  comes from the validator of the result.
- `APIRequestContextOptions.DataObject` and `RouteFulfillOptions.Json` are written with
  `Fetch.JsonStringify`, which makes the names of the properties camel case, as before.
- A file is read and written with the synchronous `File` methods where the result does not
  have to be awaited (netstandard2.0 has no async ones), and with a stream copy followed by
  `Dispatcher.SwitchTo()` where it is large.

## Matchers

- `AssertionsBase` and `FunctionAssertions` are internal, as in the old client. The NUnit,
  MSTest and xUnit packages call `AssertionsBase.SetDefaultTimeout()` and set
  `FunctionAssertions.AttemptRunner`, the function that runs one attempt of `ToPassAsync()`,
  through the `InternalsVisibleTo` items of `Playwright.csproj`.
- A matcher is `CallMatcherAsStepAsync(name, info, state => ...)` around the upstream body.
  The message of a failure has the layout of `matcherHint.ts`, in the .NET form that
  `src/Playwright.Tests/AGENTS.md` describes. No diff is printed: where upstream prints one,
  the `Expected:` and `Received:` lines have the two values.
- A value in a message is printed as its JavaScript value, on one line (`MatcherUtils.cs`):
  a scalar as `pretty-format` prints it, an array as `["R", "G"]`, an object as `{"a": 1}`.
  `pretty-format` itself is not ported: no limit on the number of items, no sorting of the
  keys, no dots for trailing spaces.
- Every attempt of `ToPassAsync()` runs on the thread pool, through
  `FunctionAssertions.AttemptRunner`.
- Not ported: `toHaveURL` with a predicate, snapshots and screenshots, steps, `soft`, `poll`,
  the aria snapshot files.

## Errors

- `PlaywrightError` is `PlaywrightException`, `TimeoutError` is `System.TimeoutException`,
  `TargetClosedError` is `TargetClosedException`. `Errors.cs` has `IsTargetClosedError`,
  `ParseError`, `SerializeError` and `RewriteErrorMessage`.
- The message of an exception can not be changed. `rewriteErrorMessage(e, message)` is
  `Errors.RewriteErrorMessage(e, message)`, which returns a new exception of the same kind
  with `e` as its cause; the call log is added in `Errors.ParseError`.
- `error.log` and `error.details` are `Exception.Data[Connection.LogDataKey]` (a `string[]`)
  and `Exception.Data[Connection.ErrorDetailsDataKey]` (the protocol object, for example a
  `channels.FrameExpectErrorDetails`).
- No name of the call in front of a message (docs/porting.md).
- `assert(value, message)` is `if (!value) throw new PlaywrightException(message);`.

## Left out

- Android, Electron, coverage, `request.serviceWorker()`, the `exposeFunctions` option and
  everything else that only a member reaches that the .NET API does not have. The objects
  that the driver creates for Android and Electron get a `DummyChannelOwner`.
- `eventEmitter.ts`, `types.ts` (the options are the classes of the API).
- `selectorParser.ts` and `locatorGenerators.ts`. The client only builds selectors.
  `Locator.Description` reads the part that `Describe()` added from the end of the selector
  with a regular expression, and `kAnyFrameSelector` is `FrameLocator.AnyFrameSelector`.
- `multimap.ts`: `RawHeaders` keeps its headers in an `ILookup`.
- `toImpl`, raw buffers, the `headers` of a connection.

## Marks

`// .NET:` marks a place where the port differs from the upstream text for a reason that a
reader can not see from the rules above, and says why. A rename, an options class written
out, `ConfigureAwait(false)` and `[MethodImpl]` have no mark.

## Kept from the old client, where the tests pin it

- An error that is a value from the page (`EvaluateAsync<Exception>`) is a `PlaywrightException`
  whose message is the stack of the error, or `name: message` without one.
- An exception of user code, of the action of `RunAndWaitForXxxAsync` or of a predicate, is
  thrown as it is, without the log of the waiter.
- A wrong argument that the client finds is an `ArgumentException`: no path and no content
  for a script, a screenshot path with an unknown extension.
- `"RecordVideoSize" option requires "RecordVideoDir" to be specified`, and the same for
  `RecordVideoFps`: the nested option of upstream can not be without its directory.
- `Regex.GetSourceAndFlags()` turns a group of inline options at the start of the pattern,
  `(?i)`, into flags, and writes the flags in the order `ism`.
- A storage state string has no indentation, from a context and from a request context.
- A frame of a call location has no function name.
- A browser of the connection to the driver is disconnected when that connection closes:
  `IsConnected` is false and `Disconnected` fires after `Playwright.Dispose()` or when the
  driver exits (#3285). No test pins this one. A browser of `ConnectAsync()` is as upstream.

## Verified

The packages and the tests are on `Impl/`: `dotnet build ./src` has no errors, and
`dotnet format ./src/ --verify-no-changes` has nothing to change. The 98 tests of
`src/Playwright.TestingHarnessTest/` pass: they run the NUnit, MSTest and xUnit packages.

Each run of `src/Playwright.Tests/` is 5949 tests on macOS:

| Browser | Passed | Failed | Skipped | The failures |
|---|---|---|---|---|
| Chromium | 5774 | 1 | 174 | `ConnectOverCdpTests.ShouldConnectWhenAnExistingPageHasBeenDiscarded` |
| Firefox | 5557 | 7 | 385 | four old `ClientCertificatesTests`, two viewport tests, `ShouldWaitForNetworkidleToSucceedNavigation` |
| WebKit | 5590 | 3 | 356 | `ShouldRejectNavigationWhenBrowserCloses` of `run-server`, two wheel tests |

None of them is traced to the port:

- The Chromium one is headed. The Node.js client of `.upstream/` times out on the same test
  on this machine, in the same click on `chrome://discards`.
- The four `ClientCertificatesTests` navigate to an origin that asks for a client
  certificate and has none configured: the Node.js client of `.upstream/` times out on the
  same navigation on this machine. This was checked on an earlier build and not again.
- The two Firefox viewport tests, the network idle test and the two WebKit wheel tests pass
  when they run alone.
- `Library.BrowsertypeConnectTests+Describe("run-server").ShouldRejectNavigationWhenBrowserCloses`
  fails in WebKit in some runs, 5 of about 80. The body of the test passes and the messages of
  the client are the same as in a run that passes. The teardown waits for `cli.js run-server`
  to exit after its SIGINT, and the process stays alive. The Node.js client passes the test
  40 times of 40, and a `run-server` that Node.js starts exits on a SIGINT at any delay after
  the browser closed. Not found: why the one that the .NET fixture starts does not.

What the wiring changed outside of `Impl/`:

- `Playwright.csproj` has an `InternalsVisibleTo` item per package, see "Matchers".
- `ProtocolChannelsTests.cs` and `ProtocolHarness.cs` are deleted. They ran the channels
  against a driver while the client did not use them. Now every call of the client goes
  through a channel, and `ChannelOwner` and `Connection.Dispatch()` validate each message.
  `ProtocolValidatorTests.cs` stays: it tests the validators without a driver.
- `TracingTests.ShouldDisplayWaitForLoadStateEvenIfDidNotWaitForIt` expects the upstream
  title, `Wait for load state`.
- `Fixtures/SafeAccept.cs` has `Stop(listener)`. On macOS `TcpListener.Stop()` never returns
  while a blocking accept waits on a listener that has not accepted a connection yet. A test
  that failed stops the servers of the worker, so the second failure of a run made the run
  hang. `Stop()` connects once to end that accept.
- `UrlMatch.ToWebSocketBaseUrl` is internal, for `InterceptionTests`.

## Open

- The test fixture of the `run-server` kind, see "Verified".
- Three old tests leave a browser open until the driver exits: the ones that launch at
  `DownloadsPathTests.cs:93` and `:115`, and one of `DefaultBrowserContext1Tests` through
  `LaunchPersistentAsync`.
- `rewrite.md` has the notes from before the port and still describes `Core/`.
