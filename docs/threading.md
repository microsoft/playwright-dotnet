# Threading model

The JS client runs on one event loop: a driver message is handled synchronously, and the promise continuations it resolves run as microtasks before the next message. Library code between two awaits can therefore check a state and subscribe to an event without anything happening in between. The .NET client keeps the JS method bodies, so it restores that property with one **dispatcher thread** per connection (`src/Playwright/Impl/DotNet/Dispatcher.cs`).

## How it works

- **One thread, one item at a time.** The dispatcher thread runs driver messages (`Connection.Dispatch`) and all library code. The transport reads and parses on the thread pool, and `Connection.PostMessage` posts each message to the dispatcher. A connection that `BrowserType.ConnectAsync` creates shares the dispatcher of the connection that owns its pipe.
- **API calls hop on and off.** A public call reaches the dispatcher thread in one of three ways: a channel call (`_channel.ClickAsync(...)`, which goes through `WrapApiCallAsync`), `ChannelOwner.WrapApiCallAsync` around a body, or `ChannelOwner.RunOnDispatcherAsync` around a body. Each runs on the dispatcher thread and returns the result on the thread pool (`ChannelOwner.HopAsync`). The caller's continuation never runs on the dispatcher thread, and a `SynchronizationContext` that the caller captured is honored as with any other `Task`.
- **A call inside a call stays.** The API zone (`Connection.ApiZone`, an `AsyncLocal` of the dispatcher) is set while the body of a call runs. A call that finds it on the dispatcher thread runs inline, without a hop, and the code after it stays on the dispatcher thread. A call that a handler makes from the dispatcher thread has no zone: it starts inline, so that what it sends is ordered with the synchronous code of the handler, and it returns on the thread pool like any outermost call.
- **Microtasks.** A `TaskCompletionSource` that library code awaits is completed with `Dispatcher.Complete` or `Dispatcher.Fail`: after the current item, before the next one. `ManualPromise` does that. The awaiting code continues inline on the dispatcher thread, because every library `await` uses `ConfigureAwait(false)` and the thread has no `SynchronizationContext`: the dispatcher drops one that user code installed there. So a call resumes once the message that completed it has been handled in full: `Page.Load` has fired when `WaitForLoadStateAsync` returns.
- **Event accessors update a snapshot.** `+=` and `-=` run on the caller's thread and replace the handler list atomically, so the dispatcher thread raises either the old list or the new one. An event that the server sends only while somebody listens has accessors that call `ChannelOwner.UpdateEventHandler`: it swaps the list, counts the handlers, and has the dispatcher thread tell the server (`UpdateSubscription`). The dispatcher thread reads the count as it is when it runs, and sends only a change.
- **Getters read snapshots.** Synchronous getters run on the caller's thread. Scalars (`Url`, `IsClosed`) are single reads. Lists (`Pages`, `Frames`, `ChildFrames`, `Workers`, `ServiceWorkers`, `Contexts`) are copy-on-write through `Impl/DotNet/CopyOnWrite.cs`: a published list is never mutated.
- **After the connection closes, the thread is gone.** The connection that made the dispatcher disposes it when it closes. The thread runs what is queued and exits, and work that is posted later runs on the thread pool, so that nothing waits forever. No state is left to protect by then, and `AssertCurrent` passes.

Where user code runs:

| User code | Thread |
|---|---|
| Event handler, route handler, WebSocket route handler, binding, locator handler: the synchronous part | dispatcher |
| The same handler after it awaited a Playwright call or anything else | thread pool |
| Predicate of a wait (`WaitForRequestAsync(r => ...)`, `WaitForURLAsync(url => ...)`) | dispatcher |
| Action of `RunAndWaitFor*Async` | thread pool |
| Callback of `Expect(callback).ToPassAsync()`, every attempt | thread pool |
| Code after `await` of any Playwright call | thread pool, or the caller's `SynchronizationContext` |

## Rules of thumb

1. **Wrap public async methods.** A public async method is either one channel call (`_channel.ClickAsync(...)`) plus the reading of its result, or its whole body is inside `WrapApiCallAsync(async () => ...)` where upstream has `@apiCall` or `_wrapApiCall`, or inside `RunOnDispatcherAsync(async () => ...)` where upstream has no wrap. `RunOnDispatcherAsync` is the hop alone: it makes no API zone, and every channel call of its body is an API call of its own, as upstream. Private helpers that a public method delegates to are wrapped as well; a nested wrap is inline and free. Put the wrap on the signature line and keep the body at the indentation of a method body, so that wrapping a method does not re-indent it:

   ```csharp
   public Task CloseAsync(PageCloseOptions? options = default) => RunOnDispatcherAsync(async () =>
   {
       ...
   });
   ```
