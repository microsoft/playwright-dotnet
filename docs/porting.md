# Porting the upstream client

`src/Playwright/Impl/` is the line-by-line port of the JavaScript client,
`packages/playwright-core/src/client/` in `microsoft/playwright`, at `DRIVER_VERSION`. Read this
before you port code into it, for a roll or for a fix.

Sections 1 to 3 are how the port maps onto upstream: where a file goes, what a name becomes,
how a call is written. The rest is what the client does because it is .NET. Each item there is
a place where a faithful copy of the TypeScript goes wrong, or where there is no TypeScript to
copy. How to find what a roll has to port is in
[.claude/skills/playwright-roll/SKILL.md](../.claude/skills/playwright-roll/SKILL.md).

## 1. Layout

| Upstream | Here |
|---|---|
| `packages/playwright-core/src/client/x.ts` | `Impl/X.cs` |
| `packages/isomorphic/x.ts` | `Impl/Isomorphic/X.cs` |
| `packages/utils/x.ts` | `Impl/Utils/X.cs` |
| `packages/protocol/src/serializers.ts` | `Impl/Protocol/Serializers.cs` |
| the generated channels, validators and metainfo | `Impl/Protocol/Generated/`, see section 3 |
| `packages/playwright/src/matchers/` | `Impl/Matchers/` |
| nothing | `Impl/DotNet/`: code that only .NET needs |

- **One file per upstream file**, with the types of that file in the upstream order:
  `Network.cs` has `Request`, `Response`, `Route` and the rest of `network.ts`. A change to
  `page.ts` is a change to `Page.cs`, in the same method. A function that the client takes
  from a file with no port of its own is in the file that uses it: `createCallIdGenerator()`
  of `isomorphic/trace/traceUtils.ts` in `Connection.cs`, `rewriteErrorMessage()` of
  `utils/stackTrace.ts` in `Errors.cs`. `Impl/Matchers/` has the classes of the .NET assertions (`LocatorAssertions`,
  `PageAssertions`, `APIResponseAssertions`, `FunctionAssertions`, `AssertionsBase`,
  `MatcherUtils`) next to the ported files.
- **The functions of an upstream module are static methods.** When the file has a class of
  its own name, they are methods of that class: `verifyLoadState()` of `frame.ts` is
  `Frame.VerifyLoadState()`. Otherwise they are methods of a static class named after the
  file: `urlMatches()` of `urlMatch.ts` is `UrlMatch.UrlMatches()`, `validateHeaders()` of
  `network.ts` is `Network.ValidateHeaders()`.
- **Every file is in the namespace `Microsoft.Playwright.Impl`**, whatever its directory. There
  are three exceptions. The channels layer in `Impl/Protocol/` (the generated files, `Channel.cs`,
  `IProtocolObject.cs` and `ValidatorPrimitives.cs`) is in `Microsoft.Playwright.Protocol`,
  because some of its types have the name of a type of the API or of `Impl/`. The attributes
  in `Impl/DotNet/` that `netstandard2.0` lacks are in the `System` namespaces where the
  compiler looks for them. `Impl/DotNet/CoreAssertionsBase.cs` is
  `Microsoft.Playwright.Core.AssertionsBase`, the name that the NUnit, MSTest and xUnit
  packages up to 1.64 call: do not move or rename it.
- **A file starts with the MIT header of this repository**, as a `/* */` comment: `/**` is a
  documentation comment in C#. Copy it from `Impl/DotNet/Dispatcher.cs`, not from the
  upstream file.
- **`Impl/DotNet/`** has what upstream has no file for: `Dispatcher.cs` (section 4),
  `StdIOTransport.cs` and `Driver.cs` (section 11), `Conversions.cs` and `ValueConverter.cs`
  (sections 7 and 8), `EnumMemberJsonConverter.cs` (section 8), `FormData.cs`,
  `TaskHelper.cs`, `TaskQueue.cs`, `CopyOnWrite.cs`, `CoreAssertionsBase.cs`.
- **`// .NET:` marks a place where the port differs from the upstream text** for a reason
  that a reader can not see from the rules of this file, and says why. A rename, an options
  class written out, `ConfigureAwait(false)` and `[MethodImpl]` have no mark.
- **`src/.editorconfig` turns some rules off for `Playwright/Impl/`**, so that a file keeps
  the shape of upstream: the ordering rules of StyleCop (`SA1201`, `SA1203`, `SA1204`,
  `SA1214`), the rule that a file is named after its first type (`SA1649`), `SA1117`, so
  that `f(a, async () => { ... }, options)` keeps its shape, and `RCS1155`, so that
  `name.toLowerCase() === 'set-cookie'` stays `name.ToLowerInvariant() == "set-cookie"`.
- **Port what the .NET API reaches.** Before porting a member, look for it in
  `API/Generated/`. Code that only an absent member reaches is left out; section 13 has the
  list.

## 2. Names

- **A class has its upstream name**: `Page`, `BrowserContext`, `DisposableObject`. Inside
  `Microsoft.Playwright.Impl` such a name wins over a type of another namespace, so `Stream`
  is the channel owner and `System.IO.Stream` is written in full, and
  `Microsoft.Playwright.BrowserType` (the static class with the browser names) too.
- **A type of the protocol is always `channels.X`**, with
  `using channels = Microsoft.Playwright.Protocol;`. A type of the API is unqualified.
- **A field keeps its upstream name, underscore included**: `_timeoutSettings`, `_routes`,
  `_closedOrCrashedScope`. It is `internal` when another class reads it, as upstream reads
  `page._routes`. A public field of upstream that is a member of the .NET interface is that
  member.
- **A method is the upstream name in PascalCase without the underscore**, with `Async` at the
  end when it returns a task: `_onRoute()` is `OnRouteAsync()`, `_closeErrorWithReason()` is
  `CloseErrorWithReason()`, `Frame._expect()` is `Frame.ExpectAsync()`. When `_foo()` and
  `foo()` both exist and give the same .NET name, the internal one is `FooInternalAsync()`.
- **A member of the .NET interface has the shape of the interface**: `page.url()` is the
  property `Url`. Any other accessor of upstream stays a method: `connection.isRemote()` is
  `IsRemote()`, `connection.localUtils()` is `LocalUtils()`.
- **`static from(channel)`** is `internal static X From(channels.XChannel channel)`, and
  `fromNullable` is `FromNullable`.
- **A class can not have a member with its own name**, so `locator.locator()` inside the
  library is `Locator.LocatorInternal()`, and `ILocator.Locator()` and
  `IFrameLocator.FrameLocator()` are explicit interface members.
- **A class that has a member named like another class** (`Page.Frame()`, the event
  `Page.Worker`, the property `Dialog.Page`, `Request.Headers`) writes that class as
  `Impl.Frame`, `Impl.Worker`, `Impl.Page`, `Impl.Headers`.
