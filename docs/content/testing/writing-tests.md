---
title: Writing Engine Tests
description: "Wait for Godot frames, assert signals, and clean up test state in xUnit and NUnit."
tagline: "Learn how to wait for frames, catch signals and keep tests tidy."
keywords: "Godot C# unit testing, Godot signals"
---

# Writing engine tests

To test a scene in Godot, load it yourself and advance the engine until
the behavior you want to check has happened. The fixture starts your
autoloads but skips the project's main scene.

The examples use `godot` for the fixture. Here's how to get it in each
framework.

| Framework | Fixture | Helpers namespace |
|-----------|---------|-------------------|
| xUnit | Constructor argument `godot` | `twodog.Testing.Xunit` |
| NUnit | `var godot = EngineFixture;` inside the test | `twodog.Testing.NUnit` |

## Wait for frames

When a node needs a frame to become ready, use `WaitUntilAsync`.
`Task.Delay` lets time pass without running the Godot loop.

```csharp
await godot.WaitUntilAsync(
    () => node.IsNodeReady(), timeout: TimeSpan.FromSeconds(2));
```

If you're waiting for a particular frame rather than a condition, pass
the task to `AwaitAsync`.

```csharp
async Task NextFrame() =>
    await godot.Tree.ToSignal(godot.Tree, SceneTree.SignalName.ProcessFrame);

await godot.AwaitAsync(NextFrame());
```

| Helper | Waits for |
|--------|-----------|
| `godot.WaitUntilAsync(() => condition)` | A condition to become true |
| `godot.AwaitAsync(task)` | A task to finish; returns its result or rethrows its exception |
| `signal.WaitAsync(godot)` | A recorded signal emission |
| `GodotAssert.FreedAsync(godot, node)` | A native object to be deleted |

Wait for one operation at a time. Keep Godot calls on the engine thread
after `await`. Avoid `Task.Run` and `ConfigureAwait(false)` here.

### Timeouts and cancellation

Waits time out after five seconds by default. Pass `timeout:` to change
that limit or `cancellationToken:` to stop waiting early. A timeout fails
the test, but a task you supplied can keep running. Clean it up yourself.

Canceling an xUnit session also cancels active waits. The NUnit adapter
doesn't signal the test's token when a session is canceled. Use
[`[CancelAfter]`](/configuration/nunit#microsoft-testing-platform) instead.

## Check a signal

Listen before triggering the action so you catch signals that fire
immediately. For a timer, start listening, start the timer and wait for
the timeout before checking the count.

```csharp
using var timeout = GodotAssert.ExpectSignal(timer, global::Godot.Timer.SignalName.Timeout);
timer.Start();
await timeout.WaitAsync(godot);
timeout.AssertEmitted();
```

Use `global::Godot.Timer` or add `using Timer = Godot.Timer;` at the
top of the file. This avoids conflicts with `System.Threading.Timer`
and NUnit's `Godot` compatibility property.

| Call | Meaning |
|------|---------|
| `AssertEmitted()` | Exactly one emission |
| `AssertEmitted(0)` | No emissions |
| `WaitAsync(godot, count: 2)` | Wait until at least two emissions arrive |
| `ExpectSignal<T>(source, signal)` | Record a single argument per emission in `Values` |

```csharp
using var entered = GodotAssert.ExpectSignal<Node>(parent, Node.SignalName.ChildEnteredTree);
parent.AddChild(child);
entered.AssertEmitted();
var receivedChild = entered.Values[0];
```

Check the count explicitly. Disposing an expectation disconnects the
listener without checking the count. Timeout and cancellation also
disconnect it. If the source is freed before the signal arrives, the
wait fails.

For a signal with multiple arguments, connect a typed callable and use
`WaitUntilAsync` to wait for the result.

## Clean up native objects

Free nodes in a `finally` block so cleanup runs even if an assertion fails.
Disposing the C# wrapper leaves the native node alive. Dispose resources
and signal expectations with `using`.

If the game calls `QueueFree()`, deletion happens later. Wait for
`FreedAsync` before checking that the node is gone.

```csharp
node.QueueFree();
await GodotAssert.FreedAsync(godot, node);
```

::: tip Tree exit and deletion are separate
`TreeExiting` fires while the node is still in the tree. `TreeExited`
fires after it leaves. A node you remove from its parent stays alive
until you free it.
:::

## Expect Godot errors

If a test deliberately triggers a Godot error, check the message as
part of the test.

```csharp
player.Health = -1;
godot.Errors.Expect("Health must not be negative");
```

`Expect` reads all pending reports from
[`FixtureBase.Errors`](/api/fixture-base#errors). Each one must contain
the expected text. Unchecked native errors, warnings and exceptions from
C# callbacks fail the test.

If an error appears in the next test, check startup and deferred work
from the previous test. Restore shared state such as `SceneTree.Paused`
before leaving each test. The fixture checks again after shutdown.
xUnit reports late cleanup errors as collection failures.

::: details Opting out of automatic error checks
Prefer `Errors.Expect(...)` so unrelated errors still fail the test.

| Framework | Opt out |
|-----------|---------|
| xUnit | `[AllowGodotErrors]` on a test/class, or `<TwoDogFailOnGodotErrors>false</TwoDogFailOnGodotErrors>` |
| NUnit | `[AllowGodotErrors]` on a test/class, or override `FailOnGodotErrors => false` |

`[AllowGodotErrors]` clears reports after the test. If you disable checks
for a whole project or fixture, inspect the reports in `Errors` yourself.
:::

## Run locally or in CI

```bash
dotnet test --project MyGame.xunit
dotnet test --project MyGame.nunit -c Release
dotnet test --project MyGame.xunit --filter-class "*SceneTests"
dotnet test --project MyGame.nunit --output Detailed
```

To run all test hosts, use `dotnet test` from the [solution root](/testing/#test-runners).
The build imports resources automatically. For editor API tests, add
`-c Editor`. See the [xUnit](/configuration/xunit) and
[NUnit](/configuration/nunit) runner settings.

In CI, a headless fixture runs without a display or audio device.

```yaml
- name: Run tests
  run: dotnet test --project MyGame.xunit -c Release
```
