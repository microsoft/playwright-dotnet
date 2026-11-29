# Porting the upstream client: what is .NET-specific

Read this before you port code from `packages/playwright-core/src/client/` in
`microsoft/playwright` into `src/Playwright/Impl/`, for a roll or for a fix. It lists what
the client does because it is .NET. Each item is a place where a faithful copy of the
TypeScript goes wrong, or where there is no TypeScript to copy.
[decisions.md](../decisions.md) has the layout and the naming rules of the port.

## 1. Threading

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
  field, or a copy-on-write list (`Helpers/CopyOnWrite.cs`) for `Pages`, `Frames`,
  `ChildFrames`, `Workers`, `Contexts`. An upstream `this._pages.add(page)` on such a list is
  `CopyOnWrite.Add`.
- **State is asserted.** `Dispatcher.AssertCurrent()` sits in `ChannelOwner` and `Connection`,
  where every call and every message passes, and fails in Debug builds, which the tests run.
- **A connection made by `BrowserType.ConnectAsync` shares the dispatcher** of the connection
  that owns its pipe: `new Connection(localUtils, parentConnection._instrumentation, parentConnection.Dispatcher)`
  in `Connect.cs`.
- `ThreadingModelTests.cs` and `DispatcherTests.cs` pin all of this. Run them after a change
  to the base classes.

## 2. Promises and tasks

- **No cancellation.** The .NET API takes no `CancellationToken` anywhere, so there is no
  `signal` option and `TimeoutOptions.Signal` is always `null`. The `AbortError` paths of
  upstream have no caller.
- **`ConfigureAwait(false)` on every await** in the library, and `TaskScheduler.Default` for
  `ContinueWith`.
- **`promise.catch(() => {})` is `task.IgnoreException()`** (`Helpers/TaskHelper.cs`). A task
  that fails unobserved is otherwise reported by the runtime. `Connection` does the same for
  the calls that it fails when it closes.
- **A method that upstream leaves unawaited** stays unawaited, with `IgnoreException()`:
  `__waitInfo__`, `updateSubscription`, the sends of `WebSocketRoute`, the auto-dismissal of a
  dialog.
- **A synchronous member that sends** is fire-and-forget: `IWebSocketRoute.Send` returns
  `void`.
- **`Promise.all` is `Task.WhenAll`, `Promise.race` is `Task.WhenAny`.** `WhenAll` waits for
  all tasks before it fails; where upstream relies on `Promise.all` failing at once, that
  needs care. After `WhenAny` over a timer the code is on a pool thread: switch back.
- **A timeout on the client** is `TaskHelper.WithTimeout` or `Task.Delay`, and it throws
  `System.TimeoutException` unless told otherwise: pass the factory for the Playwright
  `TimeoutException`.
- **`DisposeAsync` returns `ValueTask`**, the rest of the API `Task`. `IPage`, `IBrowser`,
  `IBrowserContext`, `IJSHandle`, `IAPIRequestContext`, `IAPIResponse` and `ICDPSession` are
  `IAsyncDisposable`, and dispose is close. `IPlaywright` is `IDisposable`: it closes the
  connection and with it the driver.
- **`Locator.ToString()` blocks on a driver call** (`asLocatorDescription`), because
  `ToString` is synchronous. On the dispatcher thread it returns `Locator@selector` instead,
  and it caches the answer. It is the one sync-over-async call in the library.
- **An exception in user code inside a message** (an event handler that throws) closes the
  connection. A binding that throws rejects the call in the page.

## 3. Events

- **The API has C# events, not an emitter**: `event EventHandler<IRequest> Request`, raised as
  `Request?.Invoke(this, request)`. There is no `on`, `once`, `off`, `emit`, `listenerCount`
  or `waitForEvent(name)` in the API.
- **Events that the server sends only on request** (`console`, `dialog`, `dialogClosed`,
  `request`, `response`, `requestFinished`, `requestFailed` and `fileChooser` on a page, most
  of them on a context too, `console` on a worker) have custom `add` and `remove` accessors that call
  `ChannelOwner.UpdateEventHandler`. It swaps the handler list atomically on the caller's
  thread, and the dispatcher thread sends `updateSubscription` from the list as it is when it
  runs. This is `_setEventToSubscriptionMapping` plus the `on`/`off` overrides of
  `channelOwner.ts`.
- **A wait is a method per event**: `WaitForPopupAsync(options)` and
  `RunAndWaitForPopupAsync(action, options)`, with the predicate and the timeout in the
  options. `WaitForRequestAsync` and `WaitForResponseAsync` have overloads for a string, a
  `Regex` and a predicate.
- **`Waiter` finds the event by its .NET name with reflection** (`GetType().GetEvent(name)`)
  and subscribes an `EventHandler<T>`. The names are in `Events.cs`, as `PlaywrightEvent<T>`.