- **A property of the API whose class the library needs is typed as the class**, with an
  explicit interface member next to it: `BrowserContext.Tracing` is a `Tracing`, and
  `IBrowserContext.Tracing` returns it. The same for `APIRequest`, `Clock`, `Debugger`,
  `Credentials`, `Playwright.Chromium`, `Playwright.Selectors`.

## 3. Channels, channel owners and calls

`src/Playwright/Impl/Protocol/` is the port of the channels layer of the JavaScript client.
The channels are generated by `utils/generate_dotnet_channels.js`, the port of upstream
`utils/generate_channels.js`, from the protocol in `packages/protocol/spec/`. The script keeps
the function names of the upstream script: when that one changes in a roll, carry the change
over. It generates the same four files. Do not edit them by hand: `./build.sh --generate`
writes them again, and CI fails when the committed files differ.

| Upstream | `src/Playwright/Impl/Protocol/` |
|---|---|
| `packages/protocol/src/structs.d.ts` | `Generated/Structs.cs` |
| `packages/playwright-core/src/client/channels.d.ts` | `Generated/Channels.cs` |
| `packages/protocol/src/validator.ts` | `Generated/Validator.cs` |
| `packages/isomorphic/protocolMetainfo.ts` | `Generated/ProtocolMetainfo.cs` |
| `packages/protocol/src/validatorPrimitives.ts` | `ValidatorPrimitives.cs`, hand-written |

The types of the generated layer:

- A type has its upstream name: `channels.FrameChannel` is `FrameChannel`,
  `channels.FrameClickParams` is `FrameClickParams`. Some names are also types of the API or
  of `Impl/`, `ElementHandleBoundingBoxResult`, `HttpCredentials` and `APIResponse` among
  them, and inside `Microsoft.Playwright.*` the other type wins over a `using`: write
  `channels.HttpCredentials`, as upstream does (section 2).
- A property has its upstream name in PascalCase. An optional property is nullable, and any
  other one is `required`: an object initializer that omits it does not compile. A `json`
  property is the exception: it is an `object?` that is never `required`, because its value
  can be null.
- `string` is `string`, `boolean` is `bool`, `int` is `int`, `float` is `double`, `binary` is
  `byte[]`, `json` is `object?`, an array is `List<T>` and a channel is its channel class. An
  enum is a `string`, with its literals in a comment above the property; the validator
  rejects other values.
- An inline object is a class named after its parent and its property: `viewportSize` of
  `PageInitializer` is `PageInitializerViewportSize`. A mixin is an interface,
  `IContextOptionsMixin`, that every class with the mixin implements, and its inline objects
  are named after the mixin: `ContextOptionsViewport`.
- `FrameChannel` has one method per command, `ClickAsync(FrameClickParams, TimeoutOptions)`,
  and one C# event per protocol event. A command without `returns` returns a `Task`.
- A `Validator` converts as it validates. To the wire it takes a protocol object and returns
  dictionaries, lists and primitives for the JSON serializer, with a channel as its guid and
  `byte[]` as base64. From the wire it takes a `JsonElement` and returns the protocol object.
  `null` is JavaScript's `undefined`.
- `DotNet/ProtocolValidatorTests.cs` tests the validators and the generated classes without a
  driver. Against a driver every test is a test of the channels: the client validates the
  params of each call, and each result, event and initializer.

Where the generated layer differs from upstream:

- There are no `XxxOptions` types. The .NET API has option classes of its own, some with the
  same names, so there is nothing to spread into the params: copy the options into the params
  property by property.
- `int` is a C# `int`. An integer outside of 32 bits fails validation.
- A channel does not send by itself. Its owner makes it with `Channel.Create(type)`, because
  the class has to be the one of the protocol type: an `ElementHandle` needs an
  `ElementHandleChannel` where its base class asks for a `JSHandleChannel`. The owner sets
  `Channel._object` and `Channel._call`, which is what the Proxy of
  `ChannelOwner._createChannel()` does upstream, and passes events to `Channel.Emit`.
- `InitializerTraits`, `EventsTraits`, `EventTargetTraits`, the `XxxEventTarget` interfaces,
  the `XxxEvents` maps and the `_type_Xxx` brands are not generated, and neither are the
  `channels.d.ts` of the server and the checks of `protocol.yml` at the end of the upstream
  script.
- An empty object is a class too (`PageBringToFrontParams`), and `ElementHandleInitializer`
  extends `JSHandleInitializer`.

A channel owner and its calls:

- **`ChannelOwner<TChannel, TInitializer>` has two type parameters**: C# has no conditional
  type to get the initializer from the channel. The non-generic `ChannelOwner` is what the
  connection holds. The constructor of a channel owner is
  `(ChannelOwner parent, string type, string guid, channels.XInitializer initializer)`.
- **A new protocol type** needs its class in `Impl/` and an entry in the table of factories
  by the name of the protocol type in `Connection.cs` (`RegisterObjectFactories`). Its channel
  and its initializer are generated.
- **`_channel.on('navigated', e => ...)` is `_channel.Navigated += e => ...`.**
- **A call writes its params out.**
  `await this._channel.click({ selector, ...options }, this._timeout(options))` is
  `await _channel.ClickAsync(new() { Selector = selector, Force = options?.Force, ... }, _timeoutSettings.Timeout(options?.Timeout))`.
  Nothing spreads. A property that the port forgets is not sent, and nothing fails: check
  the list against the params class in `Impl/Protocol/Generated/Channels.cs`, not against the
  upstream call.
- **`kNoTimeout` is `TimeoutSettings.NoTimeout`.** `TimeoutSettings.Timeout(float? timeout)`
  takes the `Timeout` of the options and returns the `channels.TimeoutOptions`.
- **`WrapApiCallAsync` is used where upstream has a wrap, and nowhere else.** It is
  `_wrapApiCall` plus the hop onto the dispatcher thread and off it (section 4). The decorators
  `@apiCall({ title })` and `@internal` are
  `=> WrapApiCallAsync(async () => { ... }, new() { Title = "..." })` and
  `new() { Internal = true }`.
- **`RunOnDispatcherAsync` is the hop alone**, for a public method that upstream does not
  wrap and whose body touches state or makes more than one call:
  `=> RunOnDispatcherAsync(async () => { ... })`. It makes no API zone, so every channel call
  of the body is a call of its own, with the frames of the caller of the method, as upstream.
  Do not use a wrap in its place. Inside a zone the first channel call is the one that is
  reported, and every later one is sent as internal; a nested `Internal = true` is ignored
  there. `browserContext.close()` disposes the request context first, which is internal: in a
  wrap that call would take the place of `close`, and "Close context" would be gone from the
  trace.
- **A public async method has `[MethodImpl(MethodImplOptions.NoInlining)]`.** It is one
  channel call plus the reading of its result, or its whole body is in one of the two.
- **User code never runs with the zone set**: a predicate, a handler, an action. The code
  that calls it clears `Connection.ApiZone` around the call.
