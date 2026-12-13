---
title: NUnit Configuration
description: "MSBuild configuration for NUnit hosts: packages, engine variants, Editor bindings, and Microsoft.Testing.Platform."
tagline: "Learn how to configure NUnit hosts, engine variants, and Editor bindings."
---

# NUnit Configuration

To run the [NUnit host](/hosts/nunit) with coverage, start in the directory
containing `project.godot`. The second command writes results to
`TestResults/`.

```bash
dotnet test --project MyGame.nunit
dotnet test --project MyGame.nunit --coverage
```

If the runner doesn't recognize `--project`, check the
[test runner setting](/testing/#test-runners) in your root `global.json`.

## Editor API tests

Use the `Editor` configuration for tests that call Godot editor APIs.

```bash
dotnet test --project MyGame.nunit -c Editor
```

Generated hosts define `EDITOR` and reference `2dog.godotsharp.editor` in
this configuration. For a custom test project, add the reference yourself.
The native editor engine alone doesn't provide the C# bindings.

## Microsoft.Testing.Platform

For an older VSTest project, upgrade `NUnit3TestAdapter` to 6.x.
Set these properties in `MyGame.nunit.csproj` for the Microsoft.Testing.Platform
v2 runner.

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
  <EnableNUnitRunner>true</EnableNUnitRunner>
</PropertyGroup>
```

Keep `Microsoft.Testing.Extensions.CodeCoverage` for coverage. The host
also needs `2dog.nunit`, `NUnit` and the `2dog.engine` package matching your game's
precision. See [global settings](/configuration#properties) for imports
and engine selection.

Follow [Microsoft's migration guide](https://learn.microsoft.com/dotnet/core/testing/migrating-vstest-microsoft-testing-platform)
for the remaining changes. See [NUnit runner options](https://docs.nunit.org/articles/vs-test-adapter/NUnit-And-Microsoft-Test-Platform.html)
and [Testing with NUnit](/testing/nunit) for fixture examples.

### Allow time for cleanup in CI

Set [`[CancelAfter]`](https://docs.nunit.org/articles/nunit/writing-tests/attributes/cancelafter.html)
below the CI timeout and observe its cancellation token. The adapter
doesn't forward session cancellation to the test token. A forced stop
can skip fixture teardown.
