---
title: NUnit Configuration
description: "MSBuild configuration for NUnit hosts: packages, engine variants, Editor bindings, and Microsoft.Testing.Platform."
tagline: "Learn how to configure NUnit hosts, engine variants, and Editor bindings."
---

# NUnit Configuration

Set properties in `MyGame.nunit/MyGame.nunit.csproj`, which references `2dog.nunit`, `2dog.engine` (or `2dog.engine.double`), `NUnit`, `NUnit3TestAdapter`, and `Microsoft.Testing.Extensions.CodeCoverage`.
[Global settings](/configuration#properties) control `GodotProjectDir`, resource import, analyzers, and [native variant](/build-variants).

## Editor API tests

Run Editor-variant tests with:

```bash
dotnet test MyGame.nunit -c Editor
```

Generated hosts define `EDITOR` and reference `2dog.godotsharp.editor` in the `Editor` configuration. Manual test projects must add that reference explicitly – the editor native variant alone does not provide managed Editor bindings.

## Microsoft.Testing.Platform

Generated hosts use NUnit's MTP v2 adapter bridge (`NUnit3TestAdapter` 6.x):

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
  <EnableNUnitRunner>true</EnableNUnitRunner>
</PropertyGroup>
```

Run from the project root (see [Test runners](/testing/#test-runners) for `global.json`):

```bash
dotnet test MyGame.nunit
dotnet test --project MyGame.nunit --coverage
```

Coverage writes to `TestResults/`. To migrate a VSTest host to MTP, add the properties above, upgrade `NUnit3TestAdapter` to 6.x, and follow Microsoft's [MTP migration guide](https://learn.microsoft.com/dotnet/core/testing/migrating-vstest-microsoft-testing-platform). See [NUnit's MTP docs](https://docs.nunit.org/articles/vs-test-adapter/NUnit-And-Microsoft-Test-Platform.html) for runner options.

Note: NUnit's adapter does not forward session cancellation to test tokens and skips fixture teardown on forced stop – use [`[CancelAfter]`](https://docs.nunit.org/articles/nunit/writing-tests/attributes/cancelafter.html) below any outer CI timeout and observe its token (see [Testing with NUnit](/testing/nunit)).

See the [NUnit host guide](/hosts/nunit) for scaffolding and [Testing with NUnit](/testing/nunit) for fixtures and runner rules.