- **A result is validated in `Connection.Dispatch`**, with the type and the method of the
  callback, as upstream. An event is validated there too. A message that fails validation
  closes the connection, as upstream: with the 32-bit `int`, `Request.SizesAsync()` of a
  body of 2 GiB does that.
- **The instrumentation is a no-op.** `ClientInstrumentation.cs` has the interface and a list
  of listeners that is empty. The calls to it are where upstream has them: port a new one.
- **The `logger` option is not in .NET**: there is no `_logger`.

## 4. Threading

[threading.md](threading.md) is the model and its nine rules. It exists so that
upstream method bodies can be kept: one dispatcher thread per connection handles the driver
messages and runs the library code, one item at a time, like the event loop. What a port has
to add to an upstream body:

- **The wrap.** A public async method is one channel call plus the reading of its result,
  or its whole body is in `WrapApiCallAsync(async () => ...)`. Upstream needs the wrap only
  for the API zone. Here it is also the hop onto the dispatcher thread, and the hop off it
  before the caller continues. Where upstream has no wrap and the body touches state, the
  hop alone is `RunOnDispatcherAsync(async () => ...)`.
- **After the await of a single call, the method is on a thread pool thread.** Reading an
  immutable field there is fine (`From(result.Handle)`). Anything that touches state means
  that the method needed the wrap.
- **A `TaskCompletionSource` is completed with `Dispatcher.Complete` or `Dispatcher.Fail`.**
  That is the microtask: the awaiting code resumes after the current message, before the next
  one. `ManualPromise` ports to this. Never `SetResult`, never `RunContinuationsAsynchronously`.
- **`await _connection.Dispatcher.SwitchTo()` after an await that the dispatcher did not
  complete**: a user callback (in a `finally`), `Task.Delay`, a timeout, file or pipe I/O, a
  cached task of another call, and every call in a flow that a message started (a route, a
  binding). Upstream has no line for this.
- **User code runs on the dispatcher thread only for its synchronous part**: an event
  handler, a route handler, a binding, a locator handler, the predicate of a wait. The action
  of `RunAndWaitForXxxAsync` and the callback of `ToPassAsync` run on the thread pool, outside
  the API zone (`Waiter.RunActionAsync` clears it).
- **A synchronous member never waits for the dispatcher.** A getter reads a snapshot: one
  field, or a copy-on-write list (`Impl/DotNet/CopyOnWrite.cs`) for `Pages`, `Frames`,
  `ChildFrames`, `Workers`, `ServiceWorkers`, `Contexts`. An upstream `this._pages.add(page)`
  on such a list is `CopyOnWrite.Add`.
- **State is asserted.** `Dispatcher.AssertCurrent()` sits in `ChannelOwner` and `Connection`,
  where every call and every message passes, and fails in Debug builds, which the tests run.
- **A connection made by `BrowserType.ConnectAsync` shares the dispatcher** of the connection
  that owns its pipe: `new Connection(localUtils, parentConnection._instrumentation, parentConnection.Dispatcher)`
  in `Connect.cs`.
- `DotNet/ThreadingModelTests.cs` and `DotNet/DispatcherTests.cs` pin all of this. Run them after a change
  to the base classes.

## 5. Promises and tasks

- **No cancellation.** The .NET API takes no `CancellationToken` anywhere, so there is no
  `signal` option and `TimeoutOptions.Signal` is always `null`. The `AbortError` and
  `__abort__` paths of upstream are left out.
- **`ConfigureAwait(false)` on every await** in the library, and `TaskScheduler.Default` for
  `ContinueWith`.
- **`promise.catch(() => {})` is `task.IgnoreException()`** (`Impl/DotNet/TaskHelper.cs`). A task
  that fails unobserved is otherwise reported by the runtime. `Connection` does the same for
  the calls that it fails when it closes.
- **A method that upstream leaves unawaited** stays unawaited, with `IgnoreException()`:
  `__waitInfo__`, `updateSubscription`, the sends of `WebSocketRoute`, the auto-dismissal of a
  dialog.
- **A flow that a message starts and that upstream does not await** (`_onRoute`, `_onBinding`,
  `_onWebSocketRoute`, the locator handlers) is `_ = OnRouteAsync(route);`. A failure of it is
  a task that nobody observes, as an unhandled rejection upstream.
- **A synchronous member that sends** is fire-and-forget: `IWebSocketRoute.Send` returns
  `void`.
- **`Promise.all` is `Task.WhenAll`, `Promise.race` is `Task.WhenAny`.** `WhenAll` waits for
  all tasks before it fails; where upstream relies on `Promise.all` failing at once, that
  needs care. After `WhenAny` over a timer the code is on a pool thread: switch back.
- **A timeout on the client** is a `System.Threading.Timer` in `Waiter` and a `Task.Delay` in
  `Isomorphic/TimeoutRunner.cs`, and it throws `System.TimeoutException`, which is the
  `TimeoutError` of the API.
- **`DisposeAsync` returns `ValueTask`**, the rest of the API `Task`. `IPage`, `IBrowser`,
  `IBrowserContext`, `IJSHandle`, `IAPIRequestContext`, `IAPIResponse` and `ICDPSession` are
  `IAsyncDisposable`, and dispose is close. `IPlaywright` is `IDisposable`: it closes the
  connection and with it the driver.
- **`Locator.ToString()` blocks on a driver call** (`asLocatorDescription`), because
  `ToString` is synchronous. On the dispatcher thread it returns `Locator@selector` instead,
  and it caches the answer. It is the one sync-over-async call in the library. Library code
  awaits `Locator.ToStringAsync()` instead: `Locator.ExpectAsync` does, when a matcher is
  about to fail, so that the message of the matcher has the description without blocking.
- **An exception in user code inside a message** (an event handler that throws) closes the
  connection. A binding that throws rejects the call in the page.

## 6. Events

- **The API has C# events, not an emitter**: `event EventHandler<IRequest> Request`. There is
  no port of `eventEmitter.ts`, and no `on`, `once`, `off`, `emit`, `listenerCount` or
  `waitForEvent(name)` in the API.
- **`this.emit(Events.Page.Close, this)` is `Close?.Invoke(this, this)`.** A C# event of the
  API is declared in the class that upstream emits it from.
- **`otherObject.emit(...)` needs a method**, because only the declaring class can raise a C#
  event: `this._browserContext.emit(Events.BrowserContext.Download, download)` is
  `_browserContext.EmitDownload(download)`, declared as
  `internal void EmitDownload(IDownload download) => Download?.Invoke(this, download);`.
- **`this.once(event, handler)` is `Event += handler`.** A handler of an event that can be
  raised more than once removes itself first.
- **`Events.Page.Request` is a `PlaywrightEvent<IRequest>`** (`Events.cs`) whose `Name` is the
  name of the C# event, `"Request"`. That name is what `Waiter` looks up, what the
  subscription mapping has as its key, and what a message shows.