2. **Touch state only on the dispatcher thread.** Fields such as `_routes`, `_loadStates`, `_pages` and `_bindings` are read and written there. `Dispatcher.AssertCurrent()` sits where every call and every message passes: in `Connection.SendMessageToServerAsync`, `Connection.Dispatch` and `ChannelOwner.UpdateSubscription`. It fails in Debug builds, which is what the tests run. These do not cover code that touches state without sending anything: give it an assertion of its own.
3. **Complete through the dispatcher.** Use `Dispatcher.Complete` and `Dispatcher.Fail`, never `SetResult` or `SetException`, on a source that library code awaits. Do not create such a source with `RunContinuationsAsynchronously`.
4. **Switch back after a foreign await.** `await _connection.Dispatcher.SwitchTo()` before touching state after awaiting something that the dispatcher did not complete:
   - a user callback (put the switch in a `finally`, the callback may throw),
   - a timer or a timeout (`Task.Delay`, `Task.WhenAny` over one), file or pipe I/O,
   - a `Task` that another call started and cached,
   - any library call in a flow that a message started and that nobody awaits (`_ = OnRouteAsync(route)`, `OnBindingAsync`, `OnLocatorHandlerTriggeredAsync`). Such a flow is not inside an API call, so the calls it makes are outermost and return on the thread pool.
5. **Synchronous API never waits for the dispatcher.** It may be called from a handler that runs on it. Read a snapshot, or hand work to the dispatcher with `Dispatcher.RunOrPost`: it is ordered with the caller's other calls. `IPlaywright.Dispose()` is the exception: `Connection.CloseAndWait` returns when the connection has closed, and on the dispatcher thread the close is immediate. From another thread it waits for the dispatcher thread, so it does not return while a handler blocks that thread.
6. **Hand out copy-on-write lists.** A collection that a getter returns, or that synchronous API enumerates, is replaced with `CopyOnWrite.Add` and `CopyOnWrite.Remove`, never mutated in place.
7. **Never block the dispatcher thread.** No `.Result`, `.Wait()` or `GetAwaiter().GetResult()` on a Playwright call in library code that may run there. `Locator.ToString()` is the one place that blocks on a call, and on the dispatcher thread it returns `Locator@selector` instead.
8. **Keep `ConfigureAwait(false)` everywhere**, and pass `TaskScheduler.Default` to `ContinueWith` and `StartNew`.
9. **Clear the API zone around user code.** A call is nested, and stays on the dispatcher thread, when `Connection.ApiZone` is set. User code that runs inside the body of a call must not inherit it: its calls are calls of their own. See `Waiter.RunActionAsync` for the action of a wait, the listener of `Waiter.WaitForEvent` and `Frame.WaitForURLAsync` for a predicate, `RouteHandler.HandleAsync` for a route handler, and `Connection.Close` for the handlers of a close that a call caused.

## What users can rely on

- Events that the driver sent before a reply have been handled when the call returns.
- Blocking is safe everywhere except in the synchronous part of a handler: a synchronous wait on a Playwright call there stalls the connection until it times out.
- A handler that throws closes the connection, as before.
- The dispatcher thread starts with an empty `ExecutionContext`. The synchronous part of a handler does not see the `AsyncLocal` values, the `Activity.Current` or the NUnit `TestContext` of the code that called `Playwright.CreateAsync()`, nor of the code that subscribed. Capture what the handler needs in a variable before you subscribe.
- `+=` and `-=` on an event take effect at once, as with any C# event. After `-=` has returned, the handler is not called for an event that is raised later; only an event that is being raised on the dispatcher thread at that very moment may still reach it. An event that the server sends only on request (`Console`, `Dialog`, `Request` and the like, see "Events" in [porting.md](porting.md)) starts to come when the subscription has reached the server: subscribe before the action that causes the event, not after it has started.
- Arguments are read when the call is made or when it runs on the dispatcher thread, shortly after. Do not mutate an options object or a buffer that a call in flight still uses.

## Tests

`DotNet/DispatcherTests.cs` pins the dispatcher itself. `DotNet/ThreadingModelTests.cs` pins the rules above end to end; add a case there when a rule changes.
