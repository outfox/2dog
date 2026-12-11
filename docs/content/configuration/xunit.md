---
title: xUnit Configuration
description: "MSBuild configuration for xUnit hosts: engine variants, owner-thread settings, Editor APIs, and Microsoft.Testing.Platform."
tagline: "Learn how to configure xUnit hosts, owner-thread settings, and Editor APIs."
---

# xUnit Configuration

Set properties in `MyGame.xunit/MyGame.xunit.csproj`, which references `2dog.xunit` and `2dog.engine` (or `2dog.engine.double`). `2dog.xunit` compiles its collection definitions directly into your test assembly.
[Global settings](/configuration#properties) control `GodotProjectDir`, resource import, analyzers, and [native variant](/build-variants).

## Properties

| Property | Default | Purpose |
| --- | --- | --- |
| `TwoDogGodotTestThread` | `true` | Runs 2dog fixture collections on a dedicated owner thread (STA on Windows; process main thread on macOS via a wrapped entry point). Set `false` to opt out for a custom xUnit test framework or entry point |
| `TwoDogFailOnGodotErrors` | `true` | Fails tests on unexpected Godot warnings and errors; set `false` to opt out assembly-wide |

## Editor API tests

Run Editor-variant tests with:

```bash
dotnet test MyGame.xunit -c Editor
```

Generated hosts define `EDITOR` and reference `2dog.godotsharp.editor` in the `Editor` configuration. Manual test projects must add that reference explicitly – the editor native variant alone does not provide managed Editor bindings.

## Microsoft.Testing.Platform

Generated hosts run xUnit's MTP v2 runner via `xunit.v3.mtp-v2` and `Microsoft.Testing.Extensions.CodeCoverage`:

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
  <UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
</PropertyGroup>
```

Run from the project root (see [Test runners](/testing/#test-runners) for `global.json`):

```bash
dotnet test MyGame.xunit
dotnet test --project MyGame.xunit --coverage --coverage-output-format cobertura
```

Coverage writes to `TestResults/`. To migrate a VSTest host to MTP, add the properties above, swap `xunit.v3` for `xunit.v3.mtp-v2`, and follow Microsoft's [MTP migration guide](https://learn.microsoft.com/dotnet/core/testing/migrating-vstest-microsoft-testing-platform). See [xUnit's MTP docs](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform) for runner options.

See the [xUnit host guide](/hosts/xunit) for scaffolding and [Testing with xUnit](/testing/xunit) for fixtures, custom entry points, and test writing.