- **An event that the server sends only on request** (`console`, `dialog`, `dialogClosed`,
  `request`, `response`, `requestFinished`, `requestFailed` and `fileChooser` on a page, most
  of them on a context too, `console` on a worker) has a backing field and accessors:

  ```csharp
  private EventHandler<IRequest>? _requestImpl;
  public event EventHandler<IRequest> Request
  {
      add => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, true);
      remove => UpdateEventHandler(Events.Page.Request, ref _requestImpl, value, false);
  }
  ```

  `ChannelOwner.UpdateEventHandler` is `_setEventToSubscriptionMapping` plus the `on`/`off`
  overrides of `channelOwner.ts`: it swaps the handlers on the thread of the caller and has
  the dispatcher thread tell the server. Such an event is raised with
  `_requestImpl?.Invoke(this, request)`.
- **An emitter that is not part of the API** (`Frame._eventEmitter`) is a pair of internal C#
  events of the type `EventHandler<T>` on the class, with a `PlaywrightEvent<T>` for each.
- **A wait is a method per event**: `WaitForPopupAsync(options)` and
  `RunAndWaitForPopupAsync(action, options)`, with the predicate and the timeout in the
  options. `WaitForRequestAsync` and `WaitForResponseAsync` have overloads for a string, a
  `Regex` and a predicate.
- **`Waiter` finds the event by its .NET name with reflection** (`GetType().GetEvent(name)`),
  public or not, and subscribes an `EventHandler<T>`.
- **`Waiter.WaitForEventAsync(emitter, event, predicate, action)` has one more parameter than
  upstream**, the action of `RunAndWaitForXxxAsync(action, options)`. The action starts when
  the waiter listens, runs on the thread pool outside of the API zone, and fails this wait
  and every later wait of the waiter when it fails. The caller awaits
  `Waiter.WaitForActionAsync()` after its last wait, so the call ends when the waits and the
  action are done; once the waits are done, the timeout does not end the action. A timeout or
  a rejecting event that comes first ends the call at once, as `waitForPromise()` does
  upstream: the action keeps running, and what it throws after that is dropped.
- **The name of an event in a message is the .NET name**: `Timeout 30000ms exceeded while
  waiting for event "Request"`, and the trace title `Wait for event "Console"`.
- **`PageError` and `WebError` carry a string**, the stack of the error or `name: message`,
  not an error object.

## 7. The shape of the API

The interfaces in `API/Generated/` are generated from the upstream docs by
`utils/generateDotnetApi.js`, the ones in `API/Supplements/` are written by hand, and the
classes of `Impl/` implement both. The public API is frozen: package validation compares it
with the 1.52.0 baseline (`CompatibilitySuppressions.xml`). A port changes what is `internal`
and nothing else. The port itself removed three types that were public by accident and that
no member of the API used: `Microsoft.Playwright.Core.ResponseData`,
`Microsoft.Playwright.Helpers.URLMatch` and
`Microsoft.Playwright.Transport.Protocol.InputFilesList`.

The generator and the files around it:

- **Do not edit `API/Generated/` by hand.** Change the generator, and commit what it generates
  with it. `./build.sh --generate` generates the files again from `.upstream/`, and CI fails
  when the committed files differ.
- **The generator reads the API docs with the upstream parser**, `api_parser.js` and
  `documentation.js` in `.upstream/utils/doclint/`. A change to the docs lands upstream first,
  and a roll brings it here. To try it before that, make it in another checkout of
  `microsoft/playwright`, not in `.upstream/`:
  `PW_SRC_DIR=<that checkout> ./build.sh --generate` generates from it.
- **`* langs:` in the docs decides if a member is for .NET.** The generator keeps what is for
  `csharp`. A member without `langs` is for every language.
- **`classNameMap` maps a type of the docs to a .NET type**: `Disposable` is
  `IAsyncDisposable`, `boolean` is `bool`. Add an entry when a Playwright type is another .NET
  type. A type that is a built-in .NET type, such as `TimeoutException` and
  `IAsyncDisposable`, gets no interface file.
- **The generator adds what .NET needs and the docs do not have**: the base interfaces
  (`dotnetBaseInterfaces`, and `IAsyncDisposable` for a class with `dispose`), and next to
  every generic `Task<T> XAsync<T>(...)` a twin without the type argument that returns
  `Task<JsonElement?>`. `PlaywrightAssertions` of the docs is the static partial class
  `Assertions`: the generator declares its `Expect` methods with their docs, and
  `API/Assertions.cs` implements them.
- **A property that gets no .NET type fails the generator.** One that is written by hand in
  `Supplements/` instead is listed in `handWrittenProperties`.
- **The name of an inline `[Object]` comes from the docs.** When the generator gives a return
  type an unhelpful name (`Bind` in place of `BrowserBindResult`), add an alias to the type in
  the upstream docs, for example in `docs/src/api/class-browser.md`:

  ```diff
  -- returns: <[Object]>
  +- returns: <[Object]>
  +  - alias-csharp: BrowserBindResult
  ```

  `alias` is for all languages. `alias-csharp` is for .NET only: use it when upstream has
  another `alias` for the other languages, typically to keep a name that we shipped.
- **`API/Supplements/` has hand-written partial declarations** that extend the generated
  interfaces and types with members that only .NET has. The rest of `API/` is the hand-written
  public API that the docs do not have: the entry points `Playwright.cs` and `Assertions.cs`,
  the exceptions, and the types in `Types/`.
- **The public API uses the types of .NET**, such as `IAsyncDisposable`, not types of
  Playwright. A helper of the library, such as the `DisposableObject` class in `Impl/`, stays
  internal.

The shape of the API:

- **Names.** `goto` is `GotoAsync`. A getter without arguments is a property: `page.url()` is
  `Url`, `context.pages()` is `Pages`, `locator.first()` is `First`. `$`, `$$`, `$eval` and
  `$$eval` are `QuerySelectorAsync`, `QuerySelectorAllAsync`, `EvalOnSelectorAsync` and
  `EvalOnSelectorAllAsync`.
- **Options are a class per method**: `PageClickOptions`, `FrameClickOptions`,
  `LocatorClickOptions` are three classes. Where upstream passes `options` on
  (`page.click` to `frame.click`), .NET makes the other class property by property. Each has a
  copy constructor.
- **A union is several members.** `string|RegExp|function` is three overloads
  (`RouteAsync(string | Regex | Func<string, bool>)`) or three properties of an options class
  (`UrlString`, `UrlRegex`, `UrlFunc`; `NameString`, `NameRegex`; `HasTextString`,
  `HasTextRegex`; `DataString`, `DataByte`, `DataObject`). An upstream `isString(x)` or
  `isRegExp(x)` is a check of which one is set. A union that the library keeps in a field or
  passes on is a small class with one property per alternative: `URLMatch` has `Glob`,
  `RegExp` and `Function`.
