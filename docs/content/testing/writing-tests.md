---
title: Writing Engine Tests
description: "Wait for Godot frames, assert signals, and clean up test state in xUnit and NUnit."
tagline: "Learn how to wait for frames, catch signals and keep tests tidy."
keywords: "Godot C# unit testing, Godot signals"
---

# Writing engine tests

Timers need frames, signals need listeners, and queued deletions need time to finish. 2dog's testing helpers run these operations on the engine's owner thread.

Fixtures skip the configured main scene while still initializing project autoloads. Load scenes explicitly and restore shared state (such as `SceneTree.Paused`) before the test finishes.

The examples below use `godot` for the fixture:

| Framework | Fixture | Helpers namespace |
|-----------|---------|-------------------|
| xUnit | Constructor argument `godot` | `twodog.Testing.Xunit` |
| NUnit | `var godot = EngineFixture;` inside the test | `twodog.Testing.NUnit` |

## Wait for frames

`await Task.Delay(...)` does not advance Godot. Use a helper whenever work needs the main loop:

| Helper | Waits for |
|--------|-----------|
| `godot.WaitUntilAsync(() => condition)` | A condition to become true |
| `godot.AwaitAsync(task)` | A task to finish; returns its result or rethrows its exception |
| `signal.WaitAsync(godot)` | A recorded signal emission |
| `GodotAssert.FreedAsync(godot, node)` | A native object to be deleted |

```csharp
async Task NextFrame() =>
    await godot.Tree.ToSignal(godot.Tree, SceneTree.SignalName.ProcessFrame);

await godot.AwaitAsync(NextFrame());
await godot.WaitUntilAsync(() => node.IsNodeReady(), timeout: TimeSpan.FromSeconds(2));
```

::: info Timeouts and cancellation
Waits time out after five seconds by default; pass `timeout:` or `cancellationToken:` to override. In xUnit, session cancellation cancels active waits automatically. In NUnit, the adapter does not signal the test's token on session cancellation, so use `[CancelAfter]` instead; see [NUnit configuration](/configuration/nunit#microsoft-testing-platform). A timeout fails the test without canceling a task you supplied, so clean up that work yourself.
:::

Await only one wait helper at a time. Keep Godot access on the engine's owner thread across `await` boundaries; avoid `Task.Run` and `ConfigureAwait(false)`.

## Check a signal

Create the expectation before triggering behavior so synchronous emissions are captured. Wait if the signal arrives on a later frame, then assert the count:

```csharp
using var timeout = GodotAssert.ExpectSignal(timer, global::Godot.Timer.SignalName.Timeout);
timer.Start();
await timeout.WaitAsync(godot);
timeout.AssertEmitted();
```

Use `global::Godot.Timer` (or `using Timer = Godot.Timer;`) to avoid collisions with `System.Threading.Timer` or NUnit's `Godot` compatibility property.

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

Expectations disconnect on disposal, timeout, or cancellation; disposal does not assert the count. A wait fails if the source is freed before the signal arrives. For multi-argument signals, connect a typed callable and wait with `WaitUntilAsync`.

## Clean up native objects

Free nodes in a `finally` block so cleanup still runs after assertion failures (disposing a C# node wrapper does not free the native node). Also dispose test resources and signal expectations.

`QueueFree()` schedules deletion; verify it completed with `FreedAsync`:

```csharp
node.QueueFree();
await GodotAssert.FreedAsync(godot, node);
```

::: tip Tree exit and deletion are separate
`TreeExiting` fires while a node is still in the tree, and `TreeExited` after it leaves. Removing a node from its parent does not free it.
:::

## Expect Godot errors

Engine tests fail if any native Godot error, warning, or C# callback exception remains unconsumed in [`FixtureBase.Errors`](/api/fixture-base#errors). When a test triggers an error intentionally, consume and assert it with `Expect` (drains all pending reports and verifies every report contains the text):

```csharp
player.Health = -1;
godot.Errors.Expect("Health must not be negative");
```

Startup or deferred errors between tests fail the next test on that fixture, and teardown checks remaining reports after engine shutdown (xUnit reports late cleanup errors as collection failures).

::: details Opting out of automatic error checks
Prefer `Errors.Expect(...)` so unrelated errors still fail the test. To opt out:

| Framework | Opt out |
|-----------|---------|
| xUnit | `[AllowGodotErrors]` on a test/class, or `<TwoDogFailOnGodotErrors>false</TwoDogFailOnGodotErrors>` |
| NUnit | `[AllowGodotErrors]` on a test/class, or override `FailOnGodotErrors => false` |

`[AllowGodotErrors]` clears reports after the test; project- or fixture-wide opt-out leaves reports in `Errors` for manual inspection.
:::

## Run locally or in CI

```bash
dotnet test --project MyGame.xunit
dotnet test --project MyGame.nunit -c Release
dotnet test --project MyGame.xunit --filter-class "*SceneTests"
dotnet test --project MyGame.nunit --output Detailed
```

Run plain `dotnet test` from the root to run every host (see [Test runners](/testing/#test-runners)). Resource import runs automatically on build; add `-c Editor` for Editor API tests (see [xUnit](/configuration/xunit) or [NUnit](/configuration/nunit)). For runner flags, see [xUnit's](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform) and [NUnit's](https://docs.nunit.org/articles/vs-test-adapter/NUnit-And-Microsoft-Test-Platform.html) MTP docs.

In CI, run headless fixtures; no display or audio device is required:

```yaml
- name: Run tests
  run: dotnet test --project MyGame.xunit -c Release
```