- **The name of an event in a message is the .NET name**: `Timeout 30000ms exceeded while
  waiting for event "Request"`, and the trace title `Wait for event "Console"`.
- **`PageError` and `WebError` carry a string**, the stack of the error or `name: message`,
  not an error object.

## 4. The shape of the API

The interfaces in `API/Generated/` are generated from the upstream docs by
`utils/generateDotnetApi.js`, the ones in `API/Supplements/` are written by hand, and the
classes of `Impl/` implement both. The public API is frozen: package validation compares it
with the 1.52.0 baseline (`CompatibilitySuppressions.xml`). A port changes what is `internal`
and nothing else.

- **Names.** `goto` is `GotoAsync`. A getter without arguments is a property: `page.url()` is
  `Url`, `context.pages()` is `Pages`, `locator.first()` is `First`. `$`, `$$`, `$eval` and
  `$$eval` are `QuerySelectorAsync`, `QuerySelectorAllAsync`, `EvalOnSelectorAsync` and
  `EvalOnSelectorAllAsync`.
- **Options are a class per method**: `PageClickOptions`, `FrameClickOptions`,
  `LocatorClickOptions` are three classes. Where upstream passes `options` on
  (`page.click` to `frame.click`), .NET makes the other class property by property. Each has a
  copy constructor.
- **Nothing spreads into the params.** `{ selector, ...options }` is every property written
  out, with its conversion. A property that the port forgets is not sent and nothing fails:
  compare with the scheme of the params, not with the old dictionary.
- **A union is several members.** `string|RegExp|function` is three overloads
  (`RouteAsync(string | Regex | Func<string, bool>)`) or three properties of an options class
  (`UrlString`, `UrlRegex`, `UrlFunc`; `NameString`, `NameRegex`; `HasTextString`,
  `HasTextRegex`; `DataString`, `DataByte`, `DataObject`). An upstream `isString(x)` or
  `isRegExp(x)` is a check of which one is set.
- **Nested options are flat.** `recordVideo: { dir, size }` is `RecordVideoDir` and
  `RecordVideoSize`; `recordHar` is `RecordHarPath`, `RecordHarContent`, `RecordHarMode`,
  `RecordHarOmitContent` and `RecordHarUrlFilter*`.
- **`ViewportSize.NoViewport`** stands for `viewport: null`. It is a size with a width of
  `-1`, and the client sends `noDefaultViewport: true` for it. A C# `null` is the default
  viewport.
- **A storage state is a JSON string** (`StorageState`) or a file (`StorageStatePath`), and
  `StorageStateAsync` returns the string.
- **Enums.** A string union is a C# enum with `[EnumMember]` values, turned into its string
  with `ToValueString()`. The params take the string.
- **Numbers.** `[float]` of the docs is a 32-bit `float` in the .NET API (265 members, 194
  of them timeouts), because `utils/generateDotnetApi.js` has no mapping for it and the name
  is a C# keyword. Java maps it to `double` and Python to its 64-bit `float`, so .NET is the
  only port that narrows. The API keeps `float` for now. The params have `double`.
  - On the way out, `System.Text.Json` writes a `float` as its shortest text today: `0.1f`
    goes out as `0.1`. A cast to `double` makes it `0.10000000149011612`. Convert through the
    text of the `float`, in one helper, to keep what the driver gets.
  - On the way in, a value that the driver sends loses what a `float` can not hold. Small
    numbers are fine. A time since 1970 is not: `ConsoleMessage.Timestamp` and
    `RequestTimingResult.StartTime` (milliseconds) are off by up to 65 seconds, and
    `Cookie.Expires` (seconds) by up to 64. Only a change of the public type fixes that.
  - A timeout that a client-side wait uses is converted with `Convert.ToInt32`.
- **`Regex`** goes as a source and flags (`GetSourceAndFlags`). Only `i`, `m` and `s` exist
  as `RegexOptions`; any other option throws. A pattern is used as written: .NET and
  JavaScript regular expressions differ, and the driver runs the JavaScript one.
- **Other types.** `Buffer` is `byte[]`. `Date` is `DateTime`. `URL` is a `string`.
  `Readable` is `System.IO.Stream` (`ReadableStreamImpl` over the `Stream` channel, read-only, async
  only). `Map` is `Dictionary`. A returned array is `IReadOnlyList<T>`, an argument is
  `IEnumerable<T>`. Headers are `Dictionary<string, string>` on a request or a response and
  `IEnumerable<KeyValuePair<string, string>>` elsewhere.
- **A function is never an argument.** `EvaluateAsync` takes the text of an expression and
  one argument. `AddInitScriptAsync` takes a script or a path, `Selectors.RegisterAsync` a
  script or a path, `WaitForFunctionAsync` an expression. So `isFunction` is not sent (the
  driver decides), and `typeof pageFunction === 'function'` branches have no port.