- **Nested options are flat.** `recordVideo: { dir, size }` is `RecordVideoDir` and
  `RecordVideoSize`; `recordHar` is `RecordHarPath`, `RecordHarContent`, `RecordHarMode`,
  `RecordHarOmitContent` and `RecordHarUrlFilter*`. The nested option of upstream can not be
  without its directory, so .NET has a check of its own:
  `"RecordVideoSize" option requires "RecordVideoDir" to be specified`, and the same for
  `RecordVideoFps`.
- **`ViewportSize.NoViewport`** stands for `viewport: null`. It is a size with a width of
  `-1`, and the client sends `noDefaultViewport: true` for it, without a viewport. A C# `null`
  is the default viewport.
- **A storage state is a JSON string** (`StorageState`) or a file (`StorageStatePath`), and
  `StorageStateAsync` returns the string, without indentation. It becomes the protocol object
  through the validator of the params (`Browser.newContext`, `Playwright.newRequest`), and
  the string comes from the validator of the result.
- **Enums.** A string union is a C# enum with `[EnumMember]` values, turned into its string
  with `ToValueString()` and back with `ToEnum<T>()` (`Impl/DotNet/Conversions.cs`). The
  params take the string.
- **Numbers.** `[float]` of the docs is a 32-bit `float` in the .NET API (265 members, 194
  of them timeouts), because `utils/generateDotnetApi.js` has no mapping for it and the name
  is a C# keyword. Java maps it to `double` and Python to its 64-bit `float`, so .NET is the
  only port that narrows. The API keeps `float`. The params have `double`.
  - On the way out, a cast to `double` makes `0.1f` into `0.10000000149011612`.
    `float.ToDouble()` of `Conversions.cs` converts through the text of the `float`, so that
    the driver gets `0.1`. Use it for every `float` that goes into the params.
  - On the way in, a value that the driver sends loses what a `float` can not hold. Small
    numbers are fine. A time since 1970 is not: `ConsoleMessage.Timestamp`,
    `ScreencastFrame.Timestamp` and `RequestTimingResult.StartTime` (milliseconds) are off by
    up to 65 seconds, and `Cookie.Expires` (seconds) by up to 64. Only a change of the public type fixes that.
    The API keeps `float`, and the ported tests expect the rounded value.
  - A number inside a message is `number.ToJsString()`, and a `bool` is `bool.ToJsString()`.
- **`Regex`** goes as a source and flags (`GetSourceAndFlags`). Only `i`, `m` and `s` exist
  as `RegexOptions`; any other option throws. A group of inline options at the start of the
  pattern, `(?i)`, becomes flags, and the flags are in the order `ism`. An empty pattern is
  `(?:)`, as the `source` of `new RegExp('')`. Otherwise a pattern
  is used as written: .NET and JavaScript regular expressions differ, and the driver runs the
  JavaScript one.
- **Other types.** `Buffer` is `byte[]`. `Date` is `DateTime`. `URL` is a `string`.
  `Readable` is `System.IO.Stream` (`ReadableStreamImpl` over the `Stream` channel, read-only, async
  only). `Map` is `Dictionary`. A returned array is `IReadOnlyList<T>`, an argument is
  `IEnumerable<T>`. Headers are `Dictionary<string, string>` on a request or a response and
  `IEnumerable<KeyValuePair<string, string>>` elsewhere.
- **A function is never an argument.** `EvaluateAsync` takes the text of an expression and
  one argument. `AddInitScriptAsync` takes a script or a path, `Selectors.RegisterAsync` a
  script or a path, `WaitForFunctionAsync` an expression. So `isFunction` is not sent (the
  driver decides), and `typeof pageFunction === 'function'` branches have no port.
- **`EvaluateAsync` without a type argument returns `JsonElement?`**, as does every method
  that returns a value of the page (`EvalOnSelectorAsync`, `JsonValueAsync` and the like): the
  generator writes the twin next to the generic method, and `Impl/` calls the generic one with
  `JsonElement?`. `Response.JsonAsync` and `CDPSession.SendAsync` return `JsonElement?` too. `JsonAsync()` of a body of `null` is a `JsonElement` of the kind
  `Null`, not a C# `null`.
- **A frame of a WebSocket** is an `IWebSocketFrame` with `Text` and `Binary`, where upstream
  has `string | Buffer`. A text frame has its UTF-8 bytes in `Binary` too. With a type argument, see "Values that cross to the page" below.
- **Bindings are delegates.** `ExposeBindingAsync` and `ExposeFunctionAsync` have generic
  overloads for up to four arguments. `BindingCall.CallAsync` reads the parameters of the
  delegate by reflection, converts each argument to the type of its parameter, calls
  `DynamicInvoke`, and awaits the result if it is a `Task`. The first parameter of a binding
  is a `BindingSource`.
- **A route handler takes the route only**, as `Action<IRoute>` or `Func<IRoute, Task>`,
  called with `DynamicInvoke`. The request is `route.Request`. `Request.Failure` is the error
  text. `PostData` of `ContinueAsync` and `FallbackAsync` is `byte[]`.
- **`IPlaywright`** has an indexer by browser name (`playwright["chromium"]`), and `Devices`
  is a dictionary of `BrowserNewContextOptions` built from the device descriptors of
  `LocalUtils`.
- **Obsolete members stay.** `Impl/` has 43 `CS0612`/`CS0618` suppressions around options
  such as `NoWaitAfter`: the port still reads and sends them.

## 8. Values that cross to the page

`serializers.ts` is ported in `Impl/Protocol/Serializers.cs`, but both of its ends are
.NET-specific and have no upstream text. `Serializers.SerializeValue()` walks a .NET value,
`Serializers.ParseSerializedValue()` makes the neutral value, and
`ValueConverter.ToExpectedType<T>()` in `Impl/DotNet/ValueConverter.cs` turns that into the
type argument. `JSHandle.SerializeArgument(arg)` and `JSHandle.ParseResult<T>(value)` are what
the classes call.

- **To the page.** A `null` is `{ v: 'null' }`: .NET has no `undefined`. An enum is its
  number. Every numeric type is `n`, and a `char` is a string. `DateTime` is `d` in the
  round-trip format, `Uri` is `u`, `BigInteger` is `bi`, `Guid` is a string, an exception is
  `e`, a `Regex` is `r`. An `ExpandoObject` and an `IDictionary` with string keys are
  objects (a `Dictionary<object, object>` too, when it has keys and all are strings), any
  other `IEnumerable` is an array, a `JSHandle` is a handle, any other `ChannelOwner` throws,
  and anything else is an object of its public properties (`TypeDescriptor.GetProperties`),
  which is how an anonymous object works. Order matters: a string is an `IEnumerable`, a
  dictionary too. An error that came from the page goes back with its name, message and
  stack; any other exception is the name of its type, its message and its stack trace.
