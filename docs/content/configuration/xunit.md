---
title: xUnit Configuration
description: "MSBuild configuration for xUnit hosts: engine variants, owner-thread settings, Editor APIs, and Microsoft.Testing.Platform."
tagline: "Learn how to configure xUnit hosts, owner-thread settings, and Editor APIs."
---

# xUnit Configuration

To run the [xUnit host](/hosts/xunit) with coverage, start in the directory
containing `project.godot`. The second command writes results to
`TestResults/`.

```bash
dotnet test --project MyGame.xunit
dotnet test --project MyGame.xunit --coverage --coverage-output-format cobertura
```

If the runner doesn't recognize `--project`, check the
[test runner setting](/testing/#test-runners) in your root `global.json`.

## Properties

Set these in `MyGame.xunit/MyGame.xunit.csproj`. The `2dog.xunit` package
compiles collection definitions into the test assembly.

| Property | Default | What it controls |
| --- | --- | --- |
| `TwoDogGodotTestThread` | `true` | Run Godot collections on the engine thread |
| `TwoDogFailOnGodotErrors` | `true` | Fail on unexpected Godot errors and warnings |

The engine thread uses STA on Windows and the process main thread on
macOS. Change `TwoDogGodotTestThread` only when supplying a
[custom entry point or framework](/testing/xunit#threading-and-runner-rules).

To allow an expected error in one test, [check its message](/testing/writing-tests#expect-godot-errors)
before disabling error checks for the entire assembly.

## Editor API tests

Use the `Editor` configuration for tests that call Godot editor APIs.

```bash
dotnet test --project MyGame.xunit -c Editor
```

Generated hosts define `EDITOR` and reference `2dog.godotsharp.editor` in
this configuration. For a custom test project, add the reference yourself.
The native editor engine alone doesn't provide the C# bindings.

## Microsoft.Testing.Platform

For an older VSTest project, replace `xunit.v3` with `xunit.v3.mtp-v2`.
Set these properties in `MyGame.xunit.csproj` for the Microsoft.Testing.Platform
v2 runner.

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
  <UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
</PropertyGroup>
```

Keep `Microsoft.Testing.Extensions.CodeCoverage` for coverage. The host
also needs `2dog.xunit` and the `2dog.engine` package matching your game's
precision. See [global settings](/configuration#properties) for imports
and engine selection.

Follow [Microsoft's migration guide](https://learn.microsoft.com/dotnet/core/testing/migrating-vstest-microsoft-testing-platform)
for the remaining changes. See [xUnit runner options](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform)
and [Testing with xUnit](/testing/xunit) for fixture examples.