- **`EvaluateAsync` without a type argument returns `JsonElement?`**, as do
  `EvalOnSelectorAsync`, `EvalOnSelectorAllAsync`, `Response.JsonAsync` and
  `CDPSession.SendAsync`. With a type argument, see "Values" below.
- **Bindings are delegates.** `ExposeBindingAsync` and `ExposeFunctionAsync` have generic
  overloads for up to four arguments. `BindingCall.CallAsync` reads the parameters of the
  delegate by reflection, converts each argument to the type of its parameter, calls
  `DynamicInvoke`, and awaits the result if it is a `Task`. The first parameter of a binding
  is a `BindingSource`.
- **A route handler takes the route only**, as `Action<IRoute>` or `Func<IRoute, Task>`,
  called with `DynamicInvoke`. The request is `route.Request`. `Request.Failure` is the error
  text. `PostData` of `ContinueAsync` and `FallbackAsync` is `byte[]`.
- **Not in .NET**: Android, Electron, coverage, the `logger` option, `exposeFunctions` of
  evaluate, `request.serviceWorker()`. Before porting a member, look for it in
  `API/Generated/`; code that only an absent member reaches is left out.
- **`IPlaywright`** has an indexer by browser name (`playwright["chromium"]`), and `Devices`
  is a dictionary of `BrowserNewContextOptions` built from the device descriptors of
  `LocalUtils`.
- **Obsolete members stay.** `Impl/` has 43 `CS0612`/`CS0618` suppressions around options
  such as `NoWaitAfter`: the port still reads and sends them.

## 5. Values that cross to the page

`serializers.ts` is ported in `Impl/Protocol/Serializers.cs`, but both of its ends are
.NET-specific and have no upstream text. The walk of a .NET value is in that file, and the
conversion of a result to the type argument is in `Impl/DotNet/ValueConverter.cs`.

- **To the page.** A `null` is `{ v: 'null' }`: .NET has no `undefined`. An enum is its
  number. `int`, `long`, `short`, `decimal` and `double` are `n`. `DateTime` is `d` in the
  round-trip format, `Uri` is `u`, `BigInteger` is `bi`, `Guid` is a string, an exception is
  `e`, a `Regex` is `r`. An `ExpandoObject` and an `IDictionary` with string keys are
  objects, any other `IEnumerable` is an array, a `ChannelOwner` is a handle, and anything
  else is an object of its public properties (`TypeDescriptor.GetProperties`), which is how
  an anonymous object works. Order matters: a string is an `IEnumerable`, a dictionary too.
- **Cycles** are tracked by reference, in a dictionary with a reference comparer.
- **From the page.** The value is first an `ExpandoObject`, `object[]`, `double`, `string`,
  `bool`, `DateTime`, `Uri`, `BigInteger`, `Regex` or an array of numbers for a typed array;
  `undefined` and `null` are both `null`. Then it is converted to the type argument:
  `object` and `ExpandoObject` get it as it is, `JsonElement` gets it serialized, and any
  other type is filled by reflection: properties and public fields matched without regard to
  case, dictionaries by their generic arguments, arrays by element. A type without a
  parameterless constructor throws `Return type mismatch`.
- **A number is a `double`** until the type argument says otherwise, and the conversion is
  where `EvaluateAsync<int>` gets its `int`.

## 6. Errors

- **Classes.** `Error` is `PlaywrightException`, `TimeoutError` is
  `Microsoft.Playwright.TimeoutException`, `TargetClosedError` is `TargetClosedException`, a
  failed assertion is `PlaywrightAssertionException`. `isTargetClosedError(e)` is
  `e is TargetClosedException`. A wrong argument that the client finds is an
  `ArgumentException`.
- **No name of the call in the message.** Upstream prefixes `page.click: `; .NET does not.
  The tests mark this with `[LocalFixme]`. Do not add it while porting a method: it changes
  the message of every error, and is a decision of its own.
- **The call log** is appended to the message as `\nCall log:\n...`. The raw log and the
  error details of the protocol are in `Exception.Data` under `playwright.log` and
  `playwright.errorDetails`.
- **A message names .NET members**: `Use SaveAsAsync()`, `'MaxRedirects' must be`,
  `Browser.NewContextAsync()`. A locator in a message is C# code, `Locator("div")`, because
  the client tells the driver `sdkLanguage: "csharp"`.
- **A message of Node.js is a message of the runtime**: a missing file is a
  `FileNotFoundException` with its own text, not `ENOENT`.
- **A stack trace has the frames of the library.** Nothing rewrites it.

## 7. Stack traces and the API zone