- **Cycles** are tracked by reference, in a dictionary with a reference comparer.
- **From the page.** The value is first an `ExpandoObject`, `object[]`, `double`, `string`,
  `bool`, `DateTime`, `Uri`, `BigInteger`, `Regex` or an array of numbers for a typed array;
  `undefined` and `null` are both `null`. Then it is converted to the type argument:
  `object` and `ExpandoObject` get it as it is, `JsonElement` gets it serialized, and any
  other type is filled by reflection: properties and public fields matched without regard to
  case, dictionaries by their generic arguments, arrays by element. A type without a
  parameterless constructor throws `Return type mismatch`, and so does an object of the page
  for a scalar type (`EvaluateAsync<int>("() => ({})")`) and a value that does not convert.
- **A number is a `double`** until the type argument says otherwise, and the conversion is
  where `EvaluateAsync<int>` gets its `int`. A `bigint` keeps its digits in an integer type
  and in a `decimal`. A `Date` outside of the years of a `DateTime` throws.
- **A result of the type `JsonElement`** is written with the reference handling of
  System.Text.Json: an object has an `$id`. A typed array is an array of numbers, also a
  `Uint8Array`, a `bigint` is a number, a `RegExp` is `{"source", "flags"}`, an error is
  `{"name", "message", "stack"}`, and `NaN` and the infinities are strings. An array has none, so a value with an array that
  holds itself is written with lists, which have one: `{"$id":"1","$values":[...]}`.
- **An error that is a value** (`EvaluateAsync<Exception>`) is a `PlaywrightException` whose
  message is the stack of the error, or `name: message` without one. Its `StackTrace` is null,
  and `Data` has the `name`, the `message` and the `stack` of the error.
- **A .NET object that becomes JSON** is written as `main` wrote it, and the three places
  differ. `RouteFulfillOptions.Json` goes through `Fetch.JsonStringify`: the names as they
  are written, an enum as its number, as `JSON.stringify()`. `APIRequestContextOptions.DataObject`
  goes through `Fetch.JsonStringifyDataObject`: the names in camel case, an enum as the value
  of its `[EnumMember]`. The params of `CDPSession.SendAsync` are as `DataObject`, and a
  property that is `null` is left out.

## 9. Errors

- **Classes.** `PlaywrightError` is `PlaywrightException`, `TimeoutError` is
  `System.TimeoutException`, `TargetClosedError` is `TargetClosedException`, a
  failed assertion is `PlaywrightAssertionException`. `isTargetClosedError(e)` is
  `e is TargetClosedException`. `Errors.cs` has `IsTargetClosedError`, `ParseError`,
  `SerializeError` and `RewriteErrorMessage`.
- **`assert(value, message)`** is `if (!value) throw new PlaywrightException(message);`.
- **A wrong argument that the client finds is an `ArgumentException`**: no path and no
  content for a script, a screenshot path with an unknown extension.
- **A check that threw another class before the port still throws it**, with a `// .NET:`
  mark, because a `catch` of the user names the class: `Route is already handled!` is an
  `InvalidOperationException`, a buffer of 50 MB for `SetInputFilesAsync` a
  `NotSupportedException`, and `Connecting over CDP is only supported...`, `Malformed
  endpoint...` and `Can specify either body or json parameters` are `ArgumentException`s. Do
  not turn them into the `PlaywrightException` of an upstream `assert` or `throw new Error`.
- **The message of an exception can not be changed.** `rewriteErrorMessage(e, message)` is
  `Errors.RewriteErrorMessage(e, message)`, which returns a new exception of the same kind
  with `e` as its cause.
- **The name of the call is in front of the message**, as upstream:
  `Page.ClickAsync: Timeout 30000ms exceeded.` where upstream has `page.click: `. The name is
  the .NET one, the class of `Impl/` and the method, from the stack (section 10):
  `elementHandle.$eval: ` is `ElementHandle.EvalOnSelectorAsync: `, `jsHandle.getProperty` is
  `JSHandle.GetPropertyAsync`.
  `WrapApiCallAsync` adds it to an error that leaves the outermost call, so a method that
  upstream does not wrap adds none, as upstream. The message of an exception can not be
  changed: the caller gets a new exception of the same class (`Errors.RewriteErrorMessage`),
  with the first one as its `InnerException` and with its `Data`.
  - Only an error of Playwright gets the name (`Errors.IsPlaywrightError`):
    `PlaywrightException`, `TimeoutException`, `TargetClosedException`,
    `PlaywrightAssertionException` and `ValidationException`. An exception of another class,
    an `ArgumentException` of a check or an exception of user code, keeps its class and its
    message.
  - Library code that looks at a message does so inside the call, before the name is there.
  - The stack is not rewritten: a .NET stack trace has the frames of the library.
