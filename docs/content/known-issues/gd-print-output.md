---
title: GD.Print in Tests
description: "Why GD.Print output is hidden during dotnet test, how to make it visible, and why framework test output APIs are recommended."
tagline: "Missing GD.Print output in your tests? Learn how to see it again."
---

# `GD.Print` Output Not Visible in Tests

`GD.Print` writes to stdout via Godot's native `OS::print()`. Under `dotnet test`, Microsoft.Testing.Platform (MTP) hides raw test-host stdout by default – across xUnit, NUnit, and GdUnit hosts – and because the stream is process-global, it mixes with engine and fixture logs rather than attaching to a specific test.

## Seeing Raw `GD.Print` Output

Every 2dog test host is an MTP executable. Run it directly to see full stdout (including `GD.Print`, engine, and fixture logs):

```bash
dotnet run --project MyGame.xunit    # or MyGame.nunit / MyGame.gdunit
```

## Prefer Per-Test Output APIs

For output tied to individual tests (visible in failure reports and IDE test explorers without engine noise):

- **xUnit:** inject `ITestOutputHelper`:

  ```csharp
  [Collection<HeadlessCollection>]
  public class MyTests(HeadlessFixture godot, ITestOutputHelper output)
  {
      [Fact]
      public void MyTest()
      {
          var node = godot.Tree.Root;
          output.WriteLine(node.GetPath()); // Instead of GD.Print(...)
      }
  }
  ```

  To stream it live during `dotnet test`, pass `--show-live-output on`:

  ```bash
  dotnet test --project MyGame.xunit --show-live-output on
  ```

- **NUnit:** use `TestContext.Out.WriteLine(...)` (attached to the test result) or `TestContext.Progress.WriteLine(...)` (live progress).
- **GdUnit:** run the host directly with `dotnet run --project MyGame.gdunit` when inspecting `print()` / `GD.Print` output.