- **The location of a call** is taken in `ClientStackTrace.CaptureLibraryStackTrace` from
  `System.Diagnostics.StackTrace`: the frames that have a file name and whose method is not
  in `Microsoft.Playwright`, `.Impl`, `.Helpers` or `.Protocol`
  (`IsPlaywrightInternalNamespace`). It needs the
  PDB of the user's assembly. `.Protocol` is in the list because the methods of a generated
  channel are on the stack of a call that is not wrapped; a new namespace for library code
  has to be added too.
- **`[MethodImpl(MethodImplOptions.NoInlining)]` is on every public method** of `Impl/`,
  so that the frame of the caller is there. A ported public method keeps it.
- **The stack is captured before the hop** to the dispatcher thread, in `WrapApiCallAsync`.
- **The zone is an `AsyncLocal<ApiZone?>`** on the dispatcher, shared by connections that
  share the dispatcher. The `apiName` is `Page.ClickAsync`, from the stack as upstream. It is in
  the log of `DEBUG=pw:api`, not in the message of an error.
- **Tracing** sends the frames with `LocalUtils.AddStackToTracingNoReplyAsync` while
  `Connection._tracingCount` is above zero.

## 8. The driver and the transport

- **The driver is another process.** `Playwright.CreateAsync()` starts the bundled Node.js
  with `package/cli.js run-driver` and talks over its stdin and stdout
  (`Impl/DotNet/StdIOTransport.cs`, length-prefixed JSON). There is no in-process connection,
  so `toImpl`, `useRawBuffers` and the `buffer` mode of the binary validator have no use.
- **Every `CreateAsync` is a new driver** and a new connection. The NUnit, MSTest and xUnit
  packages keep one per test process.
- **The driver is found** next to the assembly in `.playwright/`, or under
  `PLAYWRIGHT_DRIVER_SEARCH_PATH`; `PLAYWRIGHT_NODEJS_PATH` names another Node.js. The client
  sets `PW_LANG_NAME=csharp` and `PW_LANG_NAME_VERSION`.
- **`sdkLanguage` is `csharp`** in `initialize`, in `asLocatorDescription` and where a
  locator is turned into a selector for an error.
- **The transport reads and parses on the thread pool** and posts each message to the
  dispatcher. Writes go through a queue (`TaskQueue`) and are not awaited by the caller.
- **`DEBUG`** is read once per connection. `pw:channel:send` and `pw:channel:recv` print the
  raw messages. `PWAPI_TO_STDOUT` moves the log of the driver from stderr to stdout.
- **`BrowserType.ConnectAsync`** asks `LocalUtils` for a `JsonPipe`, makes a second
  `Connection` over it and emulates the close events of the browser when the pipe closes.

## 9. The assertions

Upstream has the matchers in the test runner, `packages/playwright/src/matchers/`. In .NET
they are part of the client: `Assertions.Expect(...)` and `LocatorAssertions`,
`PageAssertions`, `APIResponseAssertions`, `FunctionAssertions` over `AssertionsBase`, in
`Impl/Matchers/`.

- They call `Frame.ExpectAsync` and word the failure with the layout of `matcherHint.ts`, in
  the .NET form that `src/Playwright.Tests/AGENTS.md` describes. The first line names the
  .NET call, and the `Expected:` and `Received:` lines have the two values where upstream
  prints a diff.
- The default timeout is 5 seconds, in a static field, changed with
  `Assertions.SetDefaultExpectTimeout`. `ToPassAsync` has its own.
- They are an exception to "every file has an upstream file in `client/`": their upstream
  is `packages/playwright/src/matchers/`.

## 10. The language and the platform

- **`netstandard2.0`, C# 12.** No default interface members, so an overload is a member of
  the interface and of the class. `init` and `required` need polyfill attributes
  (`Helpers/RequiredMemberAttribute.cs` and the two next to it; there is none for `init`).
  `System.Text.Json` 6 and `Microsoft.Bcl.AsyncInterfaces` are packages.
- **Warnings are errors**, with StyleCop, Roslynator, the .NET analyzers and the threading
  analyzers on. `VSTHRD200` (the `Async` suffix) is an error. A private field starts with an
  underscore. The first type of a file gives the file its name. `dotnet format` rewrites a
  blocking call into an `Async` one unless it is under `#pragma warning disable VSTHRD002`.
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
  `netstandard2.0` much of it is synchronous. After file I/O the code is off the dispatcher
  thread: switch back. Paths go through `Path.Combine` and `Path.GetFullPath`.
- **Reflection** is in the value conversion, in the bindings, in the route handlers and in
  `Waiter`. The generated validators use none.

## 11. Tests

`src/Playwright.Tests/AGENTS.md` has the rules of the test ports, and its section 4 lists how
a statement of an upstream test reads in .NET. The same table tells the port of the client
what a .NET caller expects.