- **The call log** is appended to the message as `\nCall log:\n...`, in `Errors.ParseError`.
  `error.log` and `error.details` of upstream are `Exception.Data[Connection.LogDataKey]` (a
  `string[]`, under `playwright.log`) and `Exception.Data[Connection.ErrorDetailsDataKey]`
  (the JSON text of the details, under `playwright.errorDetails`), which
  `Connection.ErrorDetails()` turns into the protocol object, for example a
  `channels.FrameExpectErrorDetails`. Only a serializable value goes into `Exception.Data`:
  .NET Framework throws for any other one (#3342).
- **An exception of user code is thrown as it is**, without the log of the waiter: the action
  of `RunAndWaitForXxxAsync`, a predicate. A `PlaywrightException` or a `TimeoutException`
  that a predicate throws does get the log: upstream adds it to every error, and the waiter
  can not tell these two from its own.
- **A message names .NET members**, whether the client or the driver words it: `Use saveAs()`
  is `Use SaveAsAsync()`, `'maxRedirects' must be` is `'MaxRedirects' must be`,
  `Please use browser.newContext()` is `Please use Browser.NewContextAsync()`,
  `'browserType.launchPersistentContext` is `'BrowserType.LaunchPersistentContextAsync`.
- **A locator is printed as C# code**, in an error message, in a call log and by
  `locator.ToString()`, because the client tells the driver `sdkLanguage: "csharp"`:

  | Upstream | .NET |
  |---|---|
  | `locator('div')`, `getByText('a')` | `Locator("div")`, `GetByText("a")` |
  | `getByRole('button', { name: 'Submit' })` | `GetByRole(AriaRole.Button, new() { Name = "Submit" })` |
  | `.filter({ hasText: 'x' })` | `.Filter(new() { HasText = "x" })` |
  | `.first()`, `.contentFrame()` | `.First`, `.ContentFrame` |
  | `.or(...)`, `.and(...)` | `.Or(...)`, `.And(...)` |
  | `frameLocator().locator('a')` | `FrameLocator().Locator("a")` |

  A string of the locator is in double quotes: a `'` in it has no backslash, a `"` has one.
  `waiting for locator('div') to be visible` is `waiting for Locator("div") to be visible`.
  Only a locator that the driver prints as code changes: `frameLocator()` as a word of a
  message (`frameLocator() matched elements in multiple frames`), the action titles of a trace
  (`Click locator('button')`) and the tooltip of `locator.highlight()` keep the JavaScript
  form.
- **A message of Node.js is a message of the runtime**: a missing file is a
  `FileNotFoundException` with its own text, `Could not find file`, not
  `ENOENT: no such file or directory`.
- **A stack trace has the frames of the library.** Nothing rewrites it.

## 10. Stack traces and the API zone

- **The location of a call** is taken in `ClientStackTrace.CaptureLibraryStackTrace` from
  `System.Diagnostics.StackTrace`: the frames that have a file name and whose method is not
  in `Microsoft.Playwright`, `.Impl` or `.Protocol` (`IsPlaywrightInternalNamespace`). It
  needs the PDB of the user's assembly. `.Protocol` is in the list because the methods of a
  generated channel are on the stack of a call that is not wrapped; a new namespace for
  library code has to be added too. A frame has no function name.
- **`[MethodImpl(MethodImplOptions.NoInlining)]` is on every public async method** of
  `Impl/`, so that the frame of the caller is there. A ported public async method keeps it. A
  synchronous method captures no stack and needs none.
- **The stack is captured before the hop** to the dispatcher thread, in `WrapApiCallAsync`
  and `RunOnDispatcherAsync`.
- **The zone is an `AsyncLocal<ApiZone?>`** on the dispatcher, shared by connections that
  share the dispatcher. `emptyZone.run()` around the send has no counterpart: the message
  goes to another process. The `apiName` is `Page.ClickAsync`, from the stack as upstream. It
  is in the log of `DEBUG=pw:api`, in the instrumentation and in front of the message of an
  error (section 9).
- **Tracing** sends the frames with `LocalUtils.AddStackToTracingNoReplyAsync` while
  `Connection._tracingCount` is above zero.

## 11. The connection, the driver and the transport

- **The driver is another process.** `Playwright.CreateAsync()` (`API/Playwright.cs`) starts
  Node.js with `package/cli.js run-driver`, talks over its stdin and stdout
  (`Impl/DotNet/StdIOTransport.cs`, length-prefixed JSON) and connects the transport to the
  `Connection`. There is no in-process connection, so `toImpl`, `useRawBuffers`, the `buffer`
  mode of the binary validator and the `headers` of a connection have no use.
- **Every `CreateAsync` is a new driver** and a new connection. The NUnit, MSTest and xUnit
  packages keep one per test process.
- **The driver is found** next to the assembly in `.playwright/`, or under
  `PLAYWRIGHT_DRIVER_SEARCH_PATH` (`Impl/DotNet/Driver.cs`). The client sets
  `PW_LANG_NAME=csharp` and `PW_LANG_NAME_VERSION`.
- **Node.js is not in the package.** `playwright.ps1 install` and `install-deps` download the
  release in the `NODE_VERSION` file for the platform of the process, check its SHA-256
  against the `NODE_SHA256` file and put it in the directory of the browsers,
  `node-v<version>-<platform>/`
  (`Impl/DotNet/NodeInstaller.cs`, `Program.InstallNode`). `install driver` downloads only
  that: `driver` is not passed to the driver. No other command downloads.
  `PLAYWRIGHT_NODEJS_PATH` names another Node.js, and then nothing is downloaded.
  `CreateAsync` does not download: without Node.js it throws with the command to run.
- **`sdkLanguage` is `csharp`** in `initialize`, in `asLocatorDescription` and where a
  locator is turned into a selector for an error.
- **`Connection.Dispatch(message)` is upstream `dispatch()`**, and runs on the dispatcher
  thread. `Connection.PostMessage(message)` is what the transport calls: it reads and parses
  on the thread pool and posts each message. Writes go through a queue (`TaskQueue`) and are
  not awaited by the caller.
- **`BrowserType.ConnectAsync`** asks `LocalUtils` for a `JsonPipe` and makes a second
  `Connection` over it (`Connect.cs`). `JsonPipe` has no events of its own, as upstream:
  `Connect.cs` listens to the `channels.JsonPipeChannel` that `LocalUtils` returns. The second
  connection gets its messages in an event of the first one, on the dispatcher thread that
  the two share, and dispatches them there. It closes when the first connection closes: the
  driver is another process and can go away with the pipe open.
- **A browser of the connection to the driver is disconnected when that connection closes**:
  `IsConnected` is false and `Disconnected` fires after `Playwright.Dispose()` or when the
  driver exits (#3285). A browser of `ConnectAsync()` is as upstream.
- **`Selectors` gets the `Playwright` object in its constructor**, which upstream does not
  need: it is not a channel owner, and `RegisterAsync` and `SetTestIdAttribute` need the
  dispatcher.
- **The objects that the driver creates for Android and Electron** get a
  `DummyChannelOwner`: the initializer of `Playwright` has their channels, and its validation
  needs them to exist.
- **`DEBUG`** is read once per connection, and matched as the `debug` package does:
  `pw:channel:send` and `pw:channel:recv` print the raw messages, `pw:api` the calls, and
  `pw:*` and `*` all of them. `PWAPI_TO_STDOUT` moves the log of the driver from stderr to
  stdout. **`PWDEBUG`** makes the default timeouts 0, as upstream.

## 12. The assertions

Upstream has the matchers in the test runner, `packages/playwright/src/matchers/`. In .NET
they are part of the client: `Assertions.Expect(...)` in `API/Assertions.cs`, and
`LocatorAssertions`, `PageAssertions`, `APIResponseAssertions`, `FunctionAssertions` over
`AssertionsBase`, in `Impl/Matchers/`.

- **A matcher is `CallMatcherAsStepAsync(name, info, state => ...)` around the upstream
  body.** It calls `Frame.ExpectAsync`.
- **The message of a failure has the layout of `matcherHint.ts`**, in the .NET form:
  - It names the .NET call. `expect(locator).not.toHaveText(expected) failed` is
    `Expect(locator).Not.ToHaveTextAsync(expected) failed`, `toBeChecked({ checked: false })` is
    `ToBeCheckedAsync(new() { Checked = false })`, and in the call log `Expect "not toHaveText"`
    is `Expect "Not.ToHaveTextAsync"`.
  - The `Locator:`, `Expected:`, `Received:` and `Timeout:` lines are the lines of upstream, and
    a scalar is printed as upstream prints it: `"hey"`, `/ex2/`, `1`, `true`. A value that is
    `undefined` in the page is `null`.
  - No diff is printed. Where upstream prints one (two arrays, two objects, two strings of
    several lines), the `Expected:` and `Received:` lines have the two values.
- **A value in a message is printed as its JavaScript value, on one line** (`MatcherUtils.cs`):
  a scalar as `pretty-format` prints it, an array as `["R", "G"]`, an object as `{"a": 1}`.
  `pretty-format` itself is not ported: no limit on the number of items, no sorting of the
  keys, no dots for trailing spaces.
- **The default timeout** is 5 seconds, in a static field, changed with
  `Assertions.SetDefaultExpectTimeout`. `ToPassAsync` has its own.
- **Every attempt of `ToPassAsync()` runs on the thread pool**, through
  `FunctionAssertions.AttemptRunner`, the function that runs one attempt.
- **`AssertionsBase` and `FunctionAssertions` are internal.** The NUnit, MSTest and xUnit
  packages call `AssertionsBase.SetDefaultTimeout()`, and the NUnit package sets
  `FunctionAssertions.AttemptRunner`, through the `InternalsVisibleTo` items of
  `Playwright.csproj`.
- **Not ported**: `toHaveURL` with a predicate, snapshots and screenshots, steps, `soft`,
  `poll`, the aria snapshot files.

## 13. What is not ported

- Android, Electron, coverage, `request.serviceWorker()`, the `exposeFunctions` option of
  evaluate (with `serializeArgumentWithCallbacks` and `assertEvaluateOptions`), the `logger`
  option, and everything else that only a member reaches that the .NET API does not have.
- `eventEmitter.ts` (section 6) and `types.ts`: the options are the classes of the API.
- `selectorParser.ts` and `locatorGenerators.ts`. The client only builds selectors.
  `Locator.Description` reads the part that `Describe()` added from the end of the selector
  with a regular expression, and `kAnyFrameSelector` is `FrameLocator.AnyFrameSelector`.
- `multimap.ts`: `RawHeaders` keeps its headers in an `ILookup`.
- `rtti.ts` and `assert.ts` (sections 7 and 9), `zones.ts` and the capture functions of
  `stackTrace.ts` (section 10), `abortSignal.ts` (section 5), `utilityScriptSerializers.ts`
  (it serves `exposeFunctions`) and `ascii.ts`.
- Cancellation (section 5), and what only an in-process connection uses (section 11).
- What only the test runner uses: `_defaultLaunchOptions`, `_defaultContextTimeout` and
  `_defaultContextNavigationTimeout` of `Playwright` with the merges that read them,
  `_allContexts()`, `_allPages()`, `BrowserType._contexts`, and the properties of a matcher
  result other than `message` and `pass`.

## 14. The language and the platform

- **`netstandard2.0`, C# 12.** No default interface members, so an overload is a member of
  the interface and of the class. `init` and `required` need polyfill attributes
  (`Impl/DotNet/RequiredMemberAttribute.cs` and the two next to it; there is none for `init`).
  `System.Text.Json` 6 and `Microsoft.Bcl.AsyncInterfaces` are packages.
- **Warnings are errors**, with StyleCop, Roslynator, the .NET analyzers and the threading
  analyzers on. `VSTHRD200` (the `Async` suffix) is an error. A private field starts with an
  underscore. `dotnet format` rewrites a blocking call into an `Async` one unless it is under
  `#pragma warning disable VSTHRD002`.
- **Culture.** A number in a string is formatted and parsed with
  `CultureInfo.InvariantCulture`; JavaScript has no current culture, .NET does. The same for
  `ToUpper`, `ToLower` and comparisons: use the invariant or ordinal form.
- **Strings.** `text.replace('a', 'b')` replaces the first match, `string.Replace` all of
  them. `substring(start, end)` takes an end, `Substring(start, length)` a length.
  `` `${value}` `` of a boolean is `true`, of a C# `bool` it is `True`.
- **`undefined` and `null`.** C# has one. In the params `null` is "not set" and is not sent.
  Where upstream tells the two apart (`options.timeout === undefined`, `viewport: null`),
  .NET has a sentinel or a second member.
- **Truthiness.** `if (x)` on a string, a number or an array is a null check and an
  emptiness check, and `x || y` is not `x ?? y` for `0` and `""`.
- **Numbers.** A JavaScript number is a `double`. Integer division, overflow and `int` to
  `double` conversions appear where upstream has none.
- **Files.** `fs.promises` is `File.*Async` where the target framework has it, and on
  `netstandard2.0` much of it is synchronous. A file is read and written with the synchronous
  `File` methods where the result does not have to be awaited, and with a stream copy where
  it is large. After file I/O the code is off the dispatcher thread: switch back. Paths go
  through `Path.Combine` and `Path.GetFullPath`.
- **Reflection** is in the value conversion, in the bindings, in the route handlers and in
  `Waiter`. The generated validators use none.

## 15. Tests

[tests.md](tests.md) has the rules of the ports of the upstream tests,
`src/Playwright.Tests/{Page,Library}`: its section 4 lists how a statement of an upstream test
reads in .NET.

The upstream tests cover what the port has in common with upstream. When the port does
something of its own that a .NET caller can see, and that matters, no upstream test covers it:
add a test to `src/Playwright.Tests/DotNet/`, in the same change. Such a difference is:

- an overload, an option or a member that only the .NET API has: the twin of
  `EvaluateAsync<T>` without the type argument, `StorageStatePath` next to `StorageState`;
- a .NET value that crosses to the page or comes back from it: a `Guid`, a dictionary, a
  class of the caller;
- the thread that user code runs on, and what it may do there (section 4);
- the class of an exception, or a check of the arguments that upstream leaves to TypeScript;
- code that has no upstream file: the dispatcher, the transport, the driver process.

A plain rename, or a difference that a ported test already shows through a `// .NET:` mark,
needs no test of its own. A regression test for a bug that only the port has goes to `DotNet/`
too.

`DotNet/` has the tests that are not ports, on the harness of the ports
(`src/Playwright.Tests/Fixtures/`): a test that only .NET has, and a test that upstream has
outside of `tests/page` and `tests/library` (`tests/playwright-test/expect-to-pass.spec.ts`),
which the registry of the upstream tests does not list. The rules of a line-by-line port do
not bind them:

- The class is in the namespace `Microsoft.Playwright.Tests.DotNet`, in a file named as the
  port of the upstream file that owns the feature: a test of `page.fill()` is in
  `DotNet/PageFillTests.cs`. It derives from `UpstreamPageTest` or `UpstreamBrowserTest` and
  uses the fixtures and the helpers of sections 2 to 4 of [tests.md](tests.md).
- The test has `[DotNetTest]` in place of `[UpstreamTest]`, without a title: the name of the
  method says what it tests. `UpstreamRegistryTests` checks the namespace.
- A test of the library that needs no driver, no browser and no server (`DispatcherTests.cs`,
  `ProtocolValidatorTests.cs`) is a class without a base class. `[DotNetTest]` gives it the
  timeout and the retries all the same.
- The harness does not check for the exception of a task that nobody awaited: a test that
  must leave no exception of a task unobserved subscribes to
  `TaskScheduler.UnobservedTaskException` and collects the garbage itself, as
  `ShouldNotThrowOnConcurrentRequest` in `BrowsercontextRouteTests.cs` does.
- A regression test has `// See <url>` on the line above the attribute.
- `--filter "FullyQualifiedName~Microsoft.Playwright.Tests.DotNet."` runs them.

Run the test classes of the file that changed, with `--filter`, and `ThreadingModelTests` and
`DispatcherTests` after a change to the base classes. The whole suite is for the point where
a change is ready for a PR.
